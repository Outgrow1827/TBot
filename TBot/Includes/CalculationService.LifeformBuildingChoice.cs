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
	// Calculation service: next lifeform building to build.
	public partial class CalculationService {
		public LFBuildables GetNextLFBuildingToBuild(Celestial planet, LFBuildings maxLFBuilding, bool preventIfMoreExpensiveThanNextMine = false, bool preventTechBuilding = false) {
			LFBuildables nextLFbuild = LFBuildables.None;
			if (planet is Moon || planet.LFtype == LFTypes.None) {
				return nextLFbuild;
			}

			float costReduction = CalcLFBuildingsResourcesCostBonus(planet);
			float popReduction = CalcLFBuildingsPopulationCostBonus(planet);
			float techPopReduction = CalcLFBuildingPopulationTechCapBonus(planet);

			LFBuildables foodBuilding = GetFoodBuilding(planet.LFtype);
			LFBuildables populationBuilding = GetPopulationBuilding(planet.LFtype);
			LFBuildables techBuilding = GetTechBuilding(planet.LFtype);
			LFBuildables T2Building = GetT2Building(planet.LFtype);
			LFBuildables T3Building = GetT3Building(planet.LFtype);

			Dictionary<LFBuildables, long> list = new();

			if (GetNextLevel(planet, foodBuilding) <= maxLFBuilding.GetLevel(foodBuilding) && planet.ResourcesProduction.Population.IsStarving()) {
				var requiredEnergy = CalcPrice(foodBuilding, GetNextLevel(planet, foodBuilding), costReduction, 0, popReduction).Energy;
				if (planet.ResourcesProduction.Energy.CurrentProduction >= requiredEnergy)
					return foodBuilding;
			}
			if (GetNextLevel(planet, foodBuilding) <= maxLFBuilding.GetLevel(foodBuilding) && planet.ResourcesProduction.Population.WillStarve()) {
				var requiredEnergy = CalcPrice(foodBuilding, GetNextLevel(planet, foodBuilding), costReduction, 0, popReduction).Energy;
				if (planet.ResourcesProduction.Energy.CurrentProduction >= requiredEnergy)
					list.Add(foodBuilding, CalcPrice(foodBuilding, GetNextLevel(planet, foodBuilding), costReduction, 0, popReduction).ConvertedDeuterium);
			}
			if (GetNextLevel(planet, populationBuilding) <= maxLFBuilding.GetLevel(populationBuilding) && planet.ResourcesProduction.Population.IsThereFoodForMore()) {
				list.Add(populationBuilding, CalcPrice(populationBuilding, GetNextLevel(planet, populationBuilding), costReduction, 0, popReduction).ConvertedDeuterium);
			}
			if (GetNextLevel(planet, populationBuilding) <= maxLFBuilding.GetLevel(populationBuilding) && planet.ResourcesProduction.Population.IsFull() && !list.Keys.Any(b => b == populationBuilding)) {
				list.Add(populationBuilding, CalcPrice(populationBuilding, GetNextLevel(planet, populationBuilding), costReduction, 0, popReduction).ConvertedDeuterium);
			}
			if (isUnlocked(planet, techBuilding) && GetNextLevel(planet, techBuilding) <= maxLFBuilding.GetLevel(techBuilding) && !preventTechBuilding) {
				list.Add(techBuilding, CalcPrice(techBuilding, GetNextLevel(planet, techBuilding), costReduction, 0, popReduction).ConvertedDeuterium);
			}
			if (planet.ResourcesProduction.Population.NeedsMoreT2(techPopReduction) || planet.ResourcesProduction.Population.NeedsMoreT3(techPopReduction)) {
				if (planet.ResourcesProduction.Population.NeedsMoreT2(techPopReduction) && isUnlocked(planet, T2Building) && GetNextLevel(planet, T2Building) <= maxLFBuilding.GetLevel(T2Building)) {
					if (CalcLivingSpace(planet as Planet) >= CalcPrice(T2Building, planet.GetLevel(T2Building) + 1, costReduction, 0, popReduction).Population) {
						Resources xCostBuildable = CalcPrice(T2Building, GetNextLevel(planet, T2Building), costReduction, 0, popReduction);
						if (xCostBuildable.Population <= planet.Resources.Population) {
							list.Add(T2Building, CalcPrice(T2Building, GetNextLevel(planet, T2Building), costReduction, 0, popReduction).ConvertedDeuterium);
						}
					}
				}
				else if (planet.ResourcesProduction.Population.NeedsMoreT3(techPopReduction)) {										
					if (isUnlocked(planet, T2Building)) {
						if (CalcLivingSpace(planet as Planet) >= CalcPrice(T2Building, planet.GetLevel(T2Building) + 1, costReduction, 0, popReduction).Population && GetNextLevel(planet, T2Building) <= maxLFBuilding.GetLevel(T2Building)) {
							Resources xCostBuildable = CalcPrice(T2Building, GetNextLevel(planet, T2Building), costReduction, 0, popReduction);
							if (xCostBuildable.Population <= planet.Resources.Population) {
								list.Add(T2Building, CalcPrice(T2Building, GetNextLevel(planet, T2Building), costReduction, 0, popReduction).ConvertedDeuterium);
							}
						}
					}
					if (isUnlocked(planet, T3Building)) {
						if (CalcLivingSpace(planet as Planet) >= CalcPrice(T3Building, planet.GetLevel(T3Building) + 1, costReduction, 0, popReduction).Population && GetNextLevel(planet, T3Building) <= maxLFBuilding.GetLevel(T3Building)) {
							Resources xCostBuildable = CalcPrice(T3Building, GetNextLevel(planet, T3Building), costReduction, 0, popReduction);
							if (xCostBuildable.Population <= planet.Resources.Population) {
								list.Add(T3Building, CalcPrice(T3Building, GetNextLevel(planet, T3Building), costReduction, 0, popReduction).ConvertedDeuterium);
							}
						}
					}					
				}				
			}

			var leastExpensiveBuilding = GetLeastExpensiveLFBuilding(planet, maxLFBuilding);
			if (leastExpensiveBuilding != LFBuildables.None)
				list.Add(leastExpensiveBuilding, CalcPrice(leastExpensiveBuilding, GetNextLevel(planet, leastExpensiveBuilding), costReduction, 0, popReduction).ConvertedDeuterium);

			if (list.Count == 0) {
				if (GetNextLevel(planet, foodBuilding) <= maxLFBuilding.GetLevel(foodBuilding)) {
					list.Add(foodBuilding, CalcPrice(foodBuilding, GetNextLevel(planet, foodBuilding), costReduction, 0, popReduction).ConvertedDeuterium);
				}
				if (GetNextLevel(planet, populationBuilding) <= maxLFBuilding.GetLevel(populationBuilding)) {
					list.Add(populationBuilding, CalcPrice(populationBuilding, GetNextLevel(planet, populationBuilding), costReduction, 0, popReduction).ConvertedDeuterium);
				}
			}

			if (list.Count > 0) {
				nextLFbuild = list.OrderBy(x => x.Value).First().Key;
			}
			
			if (preventIfMoreExpensiveThanNextMine) {
				var nextlvl = GetNextLevel(planet, nextLFbuild);
				var nextlvlcost = CalcPrice(nextLFbuild, nextlvl, costReduction, 0, popReduction);
				var nextMine = GetNextMineToBuild(planet as Planet, 100, 100, 100, false);
				var nextMineCost = CalcPrice(nextMine, GetNextLevel(planet, nextMine));
				if (nextlvlcost.ConvertedDeuterium > nextMineCost.ConvertedDeuterium) {
					_logger.WriteLog(LogLevel.Debug, LogSender.Brain, $"{nextLFbuild.ToString()} level {nextlvl} is more expensive than this planet's next mine, build {nextMine.ToString()} first.");
					nextLFbuild = LFBuildables.None;
				}
			}
			return nextLFbuild;
		}

		public LFBuildables GetPopulationBuilding(LFTypes LFtype) {
			LFBuildables populationBuilding = LFBuildables.None;
			if (LFtype == LFTypes.Humans) {
				populationBuilding = LFBuildables.ResidentialSector;
			} else if (LFtype == LFTypes.Rocktal) {
				populationBuilding = LFBuildables.MeditationEnclave;
			} else if (LFtype == LFTypes.Mechas) {
				populationBuilding = LFBuildables.AssemblyLine;
			} else if (LFtype == LFTypes.Kaelesh) {
				populationBuilding = LFBuildables.Sanctuary;
			}
			return populationBuilding;
		}

		public LFBuildables GetFoodBuilding(LFTypes LFtype) {
			LFBuildables foodBuilding = LFBuildables.None;
			if (LFtype == LFTypes.Humans) {
				foodBuilding = LFBuildables.BiosphereFarm;
			} else if (LFtype == LFTypes.Rocktal) {
				foodBuilding = LFBuildables.CrystalFarm;
			} else if (LFtype == LFTypes.Mechas) {
				foodBuilding = LFBuildables.FusionCellFactory;
			} else if (LFtype == LFTypes.Kaelesh) {
				foodBuilding = LFBuildables.AntimatterCondenser;
			}
			return foodBuilding;
		}

		public LFBuildables GetTechBuilding(LFTypes LFtype) {
			LFBuildables techBuilding = LFBuildables.None;
			if (LFtype == LFTypes.Humans) {
				techBuilding = LFBuildables.ResearchCentre;
			} else if (LFtype == LFTypes.Rocktal) {
				techBuilding = LFBuildables.RuneTechnologium;
			} else if (LFtype == LFTypes.Mechas) {
				techBuilding = LFBuildables.RoboticsResearchCentre;
			} else if (LFtype == LFTypes.Kaelesh) {
				techBuilding = LFBuildables.VortexChamber;
			}
			return techBuilding;
		}

		public LFBuildables GetT2Building(LFTypes LFtype) {
			LFBuildables t2Building = LFBuildables.None;
			if (LFtype == LFTypes.Humans) {
				t2Building = LFBuildables.AcademyOfSciences;
			} else if (LFtype == LFTypes.Rocktal) {
				t2Building = LFBuildables.RuneForge;
			} else if (LFtype == LFTypes.Mechas) {
				t2Building = LFBuildables.UpdateNetwork;
			} else if (LFtype == LFTypes.Kaelesh) {
				t2Building = LFBuildables.HallsOfRealisation;
			}
			return t2Building;
		}

		public LFBuildables GetT3Building(LFTypes LFtype) {
			LFBuildables t3Building = LFBuildables.None;
			if (LFtype == LFTypes.Humans) {
				t3Building = LFBuildables.NeuroCalibrationCentre;
			} else if (LFtype == LFTypes.Rocktal) {
				t3Building = LFBuildables.Oriktorium;
			} else if (LFtype == LFTypes.Mechas) {
				t3Building = LFBuildables.QuantumComputerCentre;
			} else if (LFtype == LFTypes.Kaelesh) {
				t3Building = LFBuildables.ForumOfTranscendence;
			}
			return t3Building;
		}

		public List<LFBuildables> GetOtherBuildings(LFTypes LFtype) {
			List<LFBuildables> list = new();
			if (LFtype == LFTypes.Humans) {
				list.Add(LFBuildables.HighEnergySmelting);
				list.Add(LFBuildables.FoodSilo);
				list.Add(LFBuildables.FusionPoweredProduction);
				list.Add(LFBuildables.Skyscraper);
				list.Add(LFBuildables.BiotechLab);
				list.Add(LFBuildables.Metropolis);
				list.Add(LFBuildables.PlanetaryShield);
			} else if (LFtype == LFTypes.Rocktal) {
				list.Add(LFBuildables.MagmaForge);
				list.Add(LFBuildables.DisruptionChamber);
				list.Add(LFBuildables.Megalith);
				list.Add(LFBuildables.CrystalRefinery);
				list.Add(LFBuildables.DeuteriumSynthesiser);
				list.Add(LFBuildables.MineralResearchCentre);
				list.Add(LFBuildables.AdvancedRecyclingPlant);
			} else if (LFtype == LFTypes.Mechas) {
				list.Add(LFBuildables.AutomatisedAssemblyCentre);
				list.Add(LFBuildables.HighPerformanceTransformer);
				list.Add(LFBuildables.MicrochipAssemblyLine);
				list.Add(LFBuildables.ProductionAssemblyHall);
				list.Add(LFBuildables.HighPerformanceSynthesiser);
				list.Add(LFBuildables.ChipMassProduction);
				list.Add(LFBuildables.NanoRepairBots);
			} else if (LFtype == LFTypes.Kaelesh) {
				list.Add(LFBuildables.AntimatterConvector);
				list.Add(LFBuildables.CloningLaboratory);
				list.Add(LFBuildables.ChrysalisAccelerator);
				list.Add(LFBuildables.BioModifier);
				list.Add(LFBuildables.PsionicModulator);
				list.Add(LFBuildables.ShipManufacturingHall);
				list.Add(LFBuildables.SupraRefractor);
			}
			return list;
		}
	}
}
