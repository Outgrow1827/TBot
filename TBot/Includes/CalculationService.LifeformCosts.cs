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
	// Calculation service: lifeform cost bonuses and cheapest building.
	public partial class CalculationService {
		public float CalcLFBuildingsResourcesCostBonus(Celestial planet) {
			var output = 0;
			switch (planet.LFtype) {
				case LFTypes.Rocktal:
					output = planet.GetLevel(LFBuildables.Megalith);
					break;
				default:
					break;
			}
			return output;
		}

		public float CalcLFBuildingsPopulationCostBonus(Celestial planet) {
			var output = 0;
			switch (planet.LFtype) {
				case LFTypes.Rocktal:
					output = planet.GetLevel(LFBuildables.Megalith);
					break;
				default:
					break;
			}
			return output;
		}

		public float CalcLFBuildingPopulationTechCapBonus(Celestial planet) {
			var output = 0;
			switch (planet.LFtype) {
				case LFTypes.Kaelesh:
					output = 2 * planet.GetLevel(LFBuildables.PsionicModulator);
					break;
				default:
					break;
			}
			return output;
		}

		private LFBuildables GetLessExpensiveLFBuilding(Celestial planet, Resources Currentlfbuildingcost, LFBuildings maxlvlLFBuilding) {
			LFBuildables lessExpensiveLFBuild = LFBuildables.None;
			List<LFBuildables> possibleBuildings = GetOtherBuildings(planet.LFtype);
			var livingSpace = CalcLivingSpace(planet as Planet);

			float costReduction = CalcLFBuildingsResourcesCostBonus(planet);
			float popReduction = CalcLFBuildingsPopulationCostBonus(planet);

			possibleBuildings = possibleBuildings.Where(b => isUnlocked(planet, b))
				.Where(b => CalcPrice(b, GetNextLevel(planet, b), costReduction, 0, popReduction).ConvertedDeuterium < Currentlfbuildingcost.ConvertedDeuterium)
				.Where(b => CalcPrice(b, GetNextLevel(planet, b), costReduction, 0, popReduction).Population <= livingSpace)
				.Where(b => (int) GetNextLevel(planet, b) <= (int) maxlvlLFBuilding.GetLevel(b))
				.Where(b => planet.ResourcesProduction.Energy.CurrentProduction >= CalcPrice(b, GetNextLevel(planet, b), costReduction, 0, popReduction).Energy)
				.OrderBy(b => CalcPrice(b, GetNextLevel(planet, b), costReduction, 0, popReduction).ConvertedDeuterium)
				.ToList();

			if (possibleBuildings.Count > 0) {
				lessExpensiveLFBuild = possibleBuildings.First();
			} else {
				lessExpensiveLFBuild = LFBuildables.None;
			}

			return lessExpensiveLFBuild;
		}

		public LFBuildables GetLeastExpensiveLFBuilding(Celestial planet, LFBuildings maxlvlLFBuilding) {
			Resources nextlfcost = new();
			LFBuildables leastExpensiveLFBuild = LFBuildables.None;
			var livingSpace = CalcLivingSpace(planet as Planet);
			List<LFBuildables> possibleBuildings = GetOtherBuildings(planet.LFtype);

			float costReduction = CalcLFBuildingsResourcesCostBonus(planet);
			float popReduction = CalcLFBuildingsPopulationCostBonus(planet);

			possibleBuildings = possibleBuildings.Where(b => isUnlocked(planet, b))
				.Where(b => CalcPrice(b, GetNextLevel(planet, b), costReduction, 0, popReduction).Population <= livingSpace)
				.Where(b => (int) GetNextLevel(planet, b) <= (int) maxlvlLFBuilding.GetLevel(b))
				.Where(b => planet.ResourcesProduction.Energy.CurrentProduction >= CalcPrice(b, GetNextLevel(planet, b), costReduction, 0, popReduction).Energy)
				.OrderBy(b => CalcPrice(b, GetNextLevel(planet, b), costReduction, 0, popReduction).ConvertedDeuterium)
				.ToList();

			if (possibleBuildings.Count > 0) {
				leastExpensiveLFBuild = possibleBuildings.First();
			} else {
				leastExpensiveLFBuild = LFBuildables.None;
			}

			return leastExpensiveLFBuild;
		}
	}
}
