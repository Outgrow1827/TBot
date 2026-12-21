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
	// Attack round of the AutoFarm cycle: reads the espionage reports, then attacks the pending targets, taken out of Execute unchanged apart from the exits.
	public partial class AutoFarmWorker {
		private async Task<AttackDispatchResult> RunAttackRound(int slotsToLeaveFree) {
			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, "Processing espionage reports of found inactives...");

			await AutoFarmProcessReports();
			PersistTargets();

			_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
			var respyOrigins = GetFarmOrigins();
			await RespyPendingTargets(respyOrigins, GetCachedCelestialProbes(respyOrigins), slotsToLeaveFree, _tbotInstance.UserData.slots.Free);

			_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
			_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
			Buildables configuredCargoType = GetConfiguredCargoType();
			int MaxSlots = CalcAutoFarmMaxSlots(configuredCargoType);

			List<FarmTarget> attackTargets = await BuildAttackQueue(configuredCargoType);

			if (!CanDispatchAttacks(attackTargets, configuredCargoType))
				return AttackDispatchResult.Next;
			Buildables cargoShip = configuredCargoType;

			_tbotInstance.UserData.researches = await _tbotOgameBridge.UpdateResearches();
			_tbotInstance.UserData.celestials = await _tbotOgameBridge.UpdateCelestials();
			int attackTargetsCount = 0;
			decimal lootFuelRatio = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "MinLootFuelRatio") ? (decimal) _tbotInstance.InstanceSettings.AutoFarm.MinLootFuelRatio : (decimal) 0.0001;

			// Adaptive throttling: delay between fleet sends based on number of active targets
			// Formula: max(500ms, 3000ms / targetCount) - fewer targets = more delay, more targets = less delay
			int throttlingDelayMs = Math.Max(500, 3000 / Math.Max(1, attackTargets.Count));

			foreach (FarmTarget target in attackTargets) {
				attackTargetsCount++;
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Attacking target {attackTargetsCount}/{attackTargets.Count()} at {target.Celestial.Coordinate.ToString()} for {target.Report.Loot(_tbotInstance.UserData.userInfo.Class).TransportableResources}.");
				var loot = target.Report.Loot(_tbotInstance.UserData.userInfo.Class);
				cargoShip = configuredCargoType; // reset to primary at the start of every target - see fallback below
				Celestial tempCelestial = _tbotInstance.UserData.celestials.FirstOrDefault(c => c.Coordinate.Type == Celestials.Planet);
				tempCelestial = await _tbotOgameBridge.UpdatePlanet(tempCelestial, UpdateTypes.LFBonuses);
				float cargoBonus = tempCelestial.LFBonuses?.GetShipCargoBonus(cargoShip) ?? 0;
				var numCargo = _calculationService.CalcShipNumberForPayload(loot, cargoShip, _tbotInstance.UserData.researches.HyperspaceTechnology, _tbotInstance.UserData.serverData, cargoBonus, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
				if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "CargoSurplusPercentage") && (double) _tbotInstance.InstanceSettings.AutoFarm.CargoSurplusPercentage > 0) {
					numCargo = (long) Math.Round(numCargo + (numCargo / 100 * (double) _tbotInstance.InstanceSettings.AutoFarm.CargoSurplusPercentage), 0);
				}
				var attackingShips = new Ships().Add(cargoShip, numCargo);

				List<Celestial> tempCelestials = (_tbotInstance.InstanceSettings.AutoFarm.Origin.Length > 0) ? _calculationService.ParseCelestialsList(_tbotInstance.InstanceSettings.AutoFarm.Origin, _tbotInstance.UserData.celestials) : _tbotInstance.UserData.celestials;
				List<Celestial> closestCelestials = tempCelestials
					.OrderByDescending(planet => planet.Coordinate.Type == Celestials.Moon)
					.OrderBy(c => _calculationService.CalcDistance(c.Coordinate, target.Celestial.Coordinate, _tbotInstance.UserData.serverData))
					.ToList();

				var originPick = await FindAttackOrigin(target, closestCelestials, cargoShip, numCargo, attackingShips, tempCelestial, lootFuelRatio);
				Celestial fromCelestial = originPick.FromCelestial;
				numCargo = originPick.NumCargo;
				attackingShips = originPick.AttackingShips;
				tempCelestial = originPick.TempCelestial;

				if (fromCelestial == null) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Unable to attack {target.Celestial.Coordinate}. No suitable origin celestial available near the destination.");
					continue;
				}

				var preflight = await CheckAttackPreflight(target, cargoShip, fromCelestial, attackingShips);
				if (!preflight.Proceed)
					continue;
				attackingShips = preflight.AttackingShips;
				Ships combatShipsNeeded = preflight.CombatShipsNeeded;
				Resources predictedDebris = preflight.PredictedDebris;

				var dispatchResult = await DispatchAttack(target, loot, cargoShip, numCargo, attackingShips, combatShipsNeeded, predictedDebris, fromCelestial, tempCelestial, lootFuelRatio, throttlingDelayMs, MaxSlots);
				if (dispatchResult == AttackDispatchResult.StopWorker) {
					return AttackDispatchResult.StopWorker;
				}
				if (dispatchResult == AttackDispatchResult.StopLoop)
					break;
			}
			return AttackDispatchResult.Next;
		}
	}
}
