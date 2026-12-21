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
	// Target persistence, cooldowns and probe retries part of AutoFarmWorker; moved out without changing the logic.
	public partial class AutoFarmWorker {
		private void LoadPersistedTargets() {
			if (_stateLoaded)
				return;

			_tbotInstance.UserData.farmTargets ??= new List<FarmTarget>();
			foreach (var persisted in _stateStore.LoadTargets()) {
				if (!persisted.ConsumedReportId.HasValue &&
					persisted.State == FarmState.AttackSent &&
					persisted.Report?.ID > 0) {
					// Databases created before report consumption was persisted still
					// contain the report that was used for this completed dispatch.
					persisted.ConsumedReportId = persisted.Report.ID;
				}

				var current = _tbotInstance.UserData.farmTargets.FirstOrDefault(target =>
					target?.Celestial?.Coordinate?.IsSame(persisted.Celestial.Coordinate) == true);
				if (current == null) {
					_tbotInstance.UserData.farmTargets.Add(persisted);
					continue;
				}

				current.Celestial = persisted.Celestial;
				current.State = persisted.State;
				current.Report = persisted.Report;
				current.ConsumedReportId = persisted.ConsumedReportId;
			}

			// Filter out targets whose player is marked as active (prevents attacking active players on restart)
			if (_farmTargetCache != null) {
				var activePlayerIds = _farmTargetCache.GetActivePlayerIds();
				if (activePlayerIds.Count > 0) {
					var removed = _tbotInstance.UserData.farmTargets
						.Where(t => t?.Celestial is Planet p && p.Player?.ID > 0 && activePlayerIds.Contains(p.Player.ID))
						.ToList();
					foreach (var r in removed) {
						var playerName = r.Celestial is Planet pl ? pl.Player?.Name : "unknown";
						var playerId = r.Celestial is Planet pl2 ? pl2.Player?.ID ?? 0 : 0;
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
							$"LoadPersistedTargets: Removed target {r.Celestial.Coordinate} - player {playerName} (ID:{playerId}) is ACTIVE per universe view");
					}
					_tbotInstance.UserData.farmTargets.RemoveAll(t => t?.Celestial is Planet p && p.Player?.ID > 0 && activePlayerIds.Contains(p.Player.ID));
				}
			}

			var cursor = _stateStore.LoadScanCursor();
			if (cursor != null) {
				_tbotInstance.UserData.autoFarmLastRangeIndex = cursor.RangeIndex;
				_tbotInstance.UserData.autoFarmLastGalaxy = cursor.Galaxy;
				_tbotInstance.UserData.autoFarmLastSystem = cursor.System;
				_tbotInstance.UserData.autoFarmFullScanCompleted = cursor.FullScanCompleted;
			}
			_stateLoaded = true;
		}

		private void PersistTargets() {
			_stateStore.ReplaceTargets(_tbotInstance.UserData.farmTargets, DateTime.UtcNow);
		}

		private void SaveScanCursor(int rangeIndex, int galaxy, int system) {
			_tbotInstance.UserData.autoFarmLastRangeIndex = rangeIndex;
			_tbotInstance.UserData.autoFarmLastGalaxy = galaxy;
			_tbotInstance.UserData.autoFarmLastSystem = system;
			_stateStore.SaveScanCursor(rangeIndex, galaxy, system, DateTime.UtcNow);
		}

		private TimeSpan GetSystemDataTtl() {
			int days = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm,
				"DaysToKeepOldSystemData", 7);
			return TimeSpan.FromDays(Math.Max(1, days));
		}

		private TimeSpan GetEmptySystemCooldown() {
			int days = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm,
				"EmptySystemCooldownDays", 30);
			return TimeSpan.FromDays(Math.Max(1, days));
		}

		/// <summary>KeepReportFor is the espionage report staleness limit for pending targets; FastFarmReportRetentionDays is the cache retention for scan-only entries.</summary>
		private TimeSpan GetReportCooldown() =>
			TimeSpan.FromMinutes(Math.Max(0, SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm, "KeepReportFor", 1440)));

		// Fresh system data is the moment to look again at targets that were set aside by an old report.
		private void ReopenStaleTargets(int galaxy, int system) {
			var now = DateTime.UtcNow;
			var cooldown = GetReportCooldown();
			foreach (var target in _tbotInstance.UserData.farmTargets.Where(t => t?.Celestial?.Coordinate != null && t.Celestial.Coordinate.Galaxy == galaxy && t.Celestial.Coordinate.System == system).ToList()) {
				if (target.State == FarmState.Idle || !AutoFarmCooldownPolicy.ShouldReopenAfterSystemRefresh(target, now, cooldown))
					continue;
				AutoFarmCooldownPolicy.Reopen(target);
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Fresh system data reopened {target.Celestial.Coordinate} for a new espionage report.");
			}
		}

		private async Task PruneOldReports(List<Fleet> fleets) {
			var newTime = await _tbotOgameBridge.GetDateTime();
			var removeReports = _tbotInstance.UserData.farmTargets.Where(t => t.State == FarmState.AttackSent || (t.Report != null && AutoFarmCooldownPolicy.IsExpired(t.Report.Date, newTime, GetReportCooldown()))).ToList();
			foreach (var remove in removeReports) {
				if (remove.State == FarmState.AttackSent && AutoFarmAttackPolicy.IsAttackInProgress(remove, fleets)) {
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
						$"Keeping {remove} in AttackSent state while an attack fleet is still in progress.");
					continue;
				}

				var updateReport = remove;
				updateReport.State = FarmState.ProbesPending;
				updateReport.Report = null;
				_tbotInstance.UserData.farmTargets.Remove(remove);
				_tbotInstance.UserData.farmTargets.Add(updateReport);
			}
		}

		private async Task ProcessProbeRetries(List<Celestial> farmOrigins, Dictionary<int, long> celestialProbes, int slotsToLeaveFree, int freeSlots) {
			var probeRetrySettings = _tbotInstance.InstanceSettings.AutoFarm.ProbeRetry;
			if (probeRetrySettings == null)
				return;

			int maxRetries = SettingsService.GetSetting(probeRetrySettings, "MaxRetries", 3);
			int retryDelaySeconds = SettingsService.GetSetting(probeRetrySettings, "RetryDelaySeconds", 300);
			int blacklistAfterFailures = SettingsService.GetSetting(probeRetrySettings, "BlacklistAfterFailures", 5);
			int blacklistHours = SettingsService.GetSetting(probeRetrySettings, "BlacklistHours", 24);

			var now = await _tbotOgameBridge.GetDateTime();
			var retryDelay = TimeSpan.FromSeconds(retryDelaySeconds);

			var targetsToRetry = _tbotInstance.UserData.farmTargets
				.Where(t => t.State == FarmState.ProbesSent && t.LastProbeSentAt.HasValue && (now - t.LastProbeSentAt.Value) >= retryDelay && IsWithinScanRange(t.Celestial.Coordinate))
				.ToList();

			foreach (var target in targetsToRetry) {
				if (freeSlots <= slotsToLeaveFree) {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, "No free slots for probe retry.");
					break;
				}

				if (target.ProbeRetryCount >= maxRetries) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {target} reached max probe retries ({maxRetries}), blacklisting for {blacklistHours}h.");
					_blacklist.AddTarget(target.Celestial.Coordinate, BlacklistReason.ProbeFailure, blacklistHours);
					_farmTargetCache?.Blacklist(target.Celestial.Coordinate, DateTime.UtcNow.AddHours(blacklistHours));
					string playerName = target.Report?.Username;
					int blacklistPlayerId = (target.Celestial as Planet)?.Player?.ID ?? 0;
					if (string.IsNullOrEmpty(playerName) && target.Celestial is Planet planet)
						playerName = planet.Player?.Name;
					if (!string.IsNullOrEmpty(playerName)) {
						_blacklist.AddPlayer(playerName, BlacklistReason.ProbeFailure, blacklistHours, blacklistPlayerId);
						_farmTargetCache?.BlacklistPlayer(playerName, DateTime.UtcNow.AddHours(blacklistHours), blacklistPlayerId);
					}
					
					target.State = FarmState.NotSuitable;
					continue;
				}

				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Retrying probe on {target} (attempt {target.ProbeRetryCount + 1}/{maxRetries}).");

				var closestCelestials = farmOrigins
					.OrderBy(c => _calculationService.CalcDistance(c.Coordinate, target.Celestial.Coordinate, _tbotInstance.UserData.serverData)).ToList();

				if (!closestCelestials.Any()) {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"No origin celestials available for retry on {target}.");
					continue;
				}

				int neededProbes = GetNeededProbes(target);

				var bestOrigin = await GetBestOrigin(closestCelestials, celestialProbes, target, neededProbes, slotsToLeaveFree, freeSlots);
				freeSlots = bestOrigin.FreeSlots;

				if (celestialProbes[bestOrigin.Origin.ID] < neededProbes) {
					var tempCelestial = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Ships);
					celestialProbes.Remove(bestOrigin.Origin.ID);
					celestialProbes.Add(bestOrigin.Origin.ID, tempCelestial.Ships.EspionageProbe);
				}

				if (celestialProbes[bestOrigin.Origin.ID] < neededProbes) {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Insufficient probes for retry on {target} ({celestialProbes[bestOrigin.Origin.ID]}/{neededProbes}).");
					continue;
				}

				if (_calculationService.GetMissionsInProgress(bestOrigin.Origin.Coordinate, Missions.Spy, _tbotInstance.UserData.fleets).Any(f => _ownProbes.Owns(f.ID) && f.Destination.IsSame(target.Celestial.Coordinate))) {
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Probes already on route towards {target} (retry skipped).");
					continue;
				}

				Ships ships = new();
				ships.Add(Buildables.EspionageProbe, neededProbes);

				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Retrying spy on {target} from {bestOrigin.Origin} with {neededProbes} probes.");

				_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
				_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
				var slotBudget = GetCurrentSlotBudget(GetConfiguredCargoType());
				if (slotBudget.AvailableSlots <= 0) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, "AutoFarm slot budget exhausted; no probe retry dispatched.");
					break;
				}

				bestOrigin.Origin = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Ships);
				var availableProbes = bestOrigin.Origin.Ships.EspionageProbe;

				if (availableProbes < neededProbes) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Insufficient probes on {bestOrigin.Origin} ({availableProbes}/{neededProbes}). Skipping retry for {target}.");
					continue;
				}

				var fleetId = await _fleetScheduler.SendFleet(bestOrigin.Origin, ships, target.Celestial.Coordinate, Missions.Spy, Speeds.HundredPercent, null, _tbotInstance.UserData.userInfo.Class, false, true);
				_ownProbes.Register(fleetId);

				if (fleetId > (int) SendFleetCode.GenericError) {
					freeSlots--;
					celestialProbes[bestOrigin.Origin.ID] -= neededProbes;

					target.ProbeRetryCount++;
					target.LastProbeSentAt = now;

					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Probe retry dispatched for {target} (fleet ID: {fleetId}, retry count: {target.ProbeRetryCount}).");
				} else if (fleetId == (int) SendFleetCode.AfterSleepTime) {
					break;
				} else if (fleetId == (int) SendFleetCode.NotEnoughSlots) {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, "Another worker took the last available slot; pausing probe retries.");
					break;
				}
			}
		}

		// Re-spies targets that need more probes from any system every cycle; otherwise they wait until the ScanRange sweep reaches their system again, which on a large range can take very long.
		private async Task<int> RespyPendingTargets(List<Celestial> farmOrigins, Dictionary<int, long> celestialProbes, int slotsToLeaveFree, int freeSlots, bool leftoversOnly = false) {
			var pendingTargets = _tbotInstance.UserData.farmTargets
				.Where(t => leftoversOnly ? t.RespyBeforeAttack && t.State == FarmState.ProbesPending : t.State == FarmState.ProbesRequired || t.State == FarmState.FailedProbesRequired)
				.Where(t => IsWithinScanRange(t.Celestial.Coordinate))
				.ToList();
			if (!pendingTargets.Any() || !farmOrigins.Any())
				return freeSlots;

			_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();

			foreach (var target in pendingTargets) {
				if (freeSlots <= slotsToLeaveFree)
					break;

				// Probes already on the way from an earlier pass.
				if (_calculationService.GetMissionsInProgress(Missions.Spy, _tbotInstance.UserData.fleets).Any(f => f.Destination.IsSame(target.Celestial.Coordinate)))
					continue;

				var closestCelestials = farmOrigins
					.OrderBy(c => _calculationService.CalcDistance(c.Coordinate, target.Celestial.Coordinate, _tbotInstance.UserData.serverData)).ToList();
				int neededProbes = GetNeededProbes(target);
				var bestOrigin = await GetBestOrigin(closestCelestials, celestialProbes, target, neededProbes, slotsToLeaveFree, freeSlots);
				freeSlots = bestOrigin.FreeSlots;

				if (celestialProbes[bestOrigin.Origin.ID] < neededProbes) {
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"RespyPendingTargets: insufficient probes for {target} ({celestialProbes[bestOrigin.Origin.ID]}/{neededProbes}), retrying next cycle.");
					continue;
				}

				_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
				if (GetCurrentSlotBudget(GetConfiguredCargoType()).AvailableSlots <= 0) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, "AutoFarm slot budget exhausted; no re-spy dispatched.");
					break;
				}

				Ships ships = new();
				ships.Add(Buildables.EspionageProbe, neededProbes);
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"RespyPendingTargets: re-spying {target} from {bestOrigin.Origin} with {neededProbes} probes.");
				var fleetId = await _fleetScheduler.SendFleet(bestOrigin.Origin, ships, target.Celestial.Coordinate, Missions.Spy, Speeds.HundredPercent, null, _tbotInstance.UserData.userInfo.Class, false, true);
				_ownProbes.Register(fleetId);

				if (fleetId > (int) SendFleetCode.GenericError) {
					freeSlots--;
					celestialProbes[bestOrigin.Origin.ID] -= neededProbes;
					if (leftoversOnly) {
						target.State = FarmState.ProbesSent;
						target.LastProbeSentAt = await _tbotOgameBridge.GetDateTime();
						target.RespyBeforeAttack = false;
					}
				} else if (fleetId == (int) SendFleetCode.AfterSleepTime || fleetId == (int) SendFleetCode.NotEnoughSlots) {
					break;
				}

				await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.LessThanFiveSeconds), _ct);
			}
			return freeSlots;
		}
		private Dictionary<int, long> GetCachedCelestialProbes(List<Celestial> origins) {
			return (origins ?? new List<Celestial>())
				.Where(celestial => celestial != null)
				.GroupBy(celestial => celestial.ID)
				.ToDictionary(
					group => group.Key,
					group => group.First().Ships?.EspionageProbe ?? 0);
		}
	}
}
