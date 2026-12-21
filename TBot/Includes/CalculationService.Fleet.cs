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
	// Fleet performance, expedition and distance calculations part of CalculationService; moved out without changing the logic.
	public partial class CalculationService {
		public int CalcShipCapacity(Buildables buildable, int hyperspaceTech, ServerData serverData, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			int baseCargo;
			int bonus = (hyperspaceTech * serverData.CargoHyperspaceTechMultiplier);
			switch (buildable) {
				case Buildables.SmallCargo:
					baseCargo = 5000;
					if (playerClass == CharacterClass.Collector)
						bonus += 25;
					break;
				case Buildables.LargeCargo:
					baseCargo = 25000;
					if (playerClass == CharacterClass.Collector)
						bonus += 25;
					break;
				case Buildables.LightFighter:
					baseCargo = 50;
					break;
				case Buildables.HeavyFighter:
					baseCargo = 100;
					break;
				case Buildables.Cruiser:
					baseCargo = 800;
					break;
				case Buildables.Battleship:
					baseCargo = 1500;
					break;
				case Buildables.ColonyShip:
					baseCargo = 7500;
					break;
				case Buildables.Recycler:
					baseCargo = 20000;
					if (playerClass == CharacterClass.General)
						bonus += 20;
					break;
				case Buildables.EspionageProbe:
					baseCargo = probeCargo;
					break;
				case Buildables.Bomber:
					baseCargo = 500;
					break;
				case Buildables.Destroyer:
					baseCargo = 2000;
					break;
				case Buildables.Deathstar:
					baseCargo = 1000000;
					break;
				case Buildables.Battlecruiser:
					baseCargo = 750;
					break;
				case Buildables.Reaper:
					baseCargo = 10000;
					break;
				case Buildables.Pathfinder:
					baseCargo = 10000;
					if (playerClass == CharacterClass.General)
						bonus += 25;
					break;
				default:
					return 0;
			}
			return baseCargo * (bonus + 100) / 100;
		}

		public int CalcShipCapacity(Buildables buildable, int hyperspaceTech, ServerData serverData, float buildableCargoBonus = 0, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			int baseCargo;
			int bonus = (hyperspaceTech * serverData.CargoHyperspaceTechMultiplier);
			switch (buildable) {
				case Buildables.SmallCargo:
					baseCargo = 5000;
					if (playerClass == CharacterClass.Collector)
						bonus += 25;
					break;
				case Buildables.LargeCargo:
					baseCargo = 25000;
					if (playerClass == CharacterClass.Collector)
						bonus += 25;
					break;
				case Buildables.LightFighter:
					baseCargo = 50;
					break;
				case Buildables.HeavyFighter:
					baseCargo = 100;
					break;
				case Buildables.Cruiser:
					baseCargo = 800;
					break;
				case Buildables.Battleship:
					baseCargo = 1500;
					break;
				case Buildables.ColonyShip:
					baseCargo = 7500;
					break;
				case Buildables.Recycler:
					baseCargo = 20000;
					if (playerClass == CharacterClass.General)
						bonus += 20;
					break;
				case Buildables.EspionageProbe:
					baseCargo = probeCargo;
					break;
				case Buildables.Bomber:
					baseCargo = 500;
					break;
				case Buildables.Destroyer:
					baseCargo = 2000;
					break;
				case Buildables.Deathstar:
					baseCargo = 1000000;
					break;
				case Buildables.Battlecruiser:
					baseCargo = 750;
					break;
				case Buildables.Reaper:
					baseCargo = 10000;
					break;
				case Buildables.Pathfinder:
					baseCargo = 10000;
					if (playerClass == CharacterClass.General)
						bonus += 25;
					break;
				default:
					return 0;
			}
			// Decimal arithmetic: in double, 379 of 4,100 hyperspace x lifeform combinations lost 0.01 (0.57 became 0.56).
			decimal totalBonus = Math.Round((decimal) bonus / 100, 2, MidpointRounding.ToZero) + Math.Round((decimal) buildableCargoBonus, 2, MidpointRounding.ToZero);
			int output = (int) Math.Floor(baseCargo + baseCargo * totalBonus);
			return output;
		}

		public int CalcShipFuelCapacity(Buildables buildable, ServerData serverData, int hyperspaceTech = 0, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			return CalcShipCapacity(buildable, hyperspaceTech, serverData, playerClass, probeCargo);
		}

		public long CalcFleetCapacity(Ships fleet, ServerData serverData, int hyperspaceTech = 0, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			long total = 0;
			foreach (PropertyInfo prop in fleet.GetType().GetProperties()) {
				long qty = (long) prop.GetValue(fleet, null);
				if (qty == 0)
					continue;
				if (Enum.TryParse<Buildables>(prop.Name, out Buildables buildable)) {
					float bonusCargo = 0;
					if (lfBonuses != null) {
						bonusCargo = lfBonuses.GetShipCargoBonus(buildable);
					}
					int oneCargo = CalcShipCapacity(buildable, hyperspaceTech, serverData, bonusCargo, playerClass, probeCargo);
					total += oneCargo * qty;
				}
			}
			return total;
		}

		public long CalcFleetFuelCapacity(Ships fleet, ServerData serverData, int hyperspaceTech = 0, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			long total = 0;
			foreach (PropertyInfo prop in fleet.GetType().GetProperties()) {
				long qty = (long) prop.GetValue(fleet, null);
				if (qty == 0)
					continue;
				if (Enum.TryParse<Buildables>(prop.Name, out Buildables buildable)) {
					int oneCargo = CalcShipFuelCapacity(buildable, serverData, hyperspaceTech, playerClass, probeCargo);
					total += oneCargo * qty;
				}
			}
			return total;
		}

	}
}
