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
	// Attack queue of the AutoFarm cycle: filters the pending targets and orders them by score, taken out of Execute unchanged.
	public partial class AutoFarmWorker {
		// Targets loaded from the state store were never filtered by the current ScanRange, so a narrowed or moved range still worked on old targets outside it.
		private bool IsWithinScanRange(Coordinate coord) {
			if (coord == null)
				return false;
			foreach (var r in (IEnumerable<dynamic>) _tbotInstance.InstanceSettings.AutoFarm.ScanRange) {
				if ((int) r.Galaxy == coord.Galaxy && coord.System >= (int) r.StartSystem && coord.System <= (int) r.EndSystem)
					return true;
			}
			return false;
		}

		private async Task<List<FarmTarget>> BuildAttackQueue(Buildables configuredCargoType) {
		// Shared MinimumResources for both FastFarm and AutoFarm (persisted in FarmTargetCache), applied per target.
		long sharedMinimumResources = GetPerTargetMinimumResources();

		// Pre-filter: exclude targets whose player is marked as active (pre-flight check)
		var activePlayerIds = _farmTargetCache?.GetActivePlayerIds() ?? new List<int>();

		bool useWeightedScore = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "UseWeightedScore") && (bool)_tbotInstance.InstanceSettings.AutoFarm.UseWeightedScore;
		double metalWeight = useWeightedScore && SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "MetalWeight") ? (double)_tbotInstance.InstanceSettings.AutoFarm.MetalWeight : 1.0;
		double crystalWeight = useWeightedScore && SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "CrystalWeight") ? (double)_tbotInstance.InstanceSettings.AutoFarm.CrystalWeight : 1.0;
		double deuteriumWeight = useWeightedScore && SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "DeuteriumWeight") ? (double)_tbotInstance.InstanceSettings.AutoFarm.DeuteriumWeight : 1.0;

		var farmOriginsForAttack = GetFarmOrigins();

		List<FarmTarget> attackTargets = _tbotInstance.UserData.farmTargets
			.Where(t => t.State == FarmState.AttackPending && IsWithinScanRange(t.Celestial.Coordinate) && t.Report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources >= sharedMinimumResources)
			.Where(t => !(t.Celestial is Planet p && p.Player?.ID > 0 && activePlayerIds.Contains(p.Player.ID)))
			.ToList();

		if (activePlayerIds.Count > 0) {
			var filteredOut = _tbotInstance.UserData.farmTargets
				.Where(t => t.State == FarmState.AttackPending && IsWithinScanRange(t.Celestial.Coordinate) && t.Report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources >= sharedMinimumResources)
				.Where(t => t.Celestial is Planet p && p.Player?.ID > 0 && activePlayerIds.Contains(p.Player.ID))
				.ToList();
			foreach (var f in filteredOut) {
				var playerName = f.Celestial is Planet pl ? pl.Player?.Name : "unknown";
				var playerId = f.Celestial is Planet pl2 ? pl2.Player?.ID ?? 0 : 0;
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
					$"Attack dispatch: Skipping target {f.Celestial.Coordinate} - player {playerName} (ID:{playerId}) is ACTIVE per universe view");
			}
		}

		if (useWeightedScore && farmOriginsForAttack.Count > 0) {
			// Calculate weighted score for each target: (M_w*M + C_w*C + D_w*D - fuel) / flight_time
			// Using the closest origin for score calculation
			_tbotInstance.UserData.researches = await _tbotOgameBridge.UpdateResearches();
			_tbotInstance.UserData.celestials = await _tbotOgameBridge.UpdateCelestials();

			foreach (var target in attackTargets) {
				var loot = target.Report.Loot(_tbotInstance.UserData.userInfo.Class);
				var bestOrigin = farmOriginsForAttack.OrderBy(o => GetDistance(o.Coordinate, target.Celestial.Coordinate)).First();
				var originCelestial = _tbotInstance.UserData.celestials.FirstOrDefault(c => c.Coordinate.IsSame(bestOrigin.Coordinate));
				if (originCelestial == null) continue;

				var cargoShipType = configuredCargoType;
				if (cargoShipType == Buildables.Null) continue;

				var numCargo = _calculationService.CalcShipNumberForPayload(loot, cargoShipType, _tbotInstance.UserData.researches.HyperspaceTechnology, _tbotInstance.UserData.serverData, originCelestial.LFBonuses?.GetShipCargoBonus(cargoShipType) ?? 0, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
				if (numCargo <= 0) continue;

				var ships = new Ships().Add(cargoShipType, numCargo);

				// Add configured combat ships
				foreach (var shipSetting in _tbotInstance.InstanceSettings.AutoFarm.Ships) {
					if ((bool)shipSetting.Value) {
						var buildable = Enum.Parse<Buildables>(shipSetting.Key);
						if (buildable != cargoShipType && buildable != Buildables.EspionageProbe && buildable != Buildables.Recycler && buildable != Buildables.Pathfinder) {
							// Use a default count (will be refined during actual dispatch)
							ships.SetAmount(buildable, 100);
						}
					}
				}

				long flightTime = _calculationService.CalcFlightTime(bestOrigin.Coordinate, target.Celestial.Coordinate, ships, Missions.Attack, (decimal)_tbotInstance.InstanceSettings.AutoFarm.FleetSpeed, _tbotInstance.UserData.researches, _tbotInstance.UserData.serverData, originCelestial.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.allianceClass);
				if (flightTime <= 0) flightTime = 1;

				long fuel = _calculationService.CalcFuelConsumption(bestOrigin.Coordinate, target.Celestial.Coordinate, ships, Missions.Attack, flightTime, _tbotInstance.UserData.researches, _tbotInstance.UserData.serverData, originCelestial.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.allianceClass);

				double weightedValue = metalWeight * loot.Metal + crystalWeight * loot.Crystal + deuteriumWeight * loot.Deuterium;
				double score = (weightedValue - fuel) / flightTime;

				target.Score = score;
			}

			// Distance is a ThenBy here: a plain OrderBy after OrderByDescending replaces the previous sort and would discard the weighted score entirely.
			attackTargets = attackTargets
				.OrderByDescending(t => t.Score)
				.ThenBy(t => GetMinDistanceFromOrigins(t.Celestial.Coordinate, farmOriginsForAttack))
				.ToList();
		} else {
			// Legacy PreferedResource sort; target.Score is filled in too, so the tie-break doesn't treat every target as tied and randomize the whole list.
			Func<FarmTarget, long> legacyMetric = _tbotInstance.InstanceSettings.AutoFarm.PreferedResource switch {
				"Metal" => t => t.Report.Loot(_tbotInstance.UserData.userInfo.Class).Metal,
				"Crystal" => t => t.Report.Loot(_tbotInstance.UserData.userInfo.Class).Crystal,
				"Deuterium" => t => t.Report.Loot(_tbotInstance.UserData.userInfo.Class).Deuterium,
				_ => t => t.Report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources,
			};
			foreach (var t in attackTargets) t.Score = legacyMetric(t);
			attackTargets = attackTargets.OrderByDescending(legacyMetric)
				.ThenBy(t => GetMinDistanceFromOrigins(t.Celestial.Coordinate, farmOriginsForAttack)).ToList();
		}

		// Tie-break randomizes only among targets within 3% of the best score, so near-identical targets don't always fire in the same order without diluting the ranking.
		if (attackTargets.Count > 1) {
			var bestScore = attackTargets.Max(t => t.Score);
			var threshold = bestScore * 0.97;
			var topGroup = attackTargets.Where(t => t.Score >= threshold).ToList();
			if (topGroup.Count > 1) {
				var rnd = new Random();
				var randomizedTop = topGroup.OrderBy(_ => rnd.Next()).ToList();
				var remaining = attackTargets.Where(t => t.Score < threshold).ToList();
				attackTargets = randomizedTop.Concat(remaining).ToList();
			}
		}
			return attackTargets;
		}
	}
}
