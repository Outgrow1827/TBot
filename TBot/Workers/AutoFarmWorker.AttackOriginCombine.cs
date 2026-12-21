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
	// Mixed fleet at one origin: the primary cargo type topped up with the other enabled cargo types until the loot fits, taken out of FindAttackOrigin unchanged apart from the result.
	public partial class AutoFarmWorker {
		private bool TryCombineCargoTypes(FarmTarget target, Buildables cargoShip, Celestial tempCelestial, long availablePrimary, long minKeep, ref long numCargo, ref Ships attackingShips) {
			var fallbackTypes = GetAllowedFarmCargoShips().Where(t => t != cargoShip).ToList();
			if (fallbackTypes.Count > 0) {
				long totalLoot = target.Report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources;
				long coveredCapacity = _calculationService.CalcFleetCapacity(new Ships().Add(cargoShip, availablePrimary), _tbotInstance.UserData.serverData, _tbotInstance.UserData.researches.HyperspaceTechnology, tempCelestial.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
				var combined = new Ships().Add(cargoShip, availablePrimary);
				var contributionsLog = new List<string>();
				foreach (var fallbackType in fallbackTypes) {
					if (coveredCapacity >= totalLoot) break;
					long remainingCapacity = Math.Max(0, totalLoot - coveredCapacity);
					long capacityPerShip = _calculationService.CalcFleetCapacity(new Ships().Add(fallbackType, 1), _tbotInstance.UserData.serverData, _tbotInstance.UserData.researches.HyperspaceTechnology, tempCelestial.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
					if (capacityPerShip <= 0) continue;
					long neededOfType = (long) Math.Ceiling(remainingCapacity / (double) capacityPerShip);
					if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "CargoSurplusPercentage") && (double) _tbotInstance.InstanceSettings.AutoFarm.CargoSurplusPercentage > 0) {
						neededOfType = (long) Math.Round(neededOfType + (neededOfType / 100 * (double) _tbotInstance.InstanceSettings.AutoFarm.CargoSurplusPercentage), 0);
					}
					long availableOfType = Math.Max(0, tempCelestial.Ships.GetAmount(fallbackType) - minKeep);
					long usedOfType = Math.Min(neededOfType, availableOfType);
					if (usedOfType <= 0) continue;
					combined.Add(fallbackType, usedOfType);
					coveredCapacity += _calculationService.CalcFleetCapacity(new Ships().Add(fallbackType, usedOfType), _tbotInstance.UserData.serverData, _tbotInstance.UserData.researches.HyperspaceTechnology, tempCelestial.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.serverData.ProbeCargo);
					contributionsLog.Add($"{usedOfType} {fallbackType}");
				}
				// With no primary cargo ships available, the reported primary switches to whichever fallback type actually carries the fleet.
				if (coveredCapacity >= totalLoot) {
					if (availablePrimary > 0) {
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Insufficient {cargoShip} on {tempCelestial.Coordinate} ({availablePrimary}/{numCargo}), combining with {string.Join(", ", contributionsLog)}.");
					} else {
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"No {cargoShip} on {tempCelestial.Coordinate}, using {string.Join(", ", contributionsLog)} instead.");
					}
					attackingShips = combined;
					numCargo = availablePrimary; // kept as the primary-type count for downstream logging only
					return true;
				}
			}
			return false;
		}
	}
}
