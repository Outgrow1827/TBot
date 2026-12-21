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
	// Lifeform calculations part of CalculationService; moved out without changing the logic.
	public partial class CalculationService {
		public Buildings GetMaxBuildings(int maxMetalMine, int maxCrystalMine, int maxDeuteriumSynthetizer, int maxSolarPlant, int maxFusionReactor, int maxMetalStorage, int maxCrystalStorage, int maxDeuteriumTank) {
			return new() {
				MetalMine = maxMetalMine,
				CrystalMine = maxCrystalMine,
				DeuteriumSynthesizer = maxDeuteriumSynthetizer,
				SolarPlant = maxSolarPlant,
				FusionReactor = maxFusionReactor,
				MetalStorage = maxMetalStorage,
				CrystalStorage = maxCrystalStorage,
				DeuteriumTank = maxDeuteriumTank
			};
		}
		public Facilities GetMaxFacilities(int maxRoboticsFactory, int maxShipyard, int maxResearchLab, int maxMissileSilo, int maxNaniteFactory, int maxTerraformer, int maxSpaceDock) {
			return new() {
				RoboticsFactory = maxRoboticsFactory,
				Shipyard = maxShipyard,
				ResearchLab = maxResearchLab,
				MissileSilo = maxMissileSilo,
				NaniteFactory = maxNaniteFactory,
				Terraformer = maxTerraformer,
				SpaceDock = maxSpaceDock
			};
		}

		public Facilities GetMaxLunarFacilities(int maxLunarBase, int maxLunarShipyard, int maxLunarRoboticsFactory, int maxSensorPhalanx, int maxJumpGate) {
			return new() {
				LunarBase = maxLunarBase,
				Shipyard = maxLunarShipyard,
				RoboticsFactory = maxLunarRoboticsFactory,
				SensorPhalanx = maxSensorPhalanx,
				JumpGate = maxJumpGate
			};
		}

		private Dictionary<LFBuildables, int> GetLFBuildingRequirements(LFBuildables buildable) {
			var rez = new Dictionary<LFBuildables, int>();
			//Humans
			if (buildable == LFBuildables.ResearchCentre) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 21 }, { LFBuildables.BiosphereFarm, 22 } };
			} else if (buildable == LFBuildables.AcademyOfSciences) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 41 } };
			} else if (buildable == LFBuildables.NeuroCalibrationCentre) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 41 }, { LFBuildables.AcademyOfSciences, 1 }, { LFBuildables.FusionPoweredProduction, 1 }, { LFBuildables.Skyscraper, 5 } };
			} else if (buildable == LFBuildables.HighEnergySmelting) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 21 }, { LFBuildables.BiosphereFarm, 22 }, { LFBuildables.ResearchCentre, 5 } };
			} else if (buildable == LFBuildables.FoodSilo) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 21 }, { LFBuildables.BiosphereFarm, 22 }, { LFBuildables.ResearchCentre, 5 }, { LFBuildables.HighEnergySmelting, 3 } };
			} else if (buildable == LFBuildables.FusionPoweredProduction) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 41 }, { LFBuildables.AcademyOfSciences, 1 } };
			} else if (buildable == LFBuildables.Skyscraper) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 41 }, { LFBuildables.AcademyOfSciences, 1 }, { LFBuildables.FusionPoweredProduction, 1 } };
			} else if (buildable == LFBuildables.BiotechLab) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 41 }, { LFBuildables.AcademyOfSciences, 1 }, { LFBuildables.FusionPoweredProduction, 2 } };
			} else if (buildable == LFBuildables.Metropolis) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 41 }, { LFBuildables.AcademyOfSciences, 1 }, { LFBuildables.FusionPoweredProduction, 1 }, { LFBuildables.Skyscraper, 6 }, { LFBuildables.NeuroCalibrationCentre, 1 } };
			} else if (buildable == LFBuildables.PlanetaryShield) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.ResidentialSector, 41 }, { LFBuildables.BiosphereFarm, 22 }, { LFBuildables.ResearchCentre, 5 }, { LFBuildables.AcademyOfSciences, 1 }, { LFBuildables.FusionPoweredProduction, 5 }, { LFBuildables.Skyscraper, 6 }, { LFBuildables.HighEnergySmelting, 3 }, { LFBuildables.Metropolis, 5 }, { LFBuildables.FoodSilo, 4 }, { LFBuildables.NeuroCalibrationCentre, 5 } };
			}
			//Rocktal
			else if (buildable == LFBuildables.RuneTechnologium) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 21 }, { LFBuildables.CrystalFarm, 22 } };
			} else if (buildable == LFBuildables.RuneForge) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 41 } };
			} else if (buildable == LFBuildables.Oriktorium) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 41 }, { LFBuildables.RuneForge, 1 }, { LFBuildables.Megalith, 1 }, { LFBuildables.CrystalRefinery, 5 } };
			} else if (buildable == LFBuildables.MagmaForge) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 21 }, { LFBuildables.CrystalFarm, 22 }, { LFBuildables.RuneTechnologium, 5 } };
			} else if (buildable == LFBuildables.DisruptionChamber) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 21 }, { LFBuildables.CrystalFarm, 22 }, { LFBuildables.RuneTechnologium, 5 }, { LFBuildables.MagmaForge, 3 } };
			} else if (buildable == LFBuildables.Megalith) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 41 }, { LFBuildables.RuneForge, 1 } };
			} else if (buildable == LFBuildables.CrystalRefinery) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 41 }, { LFBuildables.RuneForge, 1 }, { LFBuildables.Megalith, 1 } };
			} else if (buildable == LFBuildables.DeuteriumSynthesiser) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 41 }, { LFBuildables.RuneForge, 1 }, { LFBuildables.Megalith, 2 } };
			} else if (buildable == LFBuildables.MineralResearchCentre) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 41 }, { LFBuildables.RuneForge, 1 }, { LFBuildables.Megalith, 1 }, { LFBuildables.CrystalRefinery, 6 }, { LFBuildables.Oriktorium, 1 } };
			} else if (buildable == LFBuildables.AdvancedRecyclingPlant) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.MeditationEnclave, 41 }, { LFBuildables.CrystalFarm, 22 }, { LFBuildables.RuneForge, 1 }, { LFBuildables.Megalith, 5 }, { LFBuildables.CrystalRefinery, 6 }, { LFBuildables.Oriktorium, 5 }, { LFBuildables.RuneTechnologium, 5 }, { LFBuildables.MagmaForge, 3 }, { LFBuildables.DisruptionChamber, 4 }, { LFBuildables.MineralResearchCentre, 5 } };
			}
			//Mechas
			else if (buildable == LFBuildables.RoboticsResearchCentre) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 17 }, { LFBuildables.FusionCellFactory, 20 } };
			} else if (buildable == LFBuildables.UpdateNetwork) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 41 } };
			} else if (buildable == LFBuildables.QuantumComputerCentre) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 41 }, { LFBuildables.UpdateNetwork, 1 }, { LFBuildables.MicrochipAssemblyLine, 1 }, { LFBuildables.ProductionAssemblyHall, 5 } };
			} else if (buildable == LFBuildables.AutomatisedAssemblyCentre) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 17 }, { LFBuildables.FusionCellFactory, 20 }, { LFBuildables.RoboticsResearchCentre, 5 } };
			} else if (buildable == LFBuildables.HighPerformanceTransformer) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 17 }, { LFBuildables.FusionCellFactory, 20 }, { LFBuildables.RoboticsResearchCentre, 5 }, { LFBuildables.AutomatisedAssemblyCentre, 3 } };
			} else if (buildable == LFBuildables.MicrochipAssemblyLine) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 41 }, { LFBuildables.UpdateNetwork, 1 } };
			} else if (buildable == LFBuildables.ProductionAssemblyHall) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 41 }, { LFBuildables.UpdateNetwork, 1 }, { LFBuildables.MicrochipAssemblyLine, 1 } };
			} else if (buildable == LFBuildables.HighPerformanceSynthesiser) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 41 }, { LFBuildables.UpdateNetwork, 1 }, { LFBuildables.MicrochipAssemblyLine, 2 } };
			} else if (buildable == LFBuildables.ChipMassProduction) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 41 }, { LFBuildables.UpdateNetwork, 1 }, { LFBuildables.MicrochipAssemblyLine, 1 }, { LFBuildables.ProductionAssemblyHall, 6 }, { LFBuildables.QuantumComputerCentre, 1 } };
			} else if (buildable == LFBuildables.NanoRepairBots) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.AssemblyLine, 41 }, { LFBuildables.FusionCellFactory, 20 }, { LFBuildables.MicrochipAssemblyLine, 5 }, { LFBuildables.RoboticsResearchCentre, 5 }, { LFBuildables.HighPerformanceTransformer, 4 }, { LFBuildables.ProductionAssemblyHall, 6 }, { LFBuildables.QuantumComputerCentre, 5 }, { LFBuildables.ChipMassProduction, 5 } };
			}
			//Kaelesh
			else if (buildable == LFBuildables.VortexChamber) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 20 }, { LFBuildables.AntimatterCondenser, 21 } };
			} else if (buildable == LFBuildables.HallsOfRealisation) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 42 } };
			} else if (buildable == LFBuildables.ForumOfTranscendence) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 42 }, { LFBuildables.HallsOfRealisation, 1 }, { LFBuildables.ChrysalisAccelerator, 1 }, { LFBuildables.BioModifier, 5 } };
			} else if (buildable == LFBuildables.AntimatterConvector) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 20 }, { LFBuildables.AntimatterCondenser, 21 }, { LFBuildables.VortexChamber, 5 } };
			} else if (buildable == LFBuildables.CloningLaboratory) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 20 }, { LFBuildables.AntimatterCondenser, 21 }, { LFBuildables.VortexChamber, 5 }, { LFBuildables.AntimatterConvector, 3 } };
			} else if (buildable == LFBuildables.ChrysalisAccelerator) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 42 }, { LFBuildables.HallsOfRealisation, 1 } };
			} else if (buildable == LFBuildables.BioModifier) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 42 }, { LFBuildables.HallsOfRealisation, 1 }, { LFBuildables.ChrysalisAccelerator, 1 } };
			} else if (buildable == LFBuildables.PsionicModulator) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 42 }, { LFBuildables.HallsOfRealisation, 1 }, { LFBuildables.ChrysalisAccelerator, 2 } };
			} else if (buildable == LFBuildables.ShipManufacturingHall) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 42 }, { LFBuildables.HallsOfRealisation, 1 }, { LFBuildables.ChrysalisAccelerator, 1 }, { LFBuildables.BioModifier, 6 }, { LFBuildables.ForumOfTranscendence, 1 } };
			} else if (buildable == LFBuildables.SupraRefractor) {
				rez = new Dictionary<LFBuildables, int> { { LFBuildables.Sanctuary, 42 }, { LFBuildables.AntimatterCondenser, 21 }, { LFBuildables.VortexChamber, 5 }, { LFBuildables.AntimatterConvector, 3 }, { LFBuildables.CloningLaboratory, 4 }, { LFBuildables.HallsOfRealisation, 1 }, { LFBuildables.ChrysalisAccelerator, 5 }, { LFBuildables.BioModifier, 6 }, { LFBuildables.ShipManufacturingHall, 5 }, { LFBuildables.ForumOfTranscendence, 5 } };
			}

			return rez;
		}

		public bool isUnlocked(Celestial celestial, LFBuildables buildable) {
			var LFproperties = celestial.LFBuildings.GetType();
			var reqlist = GetLFBuildingRequirements(buildable);

			if (reqlist.Count == 0)
				return true; //nextBuilding do not need requirement (base building)

			foreach (var item in reqlist) {
				var lv = celestial.GetLevel(item.Key);
				if (lv < item.Value)
					return false;
			}
			return true;
		}

		public long CalcSatisfied(Planet planet) {
			var popuFactory = GetPopulationBuilding(planet.LFtype);
			var popuFactoryLevel = planet.GetLevel(popuFactory);
			var foodFactory = GetFoodBuilding(planet.LFtype);
			var foodFactoryLevel = planet.GetLevel(foodFactory);
			var populationBonus = CalcLivingSpaceBonus(planet);
			var foodProductionBonus = CalcFoodProductionBonus(planet);
			var foodConsumptionBonus = CalcFoodConsumptionBonus(planet);
			return CalcSatisfied(popuFactory, popuFactoryLevel, foodFactory, foodFactoryLevel, populationBonus, foodProductionBonus, foodConsumptionBonus);
		}

		public long CalcSatisfied(LFBuildables populationFactory, int populationFactoryLevel, LFBuildables foodFactory, int foodFactoryLevel, double populationBonus = 0, double foodProductionBonus = 0, double foodConsumptionBonus = 0) {
			long livingSpace = CalcLivingSpace(populationFactory, populationFactoryLevel, populationBonus);
			long foodConsumption = CalcFoodConsumption(populationFactory, populationFactoryLevel, foodConsumptionBonus);
			long foodProduction = CalcFoodProduction(foodFactory, foodFactoryLevel, foodProductionBonus);
			return (long) Math.Floor(((double) foodProduction / (double) foodConsumption) * (double) livingSpace);
		}

		public LFTechno GetNextLFTechToBuild(Celestial celestial, LFTechs MaxReasearchLevel) {
			// Previously required level > 0 (already started in-game) before the bot would touch a
			// tech, so a fresh tech at level 0 was never picked even if its MaxTechsXX setting allowed
			// it - selection had to happen manually in-game first. Now any tech the player hasn't
			// capped at 0 in settings is eligible from level 0 onward, so which tech starts first is
			// controlled purely by MaxTechsXX (set the ones you don't want touched yet to 0).
			foreach (LFTechno nextLFTech in Enum.GetValues<LFTechno>()) {
				if (!celestial.LFTechs.IsSelected(nextLFTech)) {
					continue;
				}

				if (GetNextLevel(celestial, nextLFTech) <= MaxReasearchLevel.GetLevel(nextLFTech)) {
					//Console.WriteLine($"-----------------------------> {nextLFTech}: {GetNextLevel(celestial, nextLFTech)} / {MaxReasearchLevel.GetLevel(nextLFTech)}");
					return nextLFTech;
				}
			}
			return LFTechno.None;
		}

		public LFTechno GetLessExpensiveLFTechToBuild(Celestial celestial, Resources currentcost, LFTechs MaxReasearchLevel, double costReduction = 0) {
			LFTechno nextLFtech = LFTechno.None;
			Resource nextLFtechcost = new();
			foreach (LFTechno next in Enum.GetValues<LFTechno>()) {
				if (!celestial.LFTechs.IsSelected(next)) {
					continue;
				}

				if (GetNextLevel(celestial, next) <= MaxReasearchLevel.GetLevel(next)) {
					//Console.WriteLine($"-----------------------------> {next}: {GetNextLevel(celestial, next)} / {MaxReasearchLevel.GetLevel(next)}");
					var nextLFtechlvl = GetNextLevel(celestial, next);
					Resources newcost = CalcPrice(next, nextLFtechlvl, costReduction);
					if (newcost.ConvertedDeuterium < currentcost.ConvertedDeuterium) {
						currentcost = newcost;
						nextLFtech = next;
					}
				}
			}
			return nextLFtech;
		}
	}
}
