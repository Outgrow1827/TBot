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
	// Origin choice of one AutoFarm attack: the closest celestial with enough cargo ships and fuel, building cargos when allowed, taken out of Execute unchanged.
	public partial class AutoFarmWorker {
		private async Task<(Celestial FromCelestial, long NumCargo, Ships AttackingShips, Celestial TempCelestial)> FindAttackOrigin(FarmTarget target, List<Celestial> closestCelestials, Buildables cargoShip, long numCargo, Ships attackingShips, Celestial tempCelestial, decimal lootFuelRatio) {
			Celestial fromCelestial = null;
			foreach (var c in closestCelestials) {
				tempCelestial = await _tbotOgameBridge.UpdatePlanet(c, UpdateTypes.Ships);
				tempCelestial = await _tbotOgameBridge.UpdatePlanet(tempCelestial, UpdateTypes.Resources);
				tempCelestial = await _tbotOgameBridge.UpdatePlanet(tempCelestial, UpdateTypes.LFBonuses);

				// The primary cargo type is topped up with every other enabled cargo type at the same origin, so the fleet is mixed instead of switching types; capacity per type scales linearly from a single ship.
				long minKeep = (long) _tbotInstance.InstanceSettings.AutoFarm.MinCargosToKeep;
				long availablePrimary = tempCelestial.Ships != null ? Math.Max(0, tempCelestial.Ships.GetAmount(cargoShip) - minKeep) : 0;
				bool hasEnough = availablePrimary >= numCargo;
				if (!hasEnough && tempCelestial.Ships != null) {
					hasEnough = TryCombineCargoTypes(target, cargoShip, tempCelestial, availablePrimary, minKeep, ref numCargo, ref attackingShips);
				}
				if (hasEnough) {
					FleetPrediction prediction = PredictAttackFromOrigin(target, tempCelestial, attackingShips, lootFuelRatio);

					if (
						(
							!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "MaxFlightTime") ||
							(long) _tbotInstance.InstanceSettings.AutoFarm.MaxFlightTime == 0 ||
							prediction.Time <= (long) _tbotInstance.InstanceSettings.AutoFarm.MaxFlightTime
						) &&
						prediction.Fuel <= tempCelestial.Resources.Deuterium
					) {
						fromCelestial = tempCelestial;
						break;
					}
				}
			}

			if (fromCelestial == null) {
				var buildPick = await FindOriginByBuildingCargos(target, closestCelestials, cargoShip, numCargo, attackingShips, tempCelestial, lootFuelRatio);
				fromCelestial = buildPick.FromCelestial;
				numCargo = buildPick.NumCargo;
				tempCelestial = buildPick.TempCelestial;
			}
			return (fromCelestial, numCargo, attackingShips, tempCelestial);
		}
	}
}
