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
	// Build and research decision logic part of CalculationService; moved out without changing the logic.
	public partial class CalculationService {
		// True when a resource is already sitting at/above its storage cap right now - production is
		// being wasted every cycle it stays this way, unlike negative energy (which the game throttles
		// down automatically, a reversible loss, not a destructive one).
		private bool IsStorageOverflowing(Planet planet) {
			// Resources/Buildings can be null here if a prior update for this planet was skipped
			// (eg. a network timeout mid-cycle - "An error has occurred with update Buildings.
			// Skipping update" - leaves the celestial's cached data incomplete but the caller still
			// proceeds to GetNextBuildingToBuild with it). Treat unknown as "not overflowing" rather
			// than crash the whole AutoMine cycle for this celestial.
			if (planet.Resources == null || planet.Buildings == null)
				return false;
			return planet.Resources.Metal >= CalcDepositCapacity(planet.Buildings.MetalStorage)
				|| planet.Resources.Crystal >= CalcDepositCapacity(planet.Buildings.CrystalStorage)
				|| planet.Resources.Deuterium >= CalcDepositCapacity(planet.Buildings.DeuteriumTank);
		}

		public Buildables GetNextBuildingToBuild(Planet planet, Researches researches, Buildings maxBuildings, Facilities maxFacilities, CharacterClass playerClass, Staff staff, ServerData serverData, AutoMinerSettings settings, float ratio = 1) {
			Buildables buildableToBuild = Buildables.Null;
			if (ShouldBuildTerraformer(planet, researches, maxFacilities.Terraformer))
				buildableToBuild = Buildables.Terraformer;
			// Storage overflow happening right now takes priority over a negative-energy fix: a stalled
			// energy source (eg. waiting on resources, or capped by MaxSolarPlant/MaxFusionReactor)
			// would otherwise starve the deposit indefinitely below while resources keep being wasted
			// past the cap every cycle. See project memory 2026-08-08.
			if (buildableToBuild == Buildables.Null && IsStorageOverflowing(planet))
				buildableToBuild = GetNextDepositToBuild(planet, researches, maxBuildings, playerClass, staff, serverData, settings, ratio);
			if (buildableToBuild == Buildables.Null && ShouldBuildEnergySource(planet))
				buildableToBuild = GetNextEnergySourceToBuild(planet, maxBuildings.SolarPlant, maxBuildings.FusionReactor, settings.BuildSolarSatellites);
			if (buildableToBuild == Buildables.Null)
				buildableToBuild = GetNextDepositToBuild(planet, researches, maxBuildings, playerClass, staff, serverData, settings, ratio);
			if (buildableToBuild == Buildables.Null)
				buildableToBuild = GetNextFacilityToBuild(planet, researches, maxBuildings, maxFacilities, playerClass, staff, serverData, settings, ratio);
			if (buildableToBuild == Buildables.Null)
				buildableToBuild = GetNextMineToBuild(planet, researches, maxBuildings, maxFacilities, playerClass, staff, serverData, settings, ratio);
			if (buildableToBuild == Buildables.Null)
				buildableToBuild = GetNextFacilityToBuild(planet, researches, maxBuildings, maxFacilities, playerClass, staff, serverData, settings, ratio, true);

			return buildableToBuild;
		}

		public Buildables GetNextDepositToBuild(Planet planet, Researches researches, Buildings maxBuildings, CharacterClass playerClass, Staff staff, ServerData serverData, AutoMinerSettings settings, float ratio = 1) {
			Buildables depositToBuild = Buildables.Null;
			if (
				settings.OptimizeForStart &&
				planet.Buildings.MetalMine < 13 &&
				planet.Buildings.CrystalMine < 12 &&
				planet.Buildings.DeuteriumSynthesizer < 10 &&
				planet.Buildings.SolarPlant < 13 &&
				planet.Buildings.FusionReactor < 5 &&
				planet.Facilities.RoboticsFactory < 5 &&
				planet.Facilities.Shipyard < 5 &&
				planet.Facilities.ResearchLab < 5
			)
				return depositToBuild;
			// Pick whichever eligible deposit is relatively furthest behind its own DepositHours target
			// (needed/capacity ratio), not a fixed Deuterium > Crystal > Metal order - a fixed order lets
			// whichever resource is checked first (Deuterium, then Crystal) keep re-triggering forever
			// and starve the ones checked later (confirmed: Crystal kept winning, Metal never got picked
			// despite being the highest producer - see project memory 2026-08-08).
			float bestRatio = 0;
			if (ShouldBuildDeuteriumTank(planet, maxBuildings.DeuteriumTank, serverData.Speed, settings.DepositHours, ratio, researches, playerClass, staff.Geologist, staff.IsFull, settings.BuildDepositIfFull)) {
				float r = (float) (settings.DepositHours * CalcDeuteriumProduction(planet, serverData.Speed, ratio, researches, playerClass, staff.Geologist, staff.IsFull)) / Math.Max(1, CalcDepositCapacity(planet.Buildings.DeuteriumTank));
				if (r > bestRatio) {
					bestRatio = r;
					depositToBuild = Buildables.DeuteriumTank;
				}
			}
			if (ShouldBuildCrystalStorage(planet, maxBuildings.CrystalStorage, serverData.Speed, settings.DepositHours, ratio, researches, playerClass, staff.Geologist, staff.IsFull, settings.BuildDepositIfFull)) {
				float r = (float) (settings.DepositHours * CalcCrystalProduction(planet, serverData.Speed, ratio, researches, playerClass, staff.Geologist, staff.IsFull)) / Math.Max(1, CalcDepositCapacity(planet.Buildings.CrystalStorage));
				if (r > bestRatio) {
					bestRatio = r;
					depositToBuild = Buildables.CrystalStorage;
				}
			}
			if (ShouldBuildMetalStorage(planet, maxBuildings.MetalStorage, serverData.Speed, settings.DepositHours, ratio, researches, playerClass, staff.Geologist, staff.IsFull, settings.BuildDepositIfFull)) {
				float r = (float) (settings.DepositHours * CalcMetalProduction(planet, serverData.Speed, ratio, researches, playerClass, staff.Geologist, staff.IsFull)) / Math.Max(1, CalcDepositCapacity(planet.Buildings.MetalStorage));
				if (r > bestRatio) {
					bestRatio = r;
					depositToBuild = Buildables.MetalStorage;
				}
			}

			return depositToBuild;
		}
		public Buildables GetNextFacilityToBuild(Planet planet, Researches researches, Buildings maxBuildings, Facilities maxFacilities, CharacterClass playerClass, Staff staff, ServerData serverData, AutoMinerSettings settings, float ratio = 1, bool force = false) {
			Buildables facilityToBuild = Buildables.Null;
			if (settings.PrioritizeRobotsAndNanites)
				if (planet.Facilities.RoboticsFactory < 10 && planet.Facilities.RoboticsFactory < maxFacilities.RoboticsFactory && planet.Constructions.LFBuildingID == (int) LFBuildables.None)
					facilityToBuild = Buildables.RoboticsFactory;
				else if (planet.Facilities.RoboticsFactory >= 10 && researches.ComputerTechnology >= 10 && planet.Facilities.NaniteFactory < maxFacilities.NaniteFactory && !planet.HasProduction() && planet.Constructions.LFBuildingID == (int) LFBuildables.None)
					facilityToBuild = Buildables.NaniteFactory;
			if (facilityToBuild == Buildables.Null && ShouldBuildSpaceDock(planet, maxFacilities.SpaceDock, researches, serverData.Speed, maxBuildings.MetalMine, maxBuildings.CrystalMine, maxBuildings.DeuteriumSynthesizer, 1, playerClass, staff.Geologist, staff.IsFull, settings.OptimizeForStart, settings.MaxDaysOfInvestmentReturn, force))
				facilityToBuild = Buildables.SpaceDock;
			if (facilityToBuild == Buildables.Null && planet.Productions.Count == 0 && ShouldBuildNanites(planet, maxFacilities.NaniteFactory, researches, serverData.Speed, maxBuildings.MetalMine, maxBuildings.CrystalMine, maxBuildings.DeuteriumSynthesizer, 1, playerClass, staff.Geologist, staff.IsFull, settings.OptimizeForStart, settings.MaxDaysOfInvestmentReturn, force) && !planet.HasProduction())
				facilityToBuild = Buildables.NaniteFactory;
			if (facilityToBuild == Buildables.Null && planet.Productions.Count == 0 && ShouldBuildRoboticFactory(planet, maxFacilities.RoboticsFactory, researches, serverData.Speed, maxBuildings.MetalMine, maxBuildings.CrystalMine, maxBuildings.DeuteriumSynthesizer, 1, playerClass, staff.Geologist, staff.IsFull, settings.OptimizeForStart, settings.MaxDaysOfInvestmentReturn, force))
				facilityToBuild = Buildables.RoboticsFactory;
			if (facilityToBuild == Buildables.Null && planet.Productions.Count == 0 && ShouldBuildShipyard(planet, maxFacilities.Shipyard, researches, serverData.Speed, maxBuildings.MetalMine, maxBuildings.CrystalMine, maxBuildings.DeuteriumSynthesizer, 1, playerClass, staff.Geologist, staff.IsFull, settings.OptimizeForStart, settings.MaxDaysOfInvestmentReturn, force) && !planet.HasProduction())
				facilityToBuild = Buildables.Shipyard;
			if (facilityToBuild == Buildables.Null && planet.Constructions.ResearchID == 0 && ShouldBuildResearchLab(planet, maxFacilities.ResearchLab, researches, serverData.Speed, serverData.ResearchDurationDivisor, maxBuildings.MetalMine, maxBuildings.CrystalMine, maxBuildings.DeuteriumSynthesizer, 1, playerClass, staff.Geologist, staff.IsFull, settings.OptimizeForStart, settings.MaxDaysOfInvestmentReturn, force) && planet.Constructions.ResearchID == 0)
				facilityToBuild = Buildables.ResearchLab;
			if (facilityToBuild == Buildables.Null && ShouldBuildMissileSilo(planet, maxFacilities.MissileSilo, researches, serverData.Speed, maxBuildings.MetalMine, maxBuildings.CrystalMine, maxBuildings.DeuteriumSynthesizer, 1, playerClass, staff.Geologist, staff.IsFull, settings.OptimizeForStart, settings.MaxDaysOfInvestmentReturn, force))
				facilityToBuild = Buildables.MissileSilo;
			// last: only once every other planet facility hit its max (Terraformer/Alliance Depot don't count)
			if (facilityToBuild == Buildables.Null && planet.Productions.Count == 0 &&
				planet.Facilities.InterstellarAnomalyScanner < maxFacilities.InterstellarAnomalyScanner &&
				planet.Facilities.RoboticsFactory >= maxFacilities.RoboticsFactory &&
				planet.Facilities.Shipyard >= maxFacilities.Shipyard &&
				planet.Facilities.ResearchLab >= maxFacilities.ResearchLab &&
				planet.Facilities.NaniteFactory >= maxFacilities.NaniteFactory &&
				planet.Facilities.SpaceDock >= maxFacilities.SpaceDock &&
				planet.Facilities.MissileSilo >= maxFacilities.MissileSilo &&
				researches.Astrophysics >= 5 && researches.CombustionDrive >= 1 && planet.Facilities.Shipyard >= 5)
				facilityToBuild = Buildables.InterstellarAnomalyScanner;

			return facilityToBuild;
		}

		public Buildables GetNextMineToBuild(Planet planet, Researches researches, Buildings maxBuildings, Facilities maxFacilities, CharacterClass playerClass, Staff staff, ServerData serverData, AutoMinerSettings settings, float ratio = 1) {
			return GetNextMineToBuild(planet, researches, serverData.Speed, maxBuildings.MetalMine, maxBuildings.CrystalMine, maxBuildings.DeuteriumSynthesizer, ratio, playerClass, staff.Geologist, staff.IsFull, settings.OptimizeForStart, settings.MaxDaysOfInvestmentReturn);
		}

		public Buildables GetNextLunarFacilityToBuild(Moon moon, Researches researches, Facilities maxLunarFacilities) {
			return GetNextLunarFacilityToBuild(moon, researches, maxLunarFacilities.LunarBase, maxLunarFacilities.RoboticsFactory, maxLunarFacilities.SensorPhalanx, maxLunarFacilities.JumpGate, maxLunarFacilities.Shipyard);
		}

		public Buildables GetNextLunarFacilityToBuild(Moon moon, Researches researches, int maxLunarBase = 8, int maxRoboticsFactory = 8, int maxSensorPhalanx = 6, int maxJumpGate = 1, int maxShipyard = 0) {
			Buildables lunarFacilityToBuild = Buildables.Null;
			if (ShouldBuildLunarBase(moon, maxLunarBase))
				lunarFacilityToBuild = Buildables.LunarBase;
			if (lunarFacilityToBuild == Buildables.Null && ShouldBuildRoboticFactory(moon, maxRoboticsFactory))
				lunarFacilityToBuild = Buildables.RoboticsFactory;
			if (lunarFacilityToBuild == Buildables.Null && ShouldBuildJumpGate(moon, maxJumpGate, researches))
				lunarFacilityToBuild = Buildables.JumpGate;
			if (lunarFacilityToBuild == Buildables.Null && ShouldBuildSensorPhalanx(moon, maxSensorPhalanx))
				lunarFacilityToBuild = Buildables.SensorPhalanx;
			if (lunarFacilityToBuild == Buildables.Null && ShouldBuildShipyard(moon, maxShipyard))
				lunarFacilityToBuild = Buildables.Shipyard;

			return lunarFacilityToBuild;
		}

		public bool ShouldBuildRoboticFactory(Celestial celestial, int maxLevel = 10, Researches researches = null, int speedFactor = 1, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool optimizeForStart = true, float maxDaysOfInvestmentReturn = 36500, bool force = false) {
			if (celestial is Planet) {
				if (celestial.Constructions.LFBuildingID != (int) LFBuildables.None)
					return false;

				var nextMine = GetNextMineToBuild(celestial as Planet, researches, speedFactor, maxMetalMine, maxCrystalMine, maxDeuteriumSynthetizer, ratio, playerClass, hasGeologist, hasStaff, optimizeForStart, maxDaysOfInvestmentReturn);
				var nextMineLevel = GetNextLevel(celestial, nextMine);
				var nextMinePrice = CalcPrice(nextMine, nextMineLevel);
				var nextMineTime = CalcProductionTime(nextMine, nextMineLevel, speedFactor, celestial.Facilities);

				var nextRobotsLevel = GetNextLevel(celestial, Buildables.RoboticsFactory);
				var nextRobotsPrice = CalcPrice(Buildables.RoboticsFactory, nextRobotsLevel);
				var nextRobotsTime = CalcProductionTime(Buildables.RoboticsFactory, nextRobotsLevel, speedFactor, celestial.Facilities);

				if (
					nextRobotsLevel <= maxLevel &&
					(nextMinePrice.ConvertedDeuterium > nextRobotsPrice.ConvertedDeuterium || force)
				)
					return true;
				else
					return false;
			} else {
				var nextRobotsLevel = GetNextLevel(celestial, Buildables.RoboticsFactory);

				if (
					nextRobotsLevel <= maxLevel &&
					celestial.Fields.Free > 1
				)
					return true;
				else
					return false;
			}
		}

		public bool ShouldBuildShipyard(Celestial celestial, int maxLevel = 12, Researches researches = null, int speedFactor = 1, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool optimizeForStart = true, float maxDaysOfInvestmentReturn = 36500, bool force = false) {
			if (celestial is Planet) {
				var nextMine = GetNextMineToBuild(celestial as Planet, researches, speedFactor, maxMetalMine, maxCrystalMine, maxDeuteriumSynthetizer, ratio, playerClass, hasGeologist, hasStaff, optimizeForStart, maxDaysOfInvestmentReturn);
				var nextMineLevel = GetNextLevel(celestial, nextMine);
				var nextMinePrice = CalcPrice(nextMine, nextMineLevel);

				var nextShipyardLevel = GetNextLevel(celestial as Planet, Buildables.Shipyard);
				var nextShipyardPrice = CalcPrice(Buildables.Shipyard, nextShipyardLevel);

				if (
					nextShipyardLevel <= maxLevel &&
					(nextMinePrice.ConvertedDeuterium > nextShipyardPrice.ConvertedDeuterium || force) &&
					celestial.Facilities.RoboticsFactory >= 2
				)
					return true;
				else
					return false;
			} else {
				var nextShipyardLevel = GetNextLevel(celestial, Buildables.Shipyard);

				if (
					nextShipyardLevel <= maxLevel &&
					celestial.Fields.Free > 1
				)
					return true;
				else
					return false;
			}
		}

		public bool ShouldBuildResearchLab(Planet celestial, int maxLevel = 12, Researches researches = null, int speedFactor = 1, float researchDurationDivisor = 2, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool optimizeForStart = true, float maxDaysOfInvestmentReturn = 36500, bool force = false) {
			var nextMine = GetNextMineToBuild(celestial, researches, speedFactor, maxMetalMine, maxCrystalMine, maxDeuteriumSynthetizer, ratio, playerClass, hasGeologist, hasStaff, optimizeForStart, maxDaysOfInvestmentReturn);
			var nextMineLevel = GetNextLevel(celestial, nextMine);
			var nextMinePrice = CalcPrice(nextMine, nextMineLevel);

			var nextLabLevel = GetNextLevel(celestial, Buildables.ResearchLab);
			var nextLabPrice = CalcPrice(Buildables.ResearchLab, nextLabLevel);

			/*
			var nextResearch = GetNextResearchToBuild(celestial, researches);
			var nextResearchLevel = GetNextLevel(researches, nextResearch);
			var nextResearchTime = CalcProductionTime(nextResearch, nextResearchLevel, (int) Math.Round(speedFactor * researchDurationDivisor), celestial.Facilities);
			var nextLabTime = CalcProductionTime(Buildables.ResearchLab, nextLabLevel, speedFactor, celestial.Facilities);
			*/

			if (
				nextLabLevel <= maxLevel &&
				(nextMinePrice.ConvertedDeuterium > nextLabPrice.ConvertedDeuterium || force)
			)
				return true;
			else
				return false;
		}

		public bool ShouldBuildMissileSilo(Planet celestial, int maxLevel = 6, Researches researches = null, int speedFactor = 1, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool optimizeForStart = true, float maxDaysOfInvestmentReturn = 36500, bool force = false) {
			var nextMine = GetNextMineToBuild(celestial, researches, speedFactor, maxMetalMine, maxCrystalMine, maxDeuteriumSynthetizer, ratio, playerClass, hasGeologist, hasStaff, optimizeForStart, maxDaysOfInvestmentReturn);
			var nextMineLevel = GetNextLevel(celestial, nextMine);
			var nextMinePrice = CalcPrice(nextMine, nextMineLevel);

			var nextSiloLevel = GetNextLevel(celestial, Buildables.MissileSilo);
			var nextSiloPrice = CalcPrice(Buildables.MissileSilo, nextSiloLevel);

			if (
				nextSiloLevel <= maxLevel &&
				(nextMinePrice.ConvertedDeuterium > nextSiloPrice.ConvertedDeuterium || force) &&
				celestial.Facilities.Shipyard >= 1
			)
				return true;
			else
				return false;
		}

		public bool ShouldBuildNanites(Planet celestial, int maxLevel = 10, Researches researches = null, int speedFactor = 1, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool optimizeForStart = true, float maxDaysOfInvestmentReturn = 36500, bool force = false) {
			if (celestial.Constructions.LFBuildingID != (int) LFBuildables.None)
				return false;

			var nextMine = GetNextMineToBuild(celestial, researches, speedFactor, maxMetalMine, maxCrystalMine, maxDeuteriumSynthetizer, ratio, playerClass, hasGeologist, hasStaff, optimizeForStart, maxDaysOfInvestmentReturn);
			var nextMineLevel = GetNextLevel(celestial, nextMine);
			var nextMinePrice = CalcPrice(nextMine, nextMineLevel);
			var nextMineTime = CalcProductionTime(nextMine, nextMineLevel, speedFactor, celestial.Facilities);

			var nextNanitesLevel = GetNextLevel(celestial, Buildables.NaniteFactory);
			var nextNanitesPrice = CalcPrice(Buildables.NaniteFactory, nextNanitesLevel);
			var nextNanitesTime = CalcProductionTime(Buildables.NaniteFactory, nextNanitesLevel, speedFactor, celestial.Facilities);

			if (
				nextNanitesLevel <= maxLevel &&
				(nextMinePrice.ConvertedDeuterium > nextNanitesPrice.ConvertedDeuterium || nextNanitesTime < nextMineTime || force) &&
				celestial.Facilities.RoboticsFactory >= 10 &&
				researches.ComputerTechnology >= 10
			)
				return true;
			else
				return false;
		}

		public bool ShouldBuildTerraformer(Planet celestial, Researches researches, int maxLevel = 10) {
			if (researches.EnergyTechnology < 12)
				return false;
			var nextLevel = GetNextLevel(celestial, Buildables.Terraformer);
			if (
				celestial.Fields.Free == 1 &&
				nextLevel <= maxLevel
			)
				return true;
			else
				return false;
		}

		private bool ShouldBuildLFBasics(Celestial celestial, int maxPopuFactory = 100, int maxFoodFactory = 100) {
			if (celestial.LFtype == LFTypes.Humans) {
				if ((int) celestial.LFBuildings.ResidentialSector >= maxPopuFactory && (int) celestial.LFBuildings.BiosphereFarm >= maxFoodFactory) {
					return false;
				}
			} else if (celestial.LFtype == LFTypes.Rocktal) {
				if ((int) celestial.LFBuildings.MeditationEnclave >= maxPopuFactory && (int) celestial.LFBuildings.CrystalFarm >= (int) maxFoodFactory) {
					return false;
				}
			} else if (celestial.LFtype == LFTypes.Mechas) {
				if ((int) celestial.LFBuildings.AssemblyLine >= maxPopuFactory && (int) celestial.LFBuildings.FusionCellFactory >= (int) maxFoodFactory) {
					return false;
				}
			} else if (celestial.LFtype == LFTypes.Kaelesh) {
				if ((int) celestial.LFBuildings.Sanctuary >= maxPopuFactory && (int) celestial.LFBuildings.AntimatterCondenser >= (int) maxFoodFactory) {
					return false;
				}
			}
			return true;
		}

		public bool ShouldBuildSpaceDock(Planet celestial, int maxLevel = 10, Researches researches = null, int speedFactor = 1, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool optimizeForStart = true, float maxDaysOfInvestmentReturn = 36500, bool force = false) {
			var nextMine = GetNextMineToBuild(celestial, researches, speedFactor, maxMetalMine, maxCrystalMine, maxDeuteriumSynthetizer, ratio, playerClass, hasGeologist, hasStaff, optimizeForStart, maxDaysOfInvestmentReturn);
			var nextMineLevel = GetNextLevel(celestial, nextMine);
			var nextMinePrice = CalcPrice(nextMine, nextMineLevel);

			var nextSpaceDockLevel = GetNextLevel(celestial, Buildables.SpaceDock);
			var nextSpaceDockPrice = CalcPrice(Buildables.SpaceDock, nextSpaceDockLevel);
			if (
				nextSpaceDockLevel <= maxLevel &&
				(nextMinePrice.ConvertedDeuterium > nextSpaceDockPrice.ConvertedDeuterium || force) &&
				celestial.ResourcesProduction.Energy.CurrentProduction >= nextSpaceDockPrice.Energy &&
				celestial.Facilities.Shipyard >= 2
			)
				return true;
			else
				return false;
		}

		public bool ShouldBuildLunarBase(Moon moon, int maxLevel = 8) {
			var nextLunarBaseLevel = GetNextLevel(moon, Buildables.LunarBase);

			if (
				nextLunarBaseLevel <= maxLevel &&
				moon.Fields.Free == 1
			)
				return true;
			else
				return false;
		}

		public bool ShouldBuildSensorPhalanx(Moon moon, int maxLevel = 7) {
			var nextSensorPhalanxLevel = GetNextLevel(moon, Buildables.SensorPhalanx);

			if (
				nextSensorPhalanxLevel <= maxLevel &&
				moon.Facilities.LunarBase >= 1 &&
				moon.Fields.Free > 1
			)
				return true;
			else
				return false;
		}

		public bool ShouldBuildJumpGate(Moon moon, int maxLevel = 1, Researches researches = null) {
			var nextJumpGateLevel = GetNextLevel(moon, Buildables.JumpGate);

			if (
				nextJumpGateLevel <= maxLevel &&
				moon.Facilities.LunarBase >= 1 &&
				researches.HyperspaceTechnology >= 7 &&
				moon.Fields.Free > 1
			)
				return true;
			else
				return false;
		}

		public bool ShouldResearchEnergyTech(List<Planet> planets, int energyTech, int maxEnergyTech = 25, CharacterClass playerClass = CharacterClass.NoClass, bool hasEngineer = false, bool hasStaff = false) {
			if (energyTech >= maxEnergyTech)
				return false;
			if (!planets.Any(p => p.Buildings.FusionReactor > 0))
				return false;

			var avgFusion = (int) Math.Round(planets.Where(p => p.Buildings.FusionReactor > 0).Average(p => p.Buildings.FusionReactor));
			var energyProd = (long) Math.Round(planets.Where(p => p.Buildings.FusionReactor > 0).Average(p => CalcEnergyProduction(Buildables.FusionReactor, p.Buildings.FusionReactor, energyTech, 1, playerClass, hasEngineer, hasStaff)));
			var avgEnergyProd = CalcEnergyProduction(Buildables.FusionReactor, avgFusion, energyTech, 1, playerClass, hasEngineer, hasStaff);

			var fusionCost = (long) CalcPrice(Buildables.FusionReactor, avgFusion + 1).ConvertedDeuterium * planets.Where(p => p.Buildings.FusionReactor > 0).Count();
			var fusionEnergy = CalcEnergyProduction(Buildables.FusionReactor, avgFusion + 1, energyTech, 1, playerClass, hasEngineer, hasStaff);
			float fusionRatio = (float) fusionEnergy / (float) fusionCost;
			var energyTechCost = (long) CalcPrice(Buildables.EnergyTechnology, energyTech + 1).ConvertedDeuterium;
			var energyTechEnergy = CalcEnergyProduction(Buildables.FusionReactor, avgFusion, energyTech + 1, 1, playerClass, hasEngineer, hasStaff);
			float energyTechRatio = (float) energyTechEnergy / (float) energyTechCost;

			return energyTechRatio >= fusionRatio;
		}

		public bool ShouldResearchEnergyTech(List<Planet> planets, Researches researches, int maxEnergyTech = 25, CharacterClass playerClass = CharacterClass.NoClass, bool hasEngineer = false, bool hasStaff = false) {
			return ShouldResearchEnergyTech(planets, researches.EnergyTechnology, maxEnergyTech, playerClass, hasEngineer, hasStaff);
		}

		public Buildables GetNextResearchToBuild(Planet celestial, Researches researches, bool prioritizeRobotsAndNanitesOnNewPlanets = false, Slots slots = null, int maxEnergyTechnology = 20, int maxLaserTechnology = 12, int maxIonTechnology = 5, int maxHyperspaceTechnology = 20, int maxPlasmaTechnology = 20, int maxCombustionDrive = 19, int maxImpulseDrive = 17, int maxHyperspaceDrive = 15, int maxEspionageTechnology = 8, int maxComputerTechnology = 20, int maxAstrophysics = 23, int maxIntergalacticResearchNetwork = 12, int maxWeaponsTechnology = 25, int maxShieldingTechnology = 25, int maxArmourTechnology = 25, bool optimizeForStart = true, bool ensureExpoSlots = true, bool ForceResearchWhateverTheLabLevel = false, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasAdmiral = false) {
			if (ShouldBuildResearchLab(celestial, 12, researches) && !ForceResearchWhateverTheLabLevel) {
				_logger.WriteLog(LogLevel.Information, LogSender.Tbot, $"Skipping AutoResearch: Can't build any research, Research Lab need to be upgraded first (actually cheaper than the next mine).");
				return Buildables.Null;
			}

			if (optimizeForStart) {
				if (researches.ComputerTechnology < 6 && celestial.Facilities.ResearchLab >= 1 && researches.Astrophysics > 1 && researches.ComputerTechnology < maxComputerTechnology)
					return Buildables.ComputerTechnology;
				if (researches.EnergyTechnology == 0 && celestial.Facilities.ResearchLab > 0 && researches.EnergyTechnology < maxEnergyTechnology)
					return Buildables.EnergyTechnology;
				if (researches.CombustionDrive < 2 && celestial.Facilities.ResearchLab > 0 && researches.EnergyTechnology >= 1 && researches.CombustionDrive < maxCombustionDrive)
					return Buildables.CombustionDrive;
				if (researches.EspionageTechnology < 4 && celestial.Facilities.ResearchLab >= 3 && researches.EspionageTechnology < maxEspionageTechnology)
					return Buildables.EspionageTechnology;
				if (researches.ImpulseDrive < 3 && celestial.Facilities.ResearchLab >= 2 && researches.EnergyTechnology >= 1 && researches.ImpulseDrive < maxImpulseDrive)
					return Buildables.ImpulseDrive;
				if (researches.ComputerTechnology < 1 && celestial.Facilities.ResearchLab >= 1 && researches.ComputerTechnology < maxComputerTechnology)
					return Buildables.ComputerTechnology;
				if (researches.Astrophysics == 0 && celestial.Facilities.ResearchLab >= 3 && researches.EspionageTechnology >= 4 && researches.ImpulseDrive >= 3 && researches.Astrophysics < maxAstrophysics)
					return Buildables.Astrophysics;
				if (researches.EnergyTechnology >= 1 && researches.EnergyTechnology < 3 && celestial.Facilities.ResearchLab > 0 && researches.EnergyTechnology < maxEnergyTechnology)
					return Buildables.EnergyTechnology;
				if (researches.ShieldingTechnology < 2 && celestial.Facilities.ResearchLab > 5 && researches.EnergyTechnology >= 3 && researches.ShieldingTechnology < maxShieldingTechnology)
					return Buildables.ShieldingTechnology;
				if (researches.CombustionDrive >= 2 && researches.CombustionDrive < 6 && celestial.Facilities.ResearchLab > 0 && researches.EnergyTechnology >= 1 && researches.CombustionDrive < maxComputerTechnology)
					return Buildables.CombustionDrive;
				if (prioritizeRobotsAndNanitesOnNewPlanets && researches.ComputerTechnology < 10 && celestial.Facilities.ResearchLab >= 1 && researches.ComputerTechnology < maxComputerTechnology)
					return Buildables.ComputerTechnology;
			}

			if (ensureExpoSlots && slots != null && CalcMaxExpeditions(researches.Astrophysics, playerClass == CharacterClass.Discoverer, hasAdmiral) + 1 > slots.Total && researches.ComputerTechnology < maxComputerTechnology)
				return Buildables.ComputerTechnology;

			List<Buildables> researchesList = new()
			{
				Buildables.EnergyTechnology,
				Buildables.LaserTechnology,
				Buildables.IonTechnology,
				Buildables.HyperspaceTechnology,
				Buildables.PlasmaTechnology,
				Buildables.CombustionDrive,
				Buildables.ImpulseDrive,
				Buildables.HyperspaceDrive,
				Buildables.EspionageTechnology,
				Buildables.ComputerTechnology,
				Buildables.Astrophysics,
				Buildables.IntergalacticResearchNetwork,
				Buildables.WeaponsTechnology,
				Buildables.ShieldingTechnology,
				Buildables.ArmourTechnology,
				Buildables.GravitonTechnology
			};

			Dictionary<Buildables, long> dic = new();
			foreach (Buildables research in researchesList) {
				switch (research) {
					case Buildables.EnergyTechnology:
						if (celestial.Facilities.ResearchLab < 1)
							continue;
						if (GetNextLevel(researches, research) > maxEnergyTechnology)
							continue;
						break;
					case Buildables.LaserTechnology:
						if (celestial.Facilities.ResearchLab < 1)
							continue;
						if (researches.EnergyTechnology < 2)
							continue;
						if (GetNextLevel(researches, research) > maxLaserTechnology)
							continue;
						break;
					case Buildables.IonTechnology:
						if (celestial.Facilities.ResearchLab < 4)
							continue;
						if (researches.EnergyTechnology < 4 || researches.LaserTechnology < 5)
							continue;
						if (GetNextLevel(researches, research) > maxIonTechnology)
							continue;
						break;
					case Buildables.HyperspaceTechnology:
						if (celestial.Facilities.ResearchLab < 7)
							continue;
						if (researches.EnergyTechnology < 5 || researches.ShieldingTechnology < 5)
							continue;
						if (GetNextLevel(researches, research) > maxHyperspaceTechnology)
							continue;
						break;
					case Buildables.PlasmaTechnology:
						if (celestial.Facilities.ResearchLab < 4)
							continue;
						if (researches.EnergyTechnology < 8 || researches.LaserTechnology < 10 || researches.IonTechnology < 5)
							continue;
						if (GetNextLevel(researches, research) > maxPlasmaTechnology)
							continue;
						break;
					case Buildables.CombustionDrive:
						if (celestial.Facilities.ResearchLab < 1)
							continue;
						if (researches.EnergyTechnology < 1)
							continue;
						if (GetNextLevel(researches, research) > maxCombustionDrive)
							continue;
						break;
					case Buildables.ImpulseDrive:
						if (celestial.Facilities.ResearchLab < 2)
							continue;
						if (researches.EnergyTechnology < 1)
							continue;
						if (GetNextLevel(researches, research) > maxImpulseDrive)
							continue;
						break;
					case Buildables.HyperspaceDrive:
						if (celestial.Facilities.ResearchLab < 7)
							continue;
						if (researches.HyperspaceTechnology < 3)
							continue;
						if (GetNextLevel(researches, research) > maxHyperspaceDrive)
							continue;
						break;
					case Buildables.EspionageTechnology:
						if (celestial.Facilities.ResearchLab < 3)
							continue;
						if (GetNextLevel(researches, research) > maxEspionageTechnology)
							continue;
						break;
					case Buildables.ComputerTechnology:
						if (celestial.Facilities.ResearchLab < 1)
							continue;
						if (GetNextLevel(researches, research) > maxComputerTechnology)
							continue;
						break;
					case Buildables.Astrophysics:
						if (celestial.Facilities.ResearchLab < 3)
							continue;
						if (researches.EspionageTechnology < 4 || researches.ImpulseDrive < 3)
							continue;
						if (GetNextLevel(researches, research) > maxAstrophysics)
							continue;
						break;
					case Buildables.IntergalacticResearchNetwork:
						if (celestial.Facilities.ResearchLab < 10)
							continue;
						if (researches.ComputerTechnology < 8 || researches.HyperspaceTechnology < 8)
							continue;
						if (GetNextLevel(researches, research) > maxIntergalacticResearchNetwork)
							continue;
						break;
					case Buildables.WeaponsTechnology:
						if (celestial.Facilities.ResearchLab < 4)
							continue;
						if (GetNextLevel(researches, research) > maxWeaponsTechnology)
							continue;
						break;
					case Buildables.ShieldingTechnology:
						if (celestial.Facilities.ResearchLab < 6)
							continue;
						if (researches.EnergyTechnology < 3)
							continue;
						if (GetNextLevel(researches, research) > maxShieldingTechnology)
							continue;
						break;
					case Buildables.ArmourTechnology:
						if (celestial.Facilities.ResearchLab < 2)
							continue;
						if (GetNextLevel(researches, research) > maxArmourTechnology)
							continue;
						break;
					case Buildables.GravitonTechnology:
						if (celestial.Facilities.ResearchLab < 12)
							continue;
						if (researches.GravitonTechnology >= 1)
							continue;
						if (celestial.ResourcesProduction.Energy.CurrentProduction < CalcPrice(Buildables.GravitonTechnology, GetNextLevel(researches, Buildables.GravitonTechnology)).Energy)
							continue;
						break;

				}

				dic.Add(research, CalcPrice(research, GetNextLevel(researches, research)).ConvertedDeuterium);
			}
			if (dic.Count == 0)
				return Buildables.Null;

			dic = dic.OrderBy(m => m.Value)
				.ToDictionary(m => m.Key, m => m.Value);
			return dic.FirstOrDefault().Key;
		}
	}
}
