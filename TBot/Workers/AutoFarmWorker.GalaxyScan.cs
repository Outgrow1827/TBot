using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TBot.Common.Logging;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using Tbot.Services;
using System.Threading;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	// Galaxy scan and debris recycling part of AutoFarmWorker; moved out without changing the logic.
	public partial class AutoFarmWorker {
		private List<Celestial> GetFarmOrigins() {
			List<Celestial> origins;
			if (_tbotInstance.InstanceSettings.AutoFarm.Origin.Length > 0)
				origins = _calculationService.ParseCelestialsList(_tbotInstance.InstanceSettings.AutoFarm.Origin, _tbotInstance.UserData.celestials);
			else
				origins = _tbotInstance.UserData.celestials;

			return (origins ?? new List<Celestial>())
				.Where(celestial => celestial?.Coordinate != null)
				.GroupBy(celestial => $"{celestial.Coordinate.Galaxy}:{celestial.Coordinate.System}:{celestial.Coordinate.Position}:{celestial.Coordinate.Type}")
				.Select(group => group.First())
				.ToList();
		}

		private long GetMinDistanceFromOrigins(Coordinate targetCoord, List<Celestial> origins) {
			if (targetCoord == null || origins == null || origins.Count == 0)
				return long.MaxValue;
			return origins.Where(o => o.Coordinate != null)
				.Select(o => (long) _calculationService.CalcDistance(o.Coordinate, targetCoord, _tbotInstance.UserData.serverData))
				.DefaultIfEmpty(long.MaxValue)
				.Min();
		}

		private long GetDistance(Coordinate from, Coordinate to) {
			if (from == null || to == null || _tbotInstance.UserData.serverData == null)
				return long.MaxValue;
			return _calculationService.CalcDistance(from, to, _tbotInstance.UserData.serverData);
		}

		private bool ShouldExcludeSystem(int galaxy, int system) {
			bool excludeSystem = false;
			foreach (var exclude in _tbotInstance.InstanceSettings.AutoFarm.Exclude) {
				bool hasPosition = false;
				foreach (var value in exclude.Keys)
					if (value == "Position")
						hasPosition = true;
				if ((int) exclude.Galaxy == galaxy && (int) exclude.System == system && !hasPosition) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping system {system.ToString()}: system in exclude list.");
					excludeSystem = true;
					break;
				}
			}
			return excludeSystem;
		}

		// Persists only the scan's basic identity (coordinate, player, inactive flag) so a later cycle can rebuild the target list without a live scan; report detail is added by CacheUpsertFromReport.
		private async Task CacheUpsertFromScan(Celestial celestial) {
			var planet = celestial as Planet;
			if (planet == null)
				return;
			var entry = _farmTargetCache.Get(planet.Coordinate) ?? new FarmTargetCacheEntry { Coordinate = planet.Coordinate };
			entry.PlayerId = planet.Player?.ID ?? entry.PlayerId;
			entry.PlayerName = planet.Player?.Name;
			entry.PlayerRank = planet.Player?.Rank ?? entry.PlayerRank;
			entry.IsAdministrator = planet.Administrator;
			entry.IsBanned = planet.Banned;
			entry.IsVacation = planet.Vacation;
			entry.LastSeenDate = DateTime.UtcNow;
			entry.Temperature = planet.Temperature ?? entry.Temperature;

			// Inactive status comes from the universe view scan and is locked once set, so it is never auto-cleared.
			if (planet.Inactive) {
				if (!entry.IsInactive || !entry.InactiveStatusLocked) {
					entry.IsInactive = true;
					entry.InactivitySource = "universe_view";
					entry.InactiveSince ??= DateTime.UtcNow;
					entry.InactiveStatusLocked = true; // ETERNAL persistence
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
						$"CacheUpsertFromScan: {planet.Coordinate} marked INACTIVE (eternal) via universe view");
				}
				// Player-level: mark player as potentially inactive
				if (entry.PlayerId > 0 && !string.IsNullOrEmpty(entry.PlayerName)) {
					_farmTargetCache.SetPlayerActivity(entry.PlayerId, entry.PlayerName, false, null);
				}
			} else {
				// Planet is not inactive in universe view - mark PLAYER as ACTIVE immediately
				// This prevents wasting fleets/probes on ANY of this player's coordinates
				if (entry.PlayerId > 0 && !string.IsNullOrEmpty(entry.PlayerName)) {
					_farmTargetCache.SetPlayerActivity(entry.PlayerId, entry.PlayerName, true, null);
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
						$"CacheUpsertFromScan: PLAYER {entry.PlayerName} (ID:{entry.PlayerId}) marked ACTIVE via universe view. All coordinates for this player will be skipped.");
				}
				// Planet-level: ONLY update if not already locked as inactive (eternal persistence)
				if (!entry.InactiveStatusLocked) {
					entry.IsInactive = false;
					entry.InactivitySource = "universe_view";
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
						$"CacheUpsertFromScan: {planet.Coordinate} marked ACTIVE via universe view");
				} else {
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
						$"CacheUpsertFromScan: {planet.Coordinate} remains INACTIVE (locked) despite universe view showing active - eternal persistence");
				}
			}

			await _farmTargetCache.Upsert(entry);

			if (GetFastFarmIncludeMoons() && planet.Moon != null) {
				// A moon from the galaxy view carries no coordinate of its own (AddMoons builds it the same way): it sits at its planet's position.
				var moonCoordinate = AutoFarmSystemPolicy.MoonCoordinate(planet);
				var moonEntry = _farmTargetCache.Get(moonCoordinate) ?? new FarmTargetCacheEntry { Coordinate = moonCoordinate };
				moonEntry.PlayerId = entry.PlayerId;
				moonEntry.PlayerName = entry.PlayerName;
				moonEntry.PlayerRank = entry.PlayerRank;
				moonEntry.IsAdministrator = entry.IsAdministrator;
				moonEntry.IsBanned = entry.IsBanned;
				moonEntry.IsVacation = entry.IsVacation;
				moonEntry.IsInactive = moonEntry.IsInactive || planet.Inactive;
				moonEntry.LastSeenDate = DateTime.UtcNow;
				moonEntry.Temperature = entry.Temperature;
				await _farmTargetCache.Upsert(moonEntry);
			}
		}

		// Dispatches recyclers so they land shortly after the attack that forms the predicted debris field (AutoFarm.RecycleDebris, off unless Active). Speed moves in discrete steps, so the 1-10s gap is a target, not a guarantee: the slowest speed that still arrives no earlier than the attack is picked.
		private async Task TryScheduleDebrisRecycling(Celestial origin, Coordinate destination, Resources predictedDebris, int attackArriveInSeconds) {
			if (!IsRecycleDebrisEnabled())
				return;

			long minDebris = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.RecycleDebris, "MinDebrisToRecycle", (long) 50000);
			if (predictedDebris.TotalResources < minDebris) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Predicted debris ({predictedDebris.TotalResources}) is below the configured minimum ({minDebris}); no recyclers sent.");
				return;
			}

			origin = await _tbotOgameBridge.UpdatePlanet(origin, UpdateTypes.Ships);
			long availableRecyclers = origin.Ships.Recycler;
			if (availableRecyclers <= 0) {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Predicted debris ({predictedDebris.TotalResources}) at {destination} is worth recycling, but {origin} has no Recyclers.");
				return;
			}

			origin = await _tbotOgameBridge.UpdatePlanet(origin, UpdateTypes.LFBonuses);
			float cargoBonus = origin.LFBonuses.GetShipCargoBonus(Buildables.Recycler);
			long neededRecyclers = _calculationService.CalcShipNumberForPayload(predictedDebris, Buildables.Recycler, _tbotInstance.UserData.researches.HyperspaceTechnology, _tbotInstance.UserData.serverData, cargoBonus, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
			neededRecyclers = Math.Min(neededRecyclers, availableRecyclers);
			if (neededRecyclers <= 0)
				return;
			Ships recyclerShips = new Ships().Add(Buildables.Recycler, neededRecyclers);

			decimal chosenSpeed = Speeds.HundredPercent;
			long chosenTime = long.MaxValue;
			foreach (var s in _calculationService.GetValidSpeedsForClass(_tbotInstance.UserData.userInfo.Class).OrderByDescending(s => s)) {
				var prediction = _calculationService.CalcFleetPrediction(origin.Coordinate, destination, recyclerShips, Missions.Harvest, s, _tbotInstance.UserData.researches, _tbotInstance.UserData.serverData, origin.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.allianceClass);
				if (prediction.Time < attackArriveInSeconds)
					break; // Slower speeds only take longer, so the previous one was the best that is still late enough.
				chosenSpeed = s;
				chosenTime = prediction.Time;
			}

			try {
				int fleetId = await _fleetScheduler.SendFleet(origin, recyclerShips, destination, Missions.Harvest, chosenSpeed);
				if (fleetId > (int) SendFleetCode.GenericError)
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Sent {neededRecyclers} Recyclers from {origin} to {destination} for predicted debris ~{predictedDebris.TotalResources}, expected to land ~{chosenTime - attackArriveInSeconds}s after the attack.");
				else
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Could not send recyclers to {destination}: SendFleet returned {fleetId}.");
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"Could not send recyclers to {destination}: {e.Message}");
			}
		}

		private bool IsRecycleDebrisEnabled() =>
			SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "RecycleDebris")
				&& SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.RecycleDebris, "Active")
				&& (bool) _tbotInstance.InstanceSettings.AutoFarm.RecycleDebris.Active;

		private async Task ScheduleRecyclersForAttack(Celestial origin, Coordinate destination, Resources predictedDebris, int attackFleetId) {
			if (predictedDebris.TotalResources <= 0 || !IsRecycleDebrisEnabled())
				return;
			_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
			var attackFleet = _tbotInstance.UserData.fleets.FirstOrDefault(f => f.ID == attackFleetId);
			if (attackFleet != null)
				await TryScheduleDebrisRecycling(origin, destination, predictedDebris, attackFleet.ArriveIn);
		}
		// GetGalaxyInfo returns per-position debris data anyway, so record it into AutoHarvest's shared history instead of discarding it.
		private void RecordDebrisFromScan(GalaxyInfo galaxyInfo) {
			if (_harvestCache == null || galaxyInfo?.Planets == null)
				return;
			foreach (var planetInfo in galaxyInfo.Planets) {
				if (planetInfo?.Debris == null || planetInfo.Debris.Resources.TotalResources <= 0)
					continue;
				_harvestCache.RecordDebrisSighting(galaxyInfo.Galaxy, galaxyInfo.System, planetInfo.Coordinate.Position, planetInfo.Debris.Resources.Metal, planetInfo.Debris.Resources.Crystal);
			}
		}

		private async Task<List<Celestial>> GetScannedTargetsFromGalaxy(int galaxy, int system) {
			DateTime nowUtc = DateTime.UtcNow;

			// FastFarmMode replaces the live scan with a cached one; the cache never expires by age.
			bool fastFarmMode = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "FastFarmMode") && (bool) _tbotInstance.InstanceSettings.AutoFarm.FastFarmMode;

			if (fastFarmMode && _farmTargetCache != null) {
				var scanAge = _farmTargetCache.GetSystemScanAge(galaxy, system);
				if (scanAge != null) {
					var cachedEntries = _farmTargetCache.GetInRange(galaxy, system, system)
						.Where(e => e.IsInactive && e.InactiveStatusLocked && !e.IsAdministrator && !e.IsBanned && !e.IsVacation)
							.Where(e => GetFastFarmIncludeMoons() || e.Coordinate.Type != Celestials.Moon)
						.ToList();
					// Filter out targets whose player is marked as active (player-level activity tracking)
					var activePlayerIds = _farmTargetCache.GetActivePlayerIds();
					if (activePlayerIds.Count > 0) {
						var beforeCount = cachedEntries.Count;
						cachedEntries = cachedEntries.Where(e => !activePlayerIds.Contains(e.PlayerId)).ToList();
						if (cachedEntries.Count < beforeCount) {
							_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, 
								$"FastFarm: filtered out {beforeCount - cachedEntries.Count} targets in {galaxy}:{system} because their player is marked ACTIVE");
						}
					}
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"FastFarm: reusing cached scan of {galaxy}:{system} ({cachedEntries.Count} target(s), scanned {scanAge.Value.TotalDays:F1}d ago) instead of a live galaxy scan.");
					List<Celestial> cachedTargets = cachedEntries.Select(e => (Celestial) new Planet {
						Coordinate = e.Coordinate,
						Inactive = e.IsInactive,
						Administrator = e.IsAdministrator,
						Banned = e.IsBanned,
						Vacation = e.IsVacation,
						Player = new Player { ID = e.PlayerId, Name = e.PlayerName, Rank = e.PlayerRank }
					}).ToList();
					await _fleetScheduler.UpdateFleets();
					cachedTargets.RemoveAll(t => _tbotInstance.UserData.fleets.Any(f => f.Destination.IsSame(t.Coordinate) && f.Mission == Missions.Attack));
					// Universe View Inactivity Check: Use FarmTargetCache's eternal inactive status (InactiveStatusLocked)
					// instead of /api/players.xml. Inactive status is now ETERNAL once marked via universe view.
					var stillInactive = new List<Celestial>();
					foreach (var t in cachedTargets) {
						var coord = t.Coordinate;
						var isInactive = await _universeViewChecker.IsInactiveViaUniverseView(coord, (t as Planet)?.Player?.ID);
						if (isInactive == true) {
							stillInactive.Add(t);
						} else if (isInactive == false) {
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"FastFarm: {t} is ACTIVE per universe view - dropping cached target.");
						} else {
							// Unknown - be conservative, keep the target (eternal persistence means we trust the DB)
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"FastFarm: {t} status UNKNOWN via universe view - keeping cached target (eternal persistence).");
							stillInactive.Add(t);
						}
					}
					return stillInactive;
				}
			}

			// Under ScanOnly the stored cache is always honored with the DaysToKeepOldSystemData setting, since there is no attack to protect against stale data.
			bool scanOnlyForCache = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly")
				&& (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly;
			TimeSpan effectiveDataTtl = GetSystemDataTtl();
			TimeSpan effectiveEmptyCooldown = scanOnlyForCache ? effectiveDataTtl : GetEmptySystemCooldown();

			var cachedSnapshot = _stateStore.GetSystemSnapshot(galaxy, system);
			var cacheDecision = AutoFarmSystemCachePolicy.GetDecision(
				cachedSnapshot,
				nowUtc,
				effectiveDataTtl,
				effectiveEmptyCooldown);
			// The empty-system cooldown is only honored after the first full sweep of the ScanRange, so a freshly widened range really is scanned; under ScanOnly it always applies.
			if (cacheDecision == AutoFarmSystemCacheDecision.Skip && (scanOnlyForCache || _tbotInstance.UserData.autoFarmFullScanCompleted)) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
					$"Skipping cached empty system {galaxy}:{system} until {cachedSnapshot.ObservedAtUtc.Add(effectiveEmptyCooldown):u}.");
				return null;
			}

			// Reusing old planet data could hide a player who went inactive since the snapshot, so every system is scanned live until the first full sweep completes; under ScanOnly the cache is always honored.
			if (cacheDecision == AutoFarmSystemCacheDecision.UseSnapshot && (scanOnlyForCache || _tbotInstance.UserData.autoFarmFullScanCompleted)) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
					$"Using cached galaxy data for {galaxy}:{system} ({(nowUtc - cachedSnapshot.ObservedAtUtc).TotalDays:F1} days old).");
				var snapshotTargets = AutoFarmSystemPolicy.GetEligibleTargets(cachedSnapshot.Planets);
				// Same guard as the live-scan path: never hand back a coordinate that already has an
				// attack fleet on its way.
				await _fleetScheduler.UpdateFleets();
				snapshotTargets.RemoveAll(t => _tbotInstance.UserData.fleets.Any(f => f.Destination.IsSame(t.Coordinate) && f.Mission == Missions.Attack));

				// This path bypasses the live scan, so FarmTargetCache (fed only by the live branch) stayed empty and FastFarmMode had nothing to reorder by; feed it here too.
				if (_farmTargetCache != null) {
					foreach (var target in snapshotTargets) {
						await CacheUpsertFromScan(target);
					}
					_farmTargetCache.MarkSystemScanned(galaxy, system);
				}

				// The snapshot can be stale, so the inactive status is re-verified against the universe view before anyone is treated as still inactive.
				var stillInactiveSnapshot = new List<Celestial>();
				foreach (var t in snapshotTargets) {
					var coord = t.Coordinate;
					var isInactive = await _universeViewChecker.IsInactiveViaUniverseView(coord, (t as Planet)?.Player?.ID);
					if (isInactive == true) {
						stillInactiveSnapshot.Add(t);
					} else if (isInactive == false) {
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"{t} is ACTIVE per universe view - dropping cached target.");
					} else {
						// Unknown - be conservative, keep the target (eternal persistence means we trust the DB)
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"{t} status UNKNOWN via universe view - keeping cached target (eternal persistence).");
						stillInactiveSnapshot.Add(t);
					}
				}
				return stillInactiveSnapshot;
			}

			GalaxyInfo galaxyInfo = null;
			int retryCount = 0;
			int maxRetries = 5;

			while (retryCount < maxRetries) {
				try {
					galaxyInfo = await _ogameService.GetGalaxyInfo(galaxy, system);
					RecordDebrisFromScan(galaxyInfo);
					break;
				} catch (Exception e) when (e.Message.Contains("system must be within") || e.Message.Contains("503") || e.Message.Contains("Service Unavailable")) {
					retryCount++;
					int waitSeconds = retryCount * 3;

					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Exception details: {e.Message}");
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Galaxy scan failed. Retry {retryCount}/{maxRetries} in {waitSeconds}s...");

					if (retryCount < maxRetries) {
						await Task.Delay(waitSeconds * 1000);

						try {
							_tbotInstance.UserData.serverData = await _ogameService.GetServerData();
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"ServerData after refresh: Systems={_tbotInstance.UserData.serverData.Systems}");
						} catch (Exception serverDataEx) {
							_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"Failed to refresh ServerData: {serverDataEx.Message}");
						}

						if (retryCount == 4 && _tbotInstance.UserData.serverData.Systems == 0) {
							_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"ServerData broken. Root cause: {e.Message}. Restarting ogamed...");

							try {
								_ogameService.KillOgamedExecutable();
								await Task.Delay(5000);
								_ogameService.RerunOgamed();
								await Task.Delay(10000);

								try {
									_tbotInstance.UserData.serverData = await _ogameService.GetServerData();
									_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"ServerData after restart: Systems={_tbotInstance.UserData.serverData.Systems}");
								} catch (Exception restartEx) {
									_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"Failed to get ServerData after ogamed restart: {restartEx.Message}");
								}
							} catch (Exception ogamedEx) {
								_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"Failed to restart ogamed: {ogamedEx.Message}");
								_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Stacktrace: {ogamedEx.StackTrace}");
							}
						}
					} else {
						_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"Galaxy scan failed after {maxRetries} retries.");
						throw;
					}
				}
			}

			if (galaxyInfo?.Planets == null) {
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Galaxy scan returned no planet data for {galaxy}:{system}; this system will not be cached as empty.");
				return null;
			}

			var planets = galaxyInfo.Planets.Where(p => p != null).ToList();
			bool isEmptySystem = AutoFarmSystemPolicy.IsEmptySystem(planets);
			_stateStore.SaveSystemSnapshot(galaxy, system, nowUtc, isEmptySystem, planets);
			ReopenStaleTargets(galaxy, system);

			if (isEmptySystem)
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"System {galaxy}:{system} is empty for AutoFarm; applying the configured long cooldown.");

			List<Celestial> scannedTargets = AutoFarmSystemPolicy.GetEligibleTargets(planets);
			await _fleetScheduler.UpdateFleets();
			scannedTargets.RemoveAll(t => _tbotInstance.UserData.fleets.Any(f => f.Destination.IsSame(t.Coordinate) && f.Mission == Missions.Attack));

			// Feed the FastFarm cache with what this live scan found, regardless of whether
			// FastFarmMode is on right now - a later cycle with it enabled reuses this.
			if (_farmTargetCache != null) {
				foreach (var target in scannedTargets) {
					await CacheUpsertFromScan(target);
				}
				_farmTargetCache.MarkSystemScanned(galaxy, system);
			}

			return scannedTargets;
		}
	}
}
