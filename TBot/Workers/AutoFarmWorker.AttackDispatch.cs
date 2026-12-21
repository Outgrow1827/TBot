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
	// Slot wait and fleet dispatch of one AutoFarm attack, with the cargo type fallbacks and the partial attack, taken out of Execute unchanged.
	public partial class AutoFarmWorker {
		private async Task<AttackDispatchResult> DispatchAttack(FarmTarget target, Resources loot, Buildables cargoShip, long numCargo, Ships attackingShips, Ships combatShipsNeeded, Resources predictedDebris, Celestial fromCelestial, Celestial tempCelestial, decimal lootFuelRatio, int throttlingDelayMs, int MaxSlots) {
			int freeSlots = 0;
			float cargoBonus = 0;
			decimal speed = 0;
			// Ships has no Add(Ships) overload, so this local re-merges the combat ships each time the retry loop rebuilds attackingShips.
			Ships MergeCombatShips(Ships s) {
				foreach (var type in GetAllowedFarmCombatShips()) {
					long qty = combatShipsNeeded.GetAmount(type);
					if (qty > 0) s = s.Add(type, qty);
				}
				return s;
			}

			AutoFarmSlotBudget slotBudget;
			while (true) {
				_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
				_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
				freeSlots = _tbotInstance.UserData.slots.Free;
				slotBudget = GetCurrentSlotBudget(cargoShip);
				// Keep attacking as slots free up instead of ending the cycle and waiting for the whole batch to return.
				if (MaxSlots <= 0 || slotBudget.AvailableSlots > 0 || !await WaitForAutoFarmSlot(slotBudget, cargoShip))
					break;
			}
			if (MaxSlots > 0 && slotBudget.AvailableSlots > 0) {
				Buildables originalCargoShip = cargoShip;
				var allowedCargoTypes = GetAllowedFarmCargoShips();
				if (!allowedCargoTypes.Contains(cargoShip))
					allowedCargoTypes.Insert(0, cargoShip);

				bool dispatched = false;
				bool stopAttacking = false;
				// Best capacity found across the cargo types tried, used as a last-resort partial attack instead of skipping the target when no type covers the full loot.
				Buildables bestPartialCargo = Buildables.Null;
				long bestPartialNumCargo = 0;
				long bestPartialCapacity = 0;
				foreach (var altCargo in allowedCargoTypes) {
					cargoShip = altCargo;
					cargoBonus = tempCelestial.LFBonuses?.GetShipCargoBonus(cargoShip) ?? 0;
					numCargo = _calculationService.CalcShipNumberForPayload(loot, cargoShip, _tbotInstance.UserData.researches.HyperspaceTechnology, _tbotInstance.UserData.serverData, cargoBonus, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
					if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "CargoSurplusPercentage") && (double) _tbotInstance.InstanceSettings.AutoFarm.CargoSurplusPercentage > 0) {
						numCargo = (long) Math.Round(numCargo + (numCargo / 100 * (double) _tbotInstance.InstanceSettings.AutoFarm.CargoSurplusPercentage), 0);
					}
					attackingShips = MergeCombatShips(new Ships().Add(cargoShip, numCargo));
					fromCelestial = await _tbotOgameBridge.UpdatePlanet(fromCelestial, UpdateTypes.Ships);
					// Pathfinder can be both combat and cargo ship, so availability must count only the ships left after the combat reservation.
					var availableShips = fromCelestial.Ships.GetAmount(cargoShip) - combatShipsNeeded.GetAmount(cargoShip) - (long) _tbotInstance.InstanceSettings.AutoFarm.MinCargosToKeep;
					if (availableShips <= 0) {
						if (altCargo != originalCargoShip)
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"No {altCargo} on {fromCelestial.ToString()}, trying next cargo type.");
						continue;
					}
					if (availableShips < numCargo) {
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Only {availableShips} {cargoShip.ToString()} available (needed {numCargo}). Adjusting fleet size.");
						numCargo = availableShips;
						attackingShips = MergeCombatShips(new Ships().Add(cargoShip, numCargo));

						var cargoCapacity = _calculationService.CalcFleetCapacity(
							attackingShips, _tbotInstance.UserData.serverData, _tbotInstance.UserData.researches.HyperspaceTechnology,
							fromCelestial.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
						var totalLoot = target.Report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources;

						if (cargoCapacity < totalLoot) {
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
								$"Insufficient cargo space: {numCargo} {cargoShip.ToString()} can carry {cargoCapacity:N0} but need {totalLoot:N0}. Trying next cargo type.");
							if (cargoCapacity > bestPartialCapacity) {
								bestPartialCapacity = cargoCapacity;
								bestPartialCargo = cargoShip;
								bestPartialNumCargo = numCargo;
							}
							continue;
						}
					}

					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Attacking {target.ToString()} from {fromCelestial} with {numCargo} {cargoShip.ToString()}.");
					Ships ships = new();
					fromCelestial = await _tbotOgameBridge.UpdatePlanet(fromCelestial, UpdateTypes.LFBonuses);

					speed = CalcAttackSpeed(fromCelestial, target, attackingShips, lootFuelRatio);

					var fleetId = await _fleetScheduler.SendFleet(fromCelestial, attackingShips, target.Celestial.Coordinate, Missions.Attack, speed);

					if (fleetId > (int) SendFleetCode.GenericError) {
						freeSlots--;
						dispatched = true;

						await RecordSentAttack(target, loot, fromCelestial, attackingShips, speed, predictedDebris, fleetId, throttlingDelayMs);
						break;
					} else if (fleetId == (int) SendFleetCode.AfterSleepTime) {
						return AttackDispatchResult.StopWorker;
					} else if (fleetId == (int) SendFleetCode.NotEnoughSlots) {
						_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
							"Another worker took the last available slot; keeping the attack pending for the next cycle.");
						stopAttacking = true;
						break;
					} else {
						_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
							$"Attack dispatch failed for {target.Celestial.Coordinate}; trying next cargo type.");
					}
				}

				if (!dispatched && !stopAttacking && bestPartialCargo != Buildables.Null && bestPartialNumCargo > 0) {
					cargoShip = bestPartialCargo;
					numCargo = bestPartialNumCargo;
					attackingShips = MergeCombatShips(new Ships().Add(cargoShip, numCargo));
					fromCelestial = await _tbotOgameBridge.UpdatePlanet(fromCelestial, UpdateTypes.LFBonuses);

					var totalLoot = target.Report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources;
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
						$"No cargo type can carry the full loot ({totalLoot:N0}) for {target.Celestial.Coordinate}; sending a partial attack with {numCargo} {cargoShip.ToString()} ({bestPartialCapacity:N0} capacity) instead of skipping.");

					decimal partialSpeed = 0;
					if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "FleetSpeed") && _tbotInstance.InstanceSettings.AutoFarm.FleetSpeed > 0) {
						partialSpeed = (int) _tbotInstance.InstanceSettings.AutoFarm.FleetSpeed / 10;
						if (!_calculationService.GetValidSpeedsForClass(_tbotInstance.UserData.userInfo.Class).Any(s => s == partialSpeed))
							partialSpeed = Speeds.HundredPercent;
					} else {
						partialSpeed = Speeds.HundredPercent;
					}

					var partialFleetId = await _fleetScheduler.SendFleet(fromCelestial, attackingShips, target.Celestial.Coordinate, Missions.Attack, partialSpeed);
					if (partialFleetId > (int) SendFleetCode.GenericError) {
						freeSlots--;
						dispatched = true;

						await RecordSentAttack(target, loot, fromCelestial, attackingShips, partialSpeed, predictedDebris, partialFleetId, throttlingDelayMs);
					} else if (partialFleetId == (int) SendFleetCode.AfterSleepTime) {
						return AttackDispatchResult.StopWorker;
					} else if (partialFleetId == (int) SendFleetCode.NotEnoughSlots) {
						_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
							"Another worker took the last available slot; keeping the attack pending for the next cycle.");
						stopAttacking = true;
					} else {
						_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
							$"Partial attack dispatch failed for {target.Celestial.Coordinate}.");
					}
				}

				if (!dispatched) {
					if (stopAttacking)
						return AttackDispatchResult.StopLoop;
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"No cargo type with available ships for target {target.Celestial.Coordinate}. Skipping target.");
					return AttackDispatchResult.Next;
				}
			} else {
				// Logs the freeSlots the decision was based on; re-reading UserData.slots.Free here could show a different number, since other workers update it concurrently.
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
					$"AutoFarm attack budget exhausted: {freeSlots} slots free (global), {slotBudget.AvailableSlots} AutoFarm slots available, {slotBudget.OwnedSlots}/{slotBudget.MaxSlots} AutoFarm slots used.");
				return AttackDispatchResult.StopLoop;
			}
			return AttackDispatchResult.Next;
		}
	}
}
