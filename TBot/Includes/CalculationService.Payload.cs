using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Numerics;
using Tbot.Services;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TBot.Common.Logging;
using TBot.Model;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Operations;
using System.Reflection.Emit;
using System.Data;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Tbot.Includes {
	// Calculation service: optimal farm speed and cargo ships for a payload.
	public partial class CalculationService {
		public decimal CalcOptimalFarmSpeed(Coordinate origin, Coordinate destination, Ships ships, Resources loot, decimal ratio, long maxFlightTime, Researches researches, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			var speeds = GetValidSpeedsForClass(playerClass);
			var speedPredictions = new Dictionary<decimal, FleetPrediction>();
			var maxFuel = loot.ConvertedDeuterium * ratio;
			foreach (var speed in speeds) {
				speedPredictions.Add(speed, CalcFleetPrediction(origin, destination, ships, Missions.Attack, speed, researches, serverData, lfBonuses, playerClass, allyClass));
			}
			if (speedPredictions.Any(p => p.Value.Fuel < maxFuel && p.Value.Time < maxFlightTime)) {
				return speedPredictions
				.Where(p => p.Value.Fuel < maxFuel)
				.Where(p => p.Value.Time < maxFlightTime)
				.OrderByDescending(p => p.Key)
				.First()
				.Key;
			} else {
				return Speeds.HundredPercent;
			}
		}

		public decimal CalcOptimalFarmSpeed(Celestial origin, Coordinate destination, Ships ships, Resources loot, decimal ratio, long maxFlightTime, Researches researches, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			return CalcOptimalFarmSpeed(origin.Coordinate, destination, ships, loot, ratio, maxFlightTime, researches, serverData, lfBonuses, playerClass, allyClass);
		}

		public Resources CalcMaxTransportableResources(Ships ships, Resources resources, int hyperspaceTech, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, long deutToLeave = 0, int probeCargo = 0) {
			var capacity = CalcFleetCapacity(ships, serverData, hyperspaceTech, lfBonuses, playerClass, probeCargo);
			if (resources.TotalResources <= capacity) {
				return new Resources { Deuterium = resources.Deuterium - deutToLeave, Crystal = resources.Crystal, Metal = resources.Metal };
			} else {
				if (resources.Deuterium - deutToLeave > capacity) {
					return new Resources { Deuterium = capacity };
				} else if (capacity >= resources.Deuterium - deutToLeave && capacity < (resources.Deuterium - deutToLeave + resources.Crystal)) {
					return new Resources { Deuterium = resources.Deuterium - deutToLeave, Crystal = (capacity - resources.Deuterium + deutToLeave) };
				} else if (capacity >= (resources.Deuterium - deutToLeave + resources.Crystal) && capacity < resources.TotalResources) {
					return new Resources { Deuterium = resources.Deuterium - deutToLeave, Crystal = resources.Crystal, Metal = (capacity - resources.Deuterium + deutToLeave - resources.Crystal) };
				} else
					return resources;
			}
		}

		public long CalcShipNumberForPayload(Resources payload, Buildables buildable, int hyperspaceTech, ServerData serverData, float cargoBonus = 0, CharacterClass playerClass = CharacterClass.NoClass, int probeCapacity = 0) {
			// CalcShipCapacity returns 0 for non-cargo buildables, and dividing by it would cast Infinity to a garbage ship count.
			int capacity = CalcShipCapacity(buildable, hyperspaceTech, serverData, cargoBonus, playerClass, probeCapacity);
			if (capacity <= 0)
				return 0;
			return (long) Math.Round(((float) payload.TotalResources / (float) capacity), MidpointRounding.ToPositiveInfinity);
		}

		// Same 3 cargo-capable types AutoFarm combines (GetAllowedFarmCargoShips), biggest capacity first.
		public static readonly Buildables[] CargoCapableShipTypes = { Buildables.LargeCargo, Buildables.SmallCargo, Buildables.Pathfinder };

		// Counts every cargo type actually present at the origin, not just the configured CargoType, so an origin with the "wrong" ship still gets capacity.
		public Ships CalcCargoShipsForPayload(Ships availableAtOrigin, Resources payload, int hyperspaceTech, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			var result = new Ships();
			long remainingCapacityNeeded = payload.TotalResources;
			foreach (var buildable in CargoCapableShipTypes) {
				if (remainingCapacityNeeded <= 0)
					break;
				long ownedAtOrigin = availableAtOrigin.GetAmount(buildable);
				if (ownedAtOrigin <= 0)
					continue;
				float bonusCargo = lfBonuses?.GetShipCargoBonus(buildable) ?? 0;
				int oneShipCapacity = CalcShipCapacity(buildable, hyperspaceTech, serverData, bonusCargo, playerClass, probeCargo);
				if (oneShipCapacity <= 0)
					continue;
				long needed = (long) Math.Min(ownedAtOrigin, Math.Ceiling((double) remainingCapacityNeeded / oneShipCapacity));
				result.Add(buildable, needed);
				remainingCapacityNeeded -= needed * oneShipCapacity;
			}
			return result;
		}
	}
}
