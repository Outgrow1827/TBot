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
	// Target filtering, defense probing, fleet and slot selection part of AutoFarmWorker; moved out without changing the logic.
	public partial class AutoFarmWorker {
		private async Task<bool> IsTargetInMinimumRank(Celestial planet, List<Celestial> scannedTargets) {
			if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "MinimumPlayerRank") && _tbotInstance.InstanceSettings.AutoFarm.MinimumPlayerRank != 0) {
				int rank = 1;
				if (AutoFarmSystemPolicy.TryGetPlayerRank(planet, scannedTargets, out int scannedRank)) {
					rank = scannedRank;
				} else {
					// No player data in the scan (a sibling planet missing from it, or a planet without a player) falls back to the cached player name and a fresh rank from highscore.xml, instead of defaulting to rank 1, which always passes the filter.
					var cachedEntry = _farmTargetCache?.Get(new(planet.Coordinate.Galaxy, planet.Coordinate.System, planet.Coordinate.Position, Celestials.Planet));
					if (!string.IsNullOrEmpty(cachedEntry?.PlayerName)) {
						_highscoreRankCache ??= new HighscorePlayerRankCache(_ogameService);
						rank = await _highscoreRankCache.GetRank(cachedEntry.PlayerName) ?? cachedEntry.PlayerRank;
					}
				}
				if ((int) _tbotInstance.InstanceSettings.AutoFarm.MinimumPlayerRank < rank) {

					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Skipping {planet.ToString()}: player has rank {rank} that is greater than maximum configured {(int) _tbotInstance.InstanceSettings.AutoFarm.MinimumPlayerRank}.");
					return false;
				}
			}
			return true;
		}

		private bool ShouldExcludePlanet(Celestial planet) {
			bool excludePlanet = false;
			foreach (var exclude in _tbotInstance.InstanceSettings.AutoFarm.Exclude) {
				bool hasPosition = false;
				foreach (var value in exclude.Keys)
					if (value == "Position")
						hasPosition = true;
				if ((int) exclude.Galaxy == planet.Coordinate.Galaxy && (int) exclude.System == planet.Coordinate.System && hasPosition && (int) exclude.Position == planet.Coordinate.Position) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping {planet.ToString()}: celestial in exclude list.");
					excludePlanet = true;
					break;
				}
			}
			return excludePlanet;
		}

		private bool IsDefenseProbeEnabled() =>
			SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ProbeAttackForDefenseCheck")
			&& (bool) _tbotInstance.InstanceSettings.AutoFarm.ProbeAttackForDefenseCheck;

		// Targets whose defenses espionage never reveals get one expendable probe sent as an attack: a returning probe means no defenses, a destroyed one means defenses, which is cheaper than re-scanning.
		private async Task<int> SendDefenseProbeAttacks(int freeSlots, int slotsToLeaveFree) {
			if (!IsDefenseProbeEnabled()) return freeSlots;

			var targets = _tbotInstance.UserData.farmTargets
				.Where(t => t.State == FarmState.ProbesExhausted && IsWithinScanRange(t.Celestial.Coordinate))
				.ToList();
			if (!targets.Any()) return freeSlots;

			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
				$"ProbeAttack: sending 1 EP attack to {targets.Count} target(s) to check for defenses.");

			List<Celestial> availCelestials = (_tbotInstance.InstanceSettings.AutoFarm.Origin.Length > 0)
				? _calculationService.ParseCelestialsList(_tbotInstance.InstanceSettings.AutoFarm.Origin, _tbotInstance.UserData.celestials)
				: _tbotInstance.UserData.celestials.ToList();

			foreach (var target in targets) {
				if (freeSlots <= slotsToLeaveFree) {
					_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
					freeSlots = _tbotInstance.UserData.slots.Free;
					if (freeSlots <= slotsToLeaveFree) break;
				}

				var ordered = availCelestials
					.OrderBy(c => _calculationService.CalcDistance(c.Coordinate, target.Celestial.Coordinate, _tbotInstance.UserData.serverData))
					.ToList();

				Celestial origin = null;
				foreach (var cel in ordered) {
					var updated = await _tbotOgameBridge.UpdatePlanet(cel, UpdateTypes.Ships);
					if (updated.Ships.EspionageProbe >= 1) {
						origin = updated;
						break;
					}
				}
				if (origin == null) {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
						$"ProbeAttack: no origin with probes for {target.Celestial.Coordinate}, skipping.");
					continue;
				}

				Ships probeShip = new();
				probeShip.Add(Buildables.EspionageProbe, 1);

				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
					$"ProbeAttack: attacking {target.Celestial.Coordinate} with 1 EP from {origin.Coordinate}.");

				var fleetId = await _fleetScheduler.SendFleet(origin, probeShip, target.Celestial.Coordinate, Missions.Attack, Speeds.HundredPercent, null, _tbotInstance.UserData.userInfo.Class, false, true);

				if (fleetId > (int) SendFleetCode.GenericError) {
					freeSlots--;
					_defenseProbeFleets[DefenseProbeKey(target.Celestial.Coordinate)] = new DefenseProbeInfo(fleetId, DateTime.UtcNow, null, false);
					target.State = FarmState.DefenseProbing;
				} else if (fleetId == (int) SendFleetCode.AfterSleepTime) {
					break;
				}

				await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.LessThanFiveSeconds), _ct);
			}
			return freeSlots;
		}

		// Resolves probes from a previous cycle: a returning probe means no defenses and the real attack is queued, a destroyed one means defenses and the target is blacklisted.
		private async Task ProcessDefenseProbingResults() {
			if (!IsDefenseProbeEnabled() || _farmTargetCache == null) return;

			var probingTargets = _tbotInstance.UserData.farmTargets
				.Where(t => t.State == FarmState.DefenseProbing)
				.ToList();
			if (!probingTargets.Any()) return;

			var now = await _tbotOgameBridge.GetDateTime();
			_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();

			foreach (var target in probingTargets) {
				string coordKey = DefenseProbeKey(target.Celestial.Coordinate);
				if (!_defenseProbeFleets.TryGetValue(coordKey, out var info)) {
					target.State = FarmState.ProbesPending;
					target.Report = null;
					continue;
				}

				var fleet = _tbotInstance.UserData.fleets.FirstOrDefault(f => f.ID == info.FleetId);

				if (fleet != null) {
					if (fleet.ReturnFlight) {
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
							$"ProbeAttack: EP returning from {coordKey} - no defenses, queuing attack.");
						var cacheEntry = _farmTargetCache.Get(target.Celestial.Coordinate);
						if (cacheEntry != null) {
							cacheEntry.HasDefenses = false;
							await _farmTargetCache.Upsert(cacheEntry);
						}
						// Same ScanOnly > FastFarmMode > AttackPending hierarchy as AutoFarmProcessReports, so a probe started before ScanOnly was enabled doesn't queue an attack afterwards.
						bool scanOnly = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly")
							&& (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly;
						target.State = scanOnly ? FarmState.Idle : FarmState.AttackPending;
						_defenseProbeFleets.TryRemove(coordKey, out _);
					} else if (info.ArrivalTime == null) {
						_defenseProbeFleets[coordKey] = info with { ArrivalTime = fleet.ArrivalTime };
					}
				} else {
					if (info.SeenReturning) {
						_defenseProbeFleets.TryRemove(coordKey, out _);
					} else if (info.ArrivalTime.HasValue && info.ArrivalTime.Value.AddMinutes(5) < now) {
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
							$"ProbeAttack: EP not seen returning after arrival at {coordKey} - defenses present, blacklisting.");
						var cacheEntry = _farmTargetCache.Get(target.Celestial.Coordinate);
						if (cacheEntry != null) {
							cacheEntry.HasDefenses = true;
							await _farmTargetCache.Upsert(cacheEntry);
						}
						bool blacklistActiveProbe = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist") &&
							SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "Active") &&
							(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active;
						if (blacklistActiveProbe) {
							int resetHours = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 168);
							_farmTargetCache.Blacklist(target.Celestial.Coordinate, DateTime.UtcNow.AddHours(resetHours));
							string playerName = target.Report?.Username;
							int blacklistPlayerId = (target.Celestial as Planet)?.Player?.ID ?? 0;
							if (string.IsNullOrEmpty(playerName) && target.Celestial is Planet planet)
								playerName = planet.Player?.Name;
							if (!string.IsNullOrEmpty(playerName)) {
								_blacklist.AddPlayer(playerName, BlacklistReason.HasDefense, resetHours, blacklistPlayerId);
								_farmTargetCache.BlacklistPlayer(playerName, DateTime.UtcNow.AddHours(resetHours), blacklistPlayerId);
							}
						}
						target.State = FarmState.NotSuitable;
						_defenseProbeFleets.TryRemove(coordKey, out _);
					}
				}
			}
		}

		private long GetPerTargetMinimumResources() =>
			_farmTargetCache?.MinimumResources ?? 1000000L;

		private double GetAcceptableFleetLossPercentage() {
			return SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "AcceptableFleetLossPercentage")
				? (double) _tbotInstance.InstanceSettings.AutoFarm.AcceptableFleetLossPercentage
				: 0;
		}

		// Combat ships AutoFarm may use come from AutoFarm.Ships; cargo/utility ships in that object are never used to fight.
		private List<Buildables> GetAllowedFarmCombatShips() {
			List<Buildables> allowed = new();
			if (!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Ships"))
				return allowed;
			var shipsSetting = _tbotInstance.InstanceSettings.AutoFarm.Ships;
			Buildables[] combatTypes = {
				Buildables.LightFighter, Buildables.HeavyFighter, Buildables.Cruiser, Buildables.Battleship,
				Buildables.Battlecruiser, Buildables.Bomber, Buildables.Destroyer, Buildables.Deathstar,
				Buildables.Reaper, Buildables.Pathfinder,
			};
			foreach (var type in combatTypes) {
				if (SettingsService.IsSettingSet(shipsSetting, type.ToString()) && (bool) shipsSetting[type.ToString()])
					allowed.Add(type);
			}
			return allowed;
		}

		// Simulates the battle at growing fleet sizes until one destroys the defender within the acceptable loss, and only then checks the loot is worth the ships expected to be lost.
		private bool TryGetAcceptableCombatFleet(EspionageReport report, Ships availableShips, out Ships combatShips, out double predictedLossPercentage, out Resources predictedDebris) {
			combatShips = new Ships();
			predictedLossPercentage = 0;
			predictedDebris = new Resources();
			double acceptableLoss = GetAcceptableFleetLossPercentage();
			if (acceptableLoss <= 0)
				return false;
			if (!report.HasFleetInformation || !report.HasDefensesInformation)
				return false;

			var allowedTypes = GetAllowedFarmCombatShips();
			Ships maxCombatShips = new Ships();
			foreach (var type in allowedTypes) {
				long available = availableShips.GetAmount(type);
				if (available > 0)
					maxCombatShips.Add(type, available);
			}
			if (maxCombatShips.IsEmpty())
				return false;

			Defences defenderDefences = new() {
				RocketLauncher = report.RocketLauncher ?? 0,
				LightLaser = report.LightLaser ?? 0,
				HeavyLaser = report.HeavyLaser ?? 0,
				GaussCannon = report.GaussCannon ?? 0,
				IonCannon = report.IonCannon ?? 0,
				PlasmaTurret = report.PlasmaTurret ?? 0,
				SmallShieldDome = report.SmallShieldDome ?? 0,
				LargeShieldDome = report.LargeShieldDome ?? 0,
			};
			Ships defenderShips = new Ships()
				.Add(Buildables.LightFighter, report.LightFighter ?? 0)
				.Add(Buildables.HeavyFighter, report.HeavyFighter ?? 0)
				.Add(Buildables.Cruiser, report.Cruiser ?? 0)
				.Add(Buildables.Battleship, report.Battleship ?? 0)
				.Add(Buildables.Battlecruiser, report.Battlecruiser ?? 0)
				.Add(Buildables.Bomber, report.Bomber ?? 0)
				.Add(Buildables.Destroyer, report.Destroyer ?? 0)
				.Add(Buildables.Deathstar, report.Deathstar ?? 0)
				.Add(Buildables.SmallCargo, report.SmallCargo ?? 0)
				.Add(Buildables.LargeCargo, report.LargeCargo ?? 0)
				.Add(Buildables.Recycler, report.Recycler ?? 0)
				.Add(Buildables.Reaper, report.Reaper ?? 0)
				.Add(Buildables.Pathfinder, report.Pathfinder ?? 0);
			Researches defenderResearches = new() {
				WeaponsTechnology = report.WeaponsTechnology ?? 0,
				ShieldingTechnology = report.ShieldingTechnology ?? 0,
				ArmourTechnology = report.ArmourTechnology ?? 0,
			};

			double minLootToRiskRatio = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "MinLootToRiskRatio")
				? (double) _tbotInstance.InstanceSettings.AutoFarm.MinLootToRiskRatio : 1.0;
			long lootValue = report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources;

			// Fleet sizes are scanned from 10% to 100% of what the origin has, rounding each type up so low fractions don't round to 0.
			Ships lastTriedShips = null;
			for (int step = 1; step <= 10; step++) {
				double fraction = step / 10.0;
				Ships candidateShips = new Ships();
				foreach (var type in allowedTypes) {
					long max = maxCombatShips.GetAmount(type);
					if (max <= 0)
						continue;
					long scaled = (long) Math.Ceiling(max * fraction);
					if (scaled > max)
						scaled = max;
					if (scaled > 0)
						candidateShips.Add(type, scaled);
				}
				if (candidateShips.IsEmpty())
					continue;
				if (lastTriedShips != null && candidateShips.ToString() == lastTriedShips.ToString())
					continue;
				lastTriedShips = candidateShips;

				var result = CombatSimulator.SimulateBattle(candidateShips, _tbotInstance.UserData.researches, defenderShips, defenderDefences, defenderResearches);

				if (!result.DefenderDestroyed)
					continue;

				if (result.AttackerLossPercentage > acceptableLoss) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Battle simulation on {report.Coordinate}: predicted fleet loss {result.AttackerLossPercentage:F1}% exceeds acceptable {acceptableLoss:F1}% even with {fraction:P0} of available combat ships, skipping.");
					return false;
				}

				double riskedValue = candidateShips.GetFleetPoints() * 1000.0 * (result.AttackerLossPercentage / 100.0);
				if (riskedValue > 0 && lootValue < riskedValue * minLootToRiskRatio) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Battle simulation on {report.Coordinate}: loot ({lootValue}) doesn't justify the resource value expected to be lost (~{riskedValue:F0}, ratio required {minLootToRiskRatio:F1}x) with {fraction:P0} of available combat ships, skipping.");
					return false;
				}

				combatShips = candidateShips;
				predictedLossPercentage = result.AttackerLossPercentage;
				predictedDebris = EstimateDebrisField(result);
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Battle simulation on {report.Coordinate}: defender destroyed in {result.Rounds} round(s) using {fraction:P0} of available combat ships, predicted fleet loss {predictedLossPercentage:F1}% (acceptable {acceptableLoss:F1}%), risked value ~{riskedValue:F0} vs loot {lootValue}, predicted debris ~{predictedDebris.TotalResources}.");
				return true;
			}

			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Battle simulation on {report.Coordinate}: defender NOT destroyed even with 100% of available combat ships, skipping.");
			return false;
		}

		// Debris of a simulated battle, from real per-unit build costs and the universe's DebrisFactor; only computed for defended targets.
		private Resources EstimateDebrisField(CombatSimulationResult result) {
			Resources shipDebris = new();
			foreach (var kv in new[] { result.AttackerShipsLost, result.DefenderShipsLost }) {
				foreach (Buildables type in Enum.GetValues(typeof(Buildables))) {
					long lost = kv.GetAmount(type);
					if (lost <= 0)
						continue;
					var price = _calculationService.CalcPrice(type, 1);
					shipDebris.Metal += price.Metal * lost;
					shipDebris.Crystal += price.Crystal * lost;
				}
			}

			Resources defenceDebris = new();
			if (_tbotInstance.UserData.serverData.DebrisFactorDef > 0) {
				foreach (Buildables type in Enum.GetValues(typeof(Buildables))) {
					long lost = result.DefencesLost.GetAmount(type);
					if (lost <= 0)
						continue;
					var price = _calculationService.CalcPrice(type, 1);
					defenceDebris.Metal += price.Metal * lost;
					defenceDebris.Crystal += price.Crystal * lost;
				}
			}

			float debrisFactor = _tbotInstance.UserData.serverData.DebrisFactor;
			float debrisFactorDef = _tbotInstance.UserData.serverData.DebrisFactorDef;
			return new Resources(
				metal: (long) (shipDebris.Metal * debrisFactor + defenceDebris.Metal * debrisFactorDef),
				crystal: (long) (shipDebris.Crystal * debrisFactor + defenceDebris.Crystal * debrisFactorDef)
			);
		}

		// Persists the report's last-known state so a later cycle has it before a fresh probe returns; scan skipping on that data is not wired up yet.
		private async Task CacheUpsertFromReport(EspionageReport report) {
			if (_farmTargetCache == null)
				return;
			var entry = _farmTargetCache.Get(report.Coordinate) ?? new FarmTargetCacheEntry { Coordinate = report.Coordinate };
			
			// Universe View Inactivity Detection: Espionage report confirms inactivity
			// If report says inactive, reinforce the eternal lock
			if (report.IsInactive) {
				if (!entry.IsInactive || !entry.InactiveStatusLocked) {
					entry.IsInactive = true;
					entry.InactivitySource = "espionage_report";
					entry.InactiveSince ??= DateTime.UtcNow;
					entry.InactiveStatusLocked = true; // ETERNAL persistence
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
						$"CacheUpsertFromReport: {report.Coordinate} marked INACTIVE (eternal) via espionage report");
				}
			}
			
			if (_playersDatabase != null && !string.IsNullOrEmpty(report.Username)) {
				_playersDatabase.RecordSighting(entry.PlayerId, report.Username, report.Coordinate.ToRawString());
				await _playersDatabase.Save();
			}

			entry.LastReportDate = report.Date;
			entry.LastSeenDate = DateTime.UtcNow;
			entry.LastKnownResources = new Resources(report.Metal, report.Crystal, report.Deuterium);
			entry.PlayerClass = report.CharacterClass;
			if (report.HasBuildingsInformation) {
				entry.Buildings = new Buildings {
					MetalMine = report.MetalMine ?? 0,
					CrystalMine = report.CrystalMine ?? 0,
					DeuteriumSynthesizer = report.DeuteriumSynthesizer ?? 0
				};
			}
			if (report.HasDefensesInformation && report.HasFleetInformation) {
				entry.HasDefenses = !report.IsDefenceless();
				entry.HasFleet = !report.IsDefenceless();
			}
			await _farmTargetCache.Upsert(entry);
		}

		private void AddMoons(List<Celestial> scannedTargets) {
			foreach (var t in scannedTargets.ToList()) {
				var planet = t as Planet;
				if (planet == null)
					continue;
				if (planet.Moon != null) {
					Celestial tempCelestial = planet.Moon;
					// Build a fresh Coordinate instead of mutating the planet's own instance
					// (assigning then setting Type turned the planet's coordinate into a moon).
					tempCelestial.Coordinate = new Coordinate(
						t.Coordinate.Galaxy,
						t.Coordinate.System,
						t.Coordinate.Position,
						Celestials.Moon);
					scannedTargets.Add(tempCelestial);
				}
			}
		}

		private FarmTarget CheckDuplicatesAndGetExisting(Celestial planet) {
			var exists = _tbotInstance.UserData.farmTargets.Where(t => t != null && t.Celestial.HasCoords(planet.Coordinate)).ToList();
			if (exists.Count() > 1) {
				var firstExisting = exists.First();
				_tbotInstance.UserData.farmTargets.RemoveAll(c => c.Celestial.HasCoords(planet.Coordinate));
				_tbotInstance.UserData.farmTargets.Add(firstExisting);
				return firstExisting;
			}
			else if (exists.Count() == 1) {
				return exists.First();
			}
			return null;
		}

		private FarmTarget GetFarmTarget(Celestial planet) {
		bool scanOnly = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly")
			&& (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly;
		bool blacklistActive = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist") &&
			SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "Active") &&
			(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active;

		if (blacklistActive && _blacklist.IsBlacklisted(planet.Coordinate)) {
			var blacklistedTarget = _blacklist.GetBlacklistedTarget(planet.Coordinate);
			_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Target {planet.ToString()} is blacklisted (Reason: {blacklistedTarget.Reason}). Skipping...");
			return null;
		}

		// The SQLite target cache keeps its own, time-limited blacklist (used by the defense-probe
		// flow); honour it too so a target blacklisted there isn't picked up again.
		if (blacklistActive && _farmTargetCache != null && _farmTargetCache.IsBlacklisted(planet.Coordinate, out DateTime blacklistedUntil)) {
			_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Target {planet.ToString()} is blacklisted until {blacklistedUntil}. Skipping...");
			return null;
		}

		// Check player blacklist - if the player is blacklisted, skip all their planets
		string playerName = planet is Planet p ? p.Player?.Name : null;
		int blacklistPlayerId = (planet as Planet)?.Player?.ID ?? 0;
		if (blacklistActive && _blacklist.IsPlayerBlacklisted(playerName, blacklistPlayerId)) {
			var blacklistedPlayer = _blacklist.GetBlacklistedPlayer(playerName, blacklistPlayerId);
			_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Player {playerName} is blacklisted (Reason: {blacklistedPlayer?.Reason}). Skipping {planet.ToString()}...");
			return null;
		}

		if (blacklistActive && _farmTargetCache != null && !string.IsNullOrEmpty(playerName) && _farmTargetCache.IsPlayerBlacklisted(playerName, out DateTime playerBlacklistedUntil, blacklistPlayerId)) {
			_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Player {playerName} is blacklisted until {playerBlacklistedUntil}. Skipping {planet.ToString()}...");
			return null;
		}

		// Anti-Bashing: a player who retaliated after we farmed them is never a target again.
		if (_playersDatabase != null && _playersDatabase.IsBlacklisted(blacklistPlayerId, playerName)) {
			_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Player {playerName} retaliated against us before (Anti-Bashing). Skipping {planet.ToString()}...");
			return null;
		}

		// Check player activity - if the player is marked as active, skip ALL their coordinates
		// This avoids wasting fleets/probes on players who became active
		int playerId = planet is Planet p2 ? p2.Player?.ID ?? 0 : 0;
		if (playerId > 0 && _farmTargetCache != null) {
			if (_farmTargetCache.IsPlayerActive(playerId, out DateTime lastChecked, out int? activityDays)) {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, 
					$"Player {playerName} (ID:{playerId}) is ACTIVE per universe view (last checked: {lastChecked:u}, activity: {activityDays}d). Skipping ALL coordinates for this player: {planet.ToString()}");
				return null;
			}
		}

			var target = CheckDuplicatesAndGetExisting(planet);

			if (target == null) {
				target = new(planet, FarmState.ProbesPending);
				_tbotInstance.UserData.farmTargets.Add(target);
			} else {
				target.Celestial = planet;

		if (target.State == FarmState.Idle) {
			if (scanOnly) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Target {planet.ToString()} already catalogued (ScanOnly, Idle). Skipping re-spy.");
				return null;
			}
			target.State = FarmState.ProbesPending;
		}

				if (target.State == FarmState.NotSuitable && target.Report != null) {
					if (AutoFarmCooldownPolicy.IsWaiting(target, DateTime.UtcNow, GetReportCooldown(), out var nextProbeAtUtc)) {
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Target {planet.ToString()} marked as Not Suitable by report {target.Report.ID}, still current until {nextProbeAtUtc:u}. Skipping...");
						return null;
					}
					target.State = FarmState.ProbesPending;
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Rechecking {planet.ToString()}: Not Suitable report {target.Report.ID} is stale; scheduling a fresh espionage report.");
				}

				if (target.State == FarmState.ProbesSent || target.State == FarmState.AttackPending || target.State == FarmState.AttackSent || target.State == FarmState.ProbesExhausted) {
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Target {planet.ToString()} marked as {target.State.ToString()}. Skipping...");
					return null;
				}
			}
			return target;
		}

		private int GetNeededProbes(FarmTarget target) {
			int numProbes = (int) _tbotInstance.InstanceSettings.AutoFarm.NumProbes;
			if (target.State == FarmState.ProbesRequired)
				return AutoFarmScanPlanner.EscalatedProbes(numProbes, 2);
			if (target.State == FarmState.FailedProbesRequired)
				return AutoFarmScanPlanner.EscalatedProbes(numProbes, 3);
			return numProbes;
		}

		// Cargo types AutoFarm may combine, biggest capacity first, read from the same AutoFarm.Ships object as the combat ships.
		private static readonly Buildables[] CargoCapableTypes = { Buildables.LargeCargo, Buildables.SmallCargo, Buildables.Pathfinder };

		private List<Buildables> GetAllowedFarmCargoShips() {
			List<Buildables> allowed = new();
			if (!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Ships"))
				return allowed;
			var shipsSetting = _tbotInstance.InstanceSettings.AutoFarm.Ships;
			foreach (var type in CargoCapableTypes) {
				if (SettingsService.IsSettingSet(shipsSetting, type.ToString()) && (bool) shipsSetting[type.ToString()])
					allowed.Add(type);
			}
			return allowed;
		}

		// The first cargo type enabled in AutoFarm.Ships wins; the legacy PrimaryShip/CargoType settings are only a fallback when none is enabled.
		private Buildables GetConfiguredCargoType() {
			var allowedCargo = GetAllowedFarmCargoShips();
			if (allowedCargo.Count > 0)
				return allowedCargo[0];

			if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "PrimaryShip")) {
				string primaryRaw = (string) _tbotInstance.InstanceSettings.AutoFarm.PrimaryShip;
				if (Enum.TryParse<Buildables>(primaryRaw, true, out var primaryType))
					return primaryType;
			}

			if (!Enum.TryParse<Buildables>((string) _tbotInstance.InstanceSettings.AutoFarm.CargoType, true, out var cargoType))
				return Buildables.LargeCargo;

			return cargoType;
		}

		private AutoFarmSlotBudget GetCurrentSlotBudget(Buildables cargoType) {
			return AutoFarmSlotPlanner.Calculate(
				(int) _tbotInstance.InstanceSettings.AutoFarm.MaxSlots,
				(int) (_tbotInstance.UserData.slots?.Free ?? 0),
				(int) _tbotInstance.InstanceSettings.General.SlotsToLeaveFree,
				_tbotInstance.UserData.fleets,
				cargoType);
		}

		private class SpyOriginResult {
			public SpyOriginResult(Celestial origin, int freeSlots) {
				Origin = origin;
				BackIn = 0;
				FreeSlots = freeSlots;
			}

			public SpyOriginResult(Celestial origin, int backin, int freeSlots) {
				Origin = origin;
				BackIn = backin;
				FreeSlots = freeSlots;
			}
			public Celestial Origin { get; set; }
			public int BackIn { get; set; }
			public int FreeSlots { get; set; }
		}

		private async Task<SpyOriginResult> GetBestOrigin(List<Celestial> closestCelestials,
			Dictionary<int, long> celestialProbes,
			FarmTarget target,
			int neededProbes,
			int slotsToLeaveFree,
			int freeSlots) {
			SpyOriginResult bestOrigin = new SpyOriginResult(closestCelestials.FirstOrDefault(), int.MaxValue, freeSlots);
			foreach (var closest in closestCelestials) {
				var tempCelestial = await _tbotOgameBridge.UpdatePlanet(closest, UpdateTypes.Ships);
				celestialProbes.Remove(closest.ID);
				celestialProbes.Add(closest.ID, tempCelestial.Ships.EspionageProbe);

				if (celestialProbes[closest.ID] >= neededProbes) {
					bestOrigin = new SpyOriginResult(closest, freeSlots);
					break;
				}

				_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();

				if (freeSlots <= slotsToLeaveFree) {
					var espionageMissions = _calculationService.GetMissionsInProgress(closest.Coordinate, Missions.Spy, _tbotInstance.UserData.fleets);
					if (espionageMissions.Any()) {
						var returningProbes = espionageMissions.Sum(f => f.Ships.EspionageProbe);
						if (celestialProbes[closest.ID] + returningProbes >= neededProbes) {
							var returningFleets = espionageMissions.OrderBy(f => f.BackIn).ToArray();
							long probesCount = 0;
							for (int i = 0; i < returningFleets.Length; i++) {
								probesCount += returningFleets[i].Ships.EspionageProbe;
								if (probesCount >= neededProbes) {
									if (bestOrigin.BackIn > returningFleets[i].BackIn)
										bestOrigin = new SpyOriginResult(closest, returningFleets[i].BackIn ?? int.MaxValue, freeSlots);
									break;
								}
							}
						}
					}
				} else {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Cannot spy {target.Celestial.Coordinate.ToString()} from {closest.Coordinate.ToString()}, insufficient probes ({celestialProbes[closest.ID]}/{neededProbes}).");
					if (bestOrigin.BackIn < int.MaxValue)
						continue;

					tempCelestial = await _tbotOgameBridge.UpdatePlanet(closest, UpdateTypes.Constructions);
					if (tempCelestial.Constructions.BuildingID == (int) Buildables.Shipyard || tempCelestial.Constructions.BuildingID == (int) Buildables.NaniteFactory) {
						Buildables buildingInProgress = (Buildables) tempCelestial.Constructions.BuildingID;
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping {tempCelestial.ToString()}: {buildingInProgress.ToString()} is upgrading.");
						continue;
					}
					await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.LessThanFiveSeconds), _ct);
					tempCelestial = await _tbotOgameBridge.UpdatePlanet(tempCelestial, UpdateTypes.Productions);
					if (tempCelestial.Productions.Any(p => p.ID == (int) Buildables.EspionageProbe)) {
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping {tempCelestial.ToString()}: Probes already building.");
						continue;
					}

					await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.LessThanFiveSeconds), _ct);
					var buildProbes = neededProbes - celestialProbes[closest.ID];
					var cost = _calculationService.CalcPrice(Buildables.EspionageProbe, (int) buildProbes);
					tempCelestial = await _tbotOgameBridge.UpdatePlanet(tempCelestial, UpdateTypes.Resources);
					if (tempCelestial.Resources.IsEnoughFor(cost)) {
						bestOrigin = new SpyOriginResult(closest, int.MaxValue, freeSlots);
					}
				}
			}

			if (bestOrigin.BackIn != 0) {
				if (bestOrigin.BackIn != int.MaxValue) {
					int interval = (int) ((1000 * bestOrigin.BackIn) + RandomizeHelper.CalcRandomInterval(IntervalType.LessThanFiveSeconds));
					if (interval < 0)
						interval = 1000;
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Not enough free slots {freeSlots}/{slotsToLeaveFree}. Waiting {TimeSpan.FromMilliseconds(interval)} for probes to return...");
					await Task.Delay(interval, _ct);
					bestOrigin.Origin = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Ships);
					bestOrigin.FreeSlots++;
				}
			}

			return bestOrigin;
		}

		// Waits for the next fleet that frees an AutoFarm slot: an AutoFarm fleet when the AutoFarm cap is what blocks, any fleet when the account slots are. False when no fleet is due or the wait exceeds MaxWaitTime.
		private async Task<bool> WaitForAutoFarmSlot(AutoFarmSlotBudget budget, Buildables cargoType) {
			bool ownCapReached = budget.OwnedSlots >= budget.MaxSlots;
			var due = _tbotInstance.UserData.fleets
				.Where(f => f.BackIn.HasValue && (!ownCapReached || AutoFarmSlotPlanner.IsOwnedFleet(f, cargoType)))
				.ToList();
			if (!due.Any())
				return false;

			// Minimum poll interval: short farm flights make the next fleet due immediately, and without the floor the retry loop spins in sub-second intervals.
			const int MinPollIntervalMs = 5000;
			int interval = Math.Max(MinPollIntervalMs, (int) (1000 * due.Min(f => f.BackIn.Value) + RandomizeHelper.CalcRandomInterval(IntervalType.LessThanASecond)));
			if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "MaxWaitTime")
				&& (int) _tbotInstance.InstanceSettings.AutoFarm.MaxWaitTime != 0
				&& interval > (int) _tbotInstance.InstanceSettings.AutoFarm.MaxWaitTime * 1000) {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Out of fleet slots. Time to wait greater than set {(int) _tbotInstance.InstanceSettings.AutoFarm.MaxWaitTime} seconds. Ending the attack phase.");
				return false;
			}

			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Out of fleet slots. Waiting {TimeSpan.FromMilliseconds(interval)} for a fleet to return...");
			await Task.Delay(interval, _ct);
			return true;
		}
	}
}
