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
	// Price and construction time calculations part of CalculationService; moved out without changing the logic.
	public partial class CalculationService {
		public Resources CalcPrice(Buildables buildable, int level, LFBonuses lfBonuses = null) {
			Resources output = new();

			switch (buildable) {
				case Buildables.MetalMine:
					output.Metal = (long) Math.Round(60 * Math.Pow(1.5, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					output.Crystal = (long) Math.Round(15 * Math.Pow(1.5, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					// MidpointRounding set to "ToNegativeInfinity" because in all cases that i try (metal 51 crystal 44) the result is always the lower integer
					// Formula: 10 * Mine Level * (1.1 ^ Mine Level)
					output.Energy = (long) Math.Round((10 * level * (Math.Pow(1.1, level))), 0, MidpointRounding.ToPositiveInfinity);
					break;
				case Buildables.CrystalMine:
					output.Metal = (long) Math.Round(48 * Math.Pow(1.6, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					output.Crystal = (long) Math.Round(24 * Math.Pow(1.6, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					// MidpointRounding set to "ToNegativeInfinity" because in all cases that i try (metal 51 crystal 44) the result is always the lower integer
					// Formula: 10 * Mine Level * (1.1 ^ Mine Level)
					output.Energy = (long) Math.Round((10 * level * (Math.Pow(1.1, level))), 0, MidpointRounding.ToPositiveInfinity);
					break;
				case Buildables.DeuteriumSynthesizer:
					output.Metal = (long) Math.Round(225 * Math.Pow(1.5, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					output.Crystal = (long) Math.Round(75 * Math.Pow(1.5, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					// MidpointRounding set to "ToNegativeInfinity" because in all cases that i try (metal 51 crystal 44) the result is always the lower integer
					// Formula: 20 * Mine Level * (1.1 ^ Mine Level)
					output.Energy = (long) Math.Round((20 * level * (Math.Pow(1.1, level))), 0, MidpointRounding.ToPositiveInfinity);
					break;
				case Buildables.SolarPlant:
					output.Metal = (long) Math.Round(75 * Math.Pow(1.5, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					output.Crystal = (long) Math.Round(30 * Math.Pow(1.5, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					break;
				case Buildables.FusionReactor:
					output.Metal = (long) Math.Round(900 * Math.Pow(1.8, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					output.Crystal = (long) Math.Round(360 * Math.Pow(1.8, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					output.Deuterium = (long) Math.Round(180 * Math.Pow(1.8, (level - 1)), 0, MidpointRounding.ToPositiveInfinity);
					break;
				case Buildables.MetalStorage:
					output.Metal = (long) (500 * Math.Pow(2, level));
					break;
				case Buildables.CrystalStorage:
					output.Metal = (long) (500 * Math.Pow(2, level));
					output.Crystal = (long) (250 * Math.Pow(2, level));
					break;
				case Buildables.DeuteriumTank:
					output.Metal = (long) (500 * Math.Pow(2, level));
					output.Crystal = (long) (500 * Math.Pow(2, level));
					break;
				case Buildables.ShieldedMetalDen:
					break;
				case Buildables.UndergroundCrystalDen:
					break;
				case Buildables.SeabedDeuteriumDen:
					break;
				case Buildables.AllianceDepot:
					output.Metal = (long) (20000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (40000 * Math.Pow(2, level - 1));
					break;
				case Buildables.RoboticsFactory:
					output.Metal = (long) (400 * Math.Pow(2, level - 1));
					output.Crystal = (long) (120 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (200 * Math.Pow(2, level - 1));
					break;
				case Buildables.Shipyard:
					output.Metal = (long) (400 * Math.Pow(2, level - 1));
					output.Crystal = (long) (200 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (100 * Math.Pow(2, level - 1));
					break;
				case Buildables.ResearchLab:
					output.Metal = (long) (200 * Math.Pow(2, level - 1));
					output.Crystal = (long) (400 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (200 * Math.Pow(2, level - 1));
					break;
				case Buildables.MissileSilo:
					output.Metal = (long) (20000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (20000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (1000 * Math.Pow(2, level - 1));
					break;
				case Buildables.NaniteFactory:
					output.Metal = (long) (1000000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (500000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (100000 * Math.Pow(2, level - 1));
					break;
				case Buildables.Terraformer:
					output.Crystal = (long) (50000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (100000 * Math.Pow(2, level - 1));
					output.Energy = (long) (1000 * Math.Pow(2, level - 1));
					break;
				case Buildables.SpaceDock:
					output.Metal = (long) (200 * Math.Pow(5, level - 1));
					output.Deuterium = (long) (50 * Math.Pow(5, level - 1));
					output.Energy = (long) Math.Round(50 * Math.Pow(2.5, level - 1), 0, MidpointRounding.ToPositiveInfinity);
					break;
				case Buildables.InterstellarAnomalyScanner:
					output.Metal = (long) (90 * Math.Pow(1.5, level - 1));
					output.Crystal = (long) (45 * Math.Pow(1.5, level - 1));
					output.Deuterium = (long) (15 * Math.Pow(1.5, level - 1));
					break;
				case Buildables.LunarBase:
					output.Metal = (long) (20000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (40000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (20000 * Math.Pow(2, level - 1));
					break;
				case Buildables.SensorPhalanx:
					output.Metal = (long) (20000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (40000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (20000 * Math.Pow(2, level - 1));
					break;
				case Buildables.JumpGate:
					output.Metal = (long) (2000000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (4000000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (2000000 * Math.Pow(2, level - 1));
					break;
				case Buildables.RocketLauncher:
					output.Metal = (long) (2000 * level);
					break;
				case Buildables.LightLaser:
					output.Metal = (long) (1500 * level);
					output.Crystal = (long) (500 * level);
					break;
				case Buildables.HeavyLaser:
					output.Metal = (long) (6000 * level);
					output.Crystal = (long) (2000 * level);
					break;
				case Buildables.GaussCannon:
					output.Metal = (long) (20000 * level);
					output.Crystal = (long) (15000 * level);
					output.Deuterium = (long) (2000 * level);
					break;
				case Buildables.IonCannon:
					output.Metal = (long) (5000 * level);
					output.Crystal = (long) (3000 * level);
					break;
				case Buildables.PlasmaTurret:
					output.Metal = (long) (50000 * level);
					output.Crystal = (long) (50000 * level);
					output.Deuterium = (long) (30000 * level);
					break;
				case Buildables.SmallShieldDome:
					output.Metal = (long) (10000 * level);
					output.Crystal = (long) (10000 * level);
					break;
				case Buildables.LargeShieldDome:
					output.Metal = (long) (50000 * level);
					output.Crystal = (long) (50000 * level);
					break;
				case Buildables.AntiBallisticMissiles:
					output.Metal = (long) (8000 * level);
					output.Deuterium = (long) (2000 * level);
					break;
				case Buildables.InterplanetaryMissiles:
					output.Metal = (long) (12500 * level);
					output.Crystal = (long) (2500 * level);
					output.Deuterium = (long) (10000 * level);
					break;
				case Buildables.SmallCargo:
					output.Metal = (long) (2000 * level);
					output.Crystal = (long) (2000 * level);
					break;
				case Buildables.LargeCargo:
					output.Metal = (long) (6000 * level);
					output.Crystal = (long) (6000 * level);
					break;
				case Buildables.LightFighter:
					output.Metal = (long) (3000 * level);
					output.Crystal = (long) (1000 * level);
					break;
				case Buildables.HeavyFighter:
					output.Metal = (long) (6000 * level);
					output.Crystal = (long) (4000 * level);
					break;
				case Buildables.Cruiser:
					output.Metal = (long) (20000 * level);
					output.Crystal = (long) (7000 * level);
					output.Deuterium = (long) (2000 * level);
					break;
				case Buildables.Battleship:
					output.Metal = (long) (35000 * level);
					output.Crystal = (long) (15000 * level);
					break;
				case Buildables.ColonyShip:
					output.Metal = (long) (10000 * level);
					output.Crystal = (long) (20000 * level);
					output.Deuterium = (long) (10000 * level);
					break;
				case Buildables.Recycler:
					output.Metal = (long) (10000 * level);
					output.Crystal = (long) (6000 * level);
					output.Deuterium = (long) (2000 * level);
					break;
				case Buildables.EspionageProbe:
					output.Crystal = (long) (1000 * level);
					break;
				case Buildables.Bomber:
					output.Metal = (long) (50000 * level);
					output.Crystal = (long) (25000 * level);
					output.Deuterium = (long) (15000 * level);
					break;
				case Buildables.SolarSatellite:
					output.Crystal = (long) (2000 * level);
					output.Deuterium = (long) (500 * level);
					break;
				case Buildables.Destroyer:
					output.Metal = (long) (60000 * level);
					output.Crystal = (long) (50000 * level);
					output.Deuterium = (long) (15000 * level);
					break;
				case Buildables.Deathstar:
					output.Metal = (long) (5000000 * level);
					output.Crystal = (long) (4000000 * level);
					output.Deuterium = (long) (1000000 * level);
					break;
				case Buildables.Battlecruiser:
					output.Metal = (long) (30000 * level);
					output.Crystal = (long) (40000 * level);
					output.Deuterium = (long) (15000 * level);
					break;
				case Buildables.Crawler:
					output.Metal = (long) (2000 * level);
					output.Crystal = (long) (2000 * level);
					output.Deuterium = (long) (1000 * level);
					break;
				case Buildables.Reaper:
					output.Metal = (long) (85000 * level);
					output.Crystal = (long) (55000 * level);
					output.Deuterium = (long) (20000 * level);
					break;
				case Buildables.Pathfinder:
					output.Metal = (long) (8000 * level);
					output.Crystal = (long) (15000 * level);
					output.Deuterium = (long) (8000 * level);
					break;
				case Buildables.EspionageTechnology:
					output.Metal = (long) (200 * Math.Pow(2, level - 1));
					output.Crystal = (long) (1000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (200 * Math.Pow(2, level - 1));
					break;
				case Buildables.ComputerTechnology:
					output.Crystal = (long) (400 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (600 * Math.Pow(2, level - 1));
					break;
				case Buildables.WeaponsTechnology:
					output.Metal = (long) (800 * Math.Pow(2, level - 1));
					output.Crystal = (long) (200 * Math.Pow(2, level - 1));
					break;
				case Buildables.ShieldingTechnology:
					output.Metal = (long) (200 * Math.Pow(2, level - 1));
					output.Crystal = (long) (600 * Math.Pow(2, level - 1));
					break;
				case Buildables.ArmourTechnology:
					output.Metal = (long) (1000 * Math.Pow(2, level - 1));
					break;
				case Buildables.EnergyTechnology:
					output.Crystal = (long) (800 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (400 * Math.Pow(2, level - 1));
					break;
				case Buildables.HyperspaceTechnology:
					output.Crystal = (long) (4000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (2000 * Math.Pow(2, level - 1));
					break;
				case Buildables.CombustionDrive:
					output.Metal = (long) (400 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (600 * Math.Pow(2, level - 1));
					break;
				case Buildables.ImpulseDrive:
					output.Metal = (long) (2000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (4000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (600 * Math.Pow(2, level - 1));
					break;
				case Buildables.HyperspaceDrive:
					output.Metal = (long) (10000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (20000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (6000 * Math.Pow(2, level - 1));
					break;
				case Buildables.LaserTechnology:
					output.Metal = (long) (200 * Math.Pow(2, level - 1));
					output.Crystal = (long) (100 * Math.Pow(2, level - 1));
					break;
				case Buildables.IonTechnology:
					output.Metal = (long) (1000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (300 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (100 * Math.Pow(2, level - 1));
					break;
				case Buildables.PlasmaTechnology:
					output.Metal = (long) (2000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (4000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (1000 * Math.Pow(2, level - 1));
					break;
				case Buildables.IntergalacticResearchNetwork:
					output.Metal = (long) (240000 * Math.Pow(2, level - 1));
					output.Crystal = (long) (400000 * Math.Pow(2, level - 1));
					output.Deuterium = (long) (160000 * Math.Pow(2, level - 1));
					break;
				case Buildables.Astrophysics:
					output.Metal = (long) (4000 * Math.Pow(1.75, level - 1));
					output.Crystal = (long) (8000 * Math.Pow(1.75, level - 1));
					output.Deuterium = (long) (4000 * Math.Pow(1.75, level - 1));
					break;
				case Buildables.GravitonTechnology:
					output.Energy = (long) (300000 * Math.Pow(2, level - 1));
					break;
				case Buildables.Null:
				default:
					break;
			}

			if (lfBonuses != null) {
				float reduction = 0;
				if (lfBonuses.CostTimeBonusesInt.Keys.Any(b => b == (int) buildable)) {
					reduction = lfBonuses.CostTimeBonusesInt[(int) buildable].Cost;
				}
				output.Metal = (long) (output.Metal - (output.Metal * reduction));
				output.Crystal = (long) (output.Crystal - (output.Crystal * reduction));
				output.Deuterium = (long) (output.Deuterium - (output.Deuterium * reduction));
			}

			return output;
		}

		public Resources CalcPrice(LFBuildables buildable, int level, double costReduction = 0, double energyCostReduction = 0, double populationCostReduction = 0) {
			long metalBaseCost = 0;
			long crystalbaseCost = 0;
			long deutBaseCost = 0;
			long energyBaseCost = 0;
			long populationBaseCost = 0;
			double metalFactor = 0;
			double crystalFactor = 0;
			double deutFactor = 0;
			double energyFactor = 0;
			double populationFactor = 0;

			switch (buildable) {
				case LFBuildables.ResidentialSector:
					metalBaseCost = 7;
					crystalbaseCost = 2;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					break;
				case LFBuildables.BiosphereFarm:
					metalBaseCost = 5;
					crystalbaseCost = 2;
					energyBaseCost = 8;
					metalFactor = 1.23;
					crystalFactor = 1.23;
					energyFactor = 1.02;
					break;
				case LFBuildables.ResearchCentre:
					metalBaseCost = 20000;
					crystalbaseCost = 25000;
					deutBaseCost = 10000;
					energyBaseCost = 10;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					energyFactor = 1.08;
					break;
				case LFBuildables.AcademyOfSciences:
					metalBaseCost = 5000;
					crystalbaseCost = 3200;
					deutBaseCost = 1500;
					energyBaseCost = 15;
					populationBaseCost = 20000000;
					metalFactor = 1.7;
					crystalFactor = 1.7;
					deutFactor = 1.7;
					energyFactor = 1.25;
					populationFactor = 1.1;
					break;
				case LFBuildables.NeuroCalibrationCentre:
					metalBaseCost = 50000;
					crystalbaseCost = 40000;
					deutBaseCost = 50000;
					energyBaseCost = 30;
					populationBaseCost = 100000000;
					metalFactor = 1.7;
					crystalFactor = 1.7;
					deutFactor = 1.7;
					energyFactor = 1.25;
					populationFactor = 1.1;
					break;
				case LFBuildables.HighEnergySmelting:
					metalBaseCost = 9000;
					crystalbaseCost = 6000;
					deutBaseCost = 3000;
					energyBaseCost = 40;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.1;
					break;
				case LFBuildables.FoodSilo:
					metalBaseCost = 25000;
					crystalbaseCost = 13000;
					deutBaseCost = 7000;
					metalFactor = 1.09;
					crystalFactor = 1.09;
					deutFactor = 1.09;
					break;
				case LFBuildables.FusionPoweredProduction:
					metalBaseCost = 50000;
					crystalbaseCost = 25000;
					deutBaseCost = 15000;
					energyBaseCost = 80;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.1;
					break;
				case LFBuildables.Skyscraper:
					metalBaseCost = 75000;
					crystalbaseCost = 20000;
					deutBaseCost = 25000;
					energyBaseCost = 50;
					metalFactor = 1.09;
					crystalFactor = 1.09;
					deutFactor = 1.09;
					energyFactor = 1.02;
					break;
				case LFBuildables.BiotechLab:
					metalBaseCost = 150000;
					crystalbaseCost = 30000;
					deutBaseCost = 15000;
					energyBaseCost = 60;
					metalFactor = 1.12;
					crystalFactor = 1.12;
					deutFactor = 1.12;
					energyFactor = 1.03;
					break;
				case LFBuildables.Metropolis:
					metalBaseCost = 80000;
					crystalbaseCost = 35000;
					deutBaseCost = 60000;
					energyBaseCost = 90;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.05;
					break;
				case LFBuildables.PlanetaryShield:
					metalBaseCost = 250000;
					crystalbaseCost = 125000;
					deutBaseCost = 125000;
					energyBaseCost = 100;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					energyFactor = 1.02;
					break;
				case LFBuildables.MeditationEnclave:
					metalBaseCost = 9;
					crystalbaseCost = 3;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					break;
				case LFBuildables.CrystalFarm:
					metalBaseCost = 7;
					crystalbaseCost = 2;
					energyBaseCost = 10;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					energyFactor = 1.03;
					break;
				case LFBuildables.RuneTechnologium:
					metalBaseCost = 40000;
					crystalbaseCost = 10000;
					deutBaseCost = 15000;
					energyBaseCost = 15;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					energyFactor = 1.1;
					break;
				case LFBuildables.RuneForge:
					metalBaseCost = 5000;
					crystalbaseCost = 3800;
					deutBaseCost = 1000;
					energyBaseCost = 20;
					populationBaseCost = 16000000;
					metalFactor = 1.7;
					crystalFactor = 1.7;
					deutFactor = 1.7;
					energyFactor = 1.35;
					populationFactor = 1.14;
					break;
				case LFBuildables.Oriktorium:
					metalBaseCost = 50000;
					crystalbaseCost = 40000;
					deutBaseCost = 50000;
					energyBaseCost = 60;
					populationBaseCost = 90000000;
					metalFactor = 1.65;
					crystalFactor = 1.65;
					deutFactor = 1.65;
					energyFactor = 1.3;
					populationFactor = 1.1;
					break;
				case LFBuildables.MagmaForge:
					metalBaseCost = 10000;
					crystalbaseCost = 8000;
					deutBaseCost = 1000;
					energyBaseCost = 40;
					metalFactor = 1.4;
					crystalFactor = 1.4;
					deutFactor = 1.4;
					energyFactor = 1.1;
					break;
				case LFBuildables.DisruptionChamber:
					metalBaseCost = 20000;
					crystalbaseCost = 15000;
					deutBaseCost = 10000;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					break;
				case LFBuildables.Megalith:
					metalBaseCost = 50000;
					crystalbaseCost = 35000;
					deutBaseCost = 15000;
					energyBaseCost = 80;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.3;
					break;
				case LFBuildables.CrystalRefinery:
					metalBaseCost = 85000;
					crystalbaseCost = 44000;
					deutBaseCost = 25000;
					energyBaseCost = 90;
					metalFactor = 1.4;
					crystalFactor = 1.4;
					deutFactor = 1.4;
					energyFactor = 1.1;
					break;
				case LFBuildables.DeuteriumSynthesiser:
					metalBaseCost = 120000;
					crystalbaseCost = 50000;
					deutBaseCost = 20000;
					energyBaseCost = 90;
					metalFactor = 1.4;
					crystalFactor = 1.4;
					deutFactor = 1.4;
					energyFactor = 1.1;
					break;
				case LFBuildables.MineralResearchCentre:
					metalBaseCost = 250000;
					crystalbaseCost = 150000;
					deutBaseCost = 100000;
					energyBaseCost = 120;
					metalFactor = 1.8;
					crystalFactor = 1.8;
					deutFactor = 1.8;
					energyFactor = 1.3;
					break;
				case LFBuildables.AdvancedRecyclingPlant:
					metalBaseCost = 250000;
					crystalbaseCost = 125000;
					deutBaseCost = 125000;
					energyBaseCost = 100;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.1;
					break;
				case LFBuildables.AssemblyLine:
					metalBaseCost = 6;
					crystalbaseCost = 2;
					metalFactor = 1.21;
					crystalFactor = 1.21;
					break;
				case LFBuildables.FusionCellFactory:
					metalBaseCost = 5;
					crystalbaseCost = 2;
					energyBaseCost = 8;
					metalFactor = 1.18;
					crystalFactor = 1.18;
					energyFactor = 1.02;
					break;
				case LFBuildables.RoboticsResearchCentre:
					metalBaseCost = 30000;
					crystalbaseCost = 20000;
					deutBaseCost = 10000;
					energyBaseCost = 13;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					energyFactor = 1.08;
					break;
				case LFBuildables.UpdateNetwork:
					metalBaseCost = 5000;
					crystalbaseCost = 3800;
					deutBaseCost = 1000;
					energyBaseCost = 10;
					populationBaseCost = 40000000;
					metalFactor = 1.8;
					crystalFactor = 1.8;
					deutFactor = 1.8;
					energyFactor = 1.2;
					populationFactor = 1.1;
					break;
				case LFBuildables.QuantumComputerCentre:
					metalBaseCost = 50000;
					crystalbaseCost = 40000;
					deutBaseCost = 50000;
					energyBaseCost = 40;
					populationBaseCost = 130000000;
					metalFactor = 1.8;
					crystalFactor = 1.8;
					deutFactor = 1.8;
					energyFactor = 1.2;
					populationFactor = 1.1;
					break;
				case LFBuildables.AutomatisedAssemblyCentre:
					metalBaseCost = 7500;
					crystalbaseCost = 7000;
					deutBaseCost = 1000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFBuildables.HighPerformanceTransformer:
					metalBaseCost = 35000;
					crystalbaseCost = 15000;
					deutBaseCost = 10000;
					energyBaseCost = 40;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.05;
					break;
				case LFBuildables.MicrochipAssemblyLine:
					metalBaseCost = 50000;
					crystalbaseCost = 20000;
					deutBaseCost = 30000;
					energyBaseCost = 40;
					metalFactor = 1.07;
					crystalFactor = 1.07;
					deutFactor = 1.07;
					energyFactor = 1.01;
					break;
				case LFBuildables.ProductionAssemblyHall:
					metalBaseCost = 100000;
					crystalbaseCost = 10000;
					deutBaseCost = 3000;
					energyBaseCost = 80;
					metalFactor = 1.14;
					crystalFactor = 1.14;
					deutFactor = 1.14;
					energyFactor = 1.04;
					break;
				case LFBuildables.HighPerformanceSynthesiser:
					metalBaseCost = 100000;
					crystalbaseCost = 40000;
					deutBaseCost = 20000;
					energyBaseCost = 60;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.1;
					break;
				case LFBuildables.ChipMassProduction:
					metalBaseCost = 55000;
					crystalbaseCost = 50000;
					deutBaseCost = 30000;
					energyBaseCost = 70;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.05;
					break;
				case LFBuildables.NanoRepairBots:
					metalBaseCost = 250000;
					crystalbaseCost = 125000;
					deutBaseCost = 125000;
					energyBaseCost = 100;
					metalFactor = 1.4;
					crystalFactor = 1.4;
					deutFactor = 1.4;
					energyFactor = 1.05;
					break;
				case LFBuildables.Sanctuary:
					metalBaseCost = 4;
					crystalbaseCost = 3;
					metalFactor = 1.21;
					crystalFactor = 1.21;
					break;
				case LFBuildables.AntimatterCondenser:
					metalBaseCost = 6;
					crystalbaseCost = 3;
					energyBaseCost = 9;
					metalFactor = 1.20;
					crystalFactor = 1.20;
					energyFactor = 1.02;
					break;
				case LFBuildables.VortexChamber:
					metalBaseCost = 20000;
					crystalbaseCost = 20000;
					deutBaseCost = 30000;
					energyBaseCost = 10;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					energyFactor = 1.08;
					break;
				case LFBuildables.HallsOfRealisation:
					metalBaseCost = 7500;
					crystalbaseCost = 5000;
					deutBaseCost = 800;
					energyBaseCost = 15;
					populationBaseCost = 30000000;
					metalFactor = 1.8;
					crystalFactor = 1.8;
					deutFactor = 1.8;
					energyFactor = 1.3;
					populationFactor = 1.1;
					break;
				case LFBuildables.ForumOfTranscendence:
					metalBaseCost = 60000;
					crystalbaseCost = 30000;
					deutBaseCost = 50000;
					energyBaseCost = 30;
					populationBaseCost = 100000000;
					metalFactor = 1.8;
					crystalFactor = 1.8;
					deutFactor = 1.8;
					energyFactor = 1.3;
					populationFactor = 1.1;
					break;
				case LFBuildables.AntimatterConvector:
					metalBaseCost = 8500;
					crystalbaseCost = 5000;
					deutBaseCost = 3000;
					metalFactor = 1.25;
					crystalFactor = 1.25;
					deutFactor = 1.25;
					break;
				case LFBuildables.CloningLaboratory:
					metalBaseCost = 15000;
					crystalbaseCost = 15000;
					deutBaseCost = 20000;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					break;
				case LFBuildables.ChrysalisAccelerator:
					metalBaseCost = 75000;
					crystalbaseCost = 25000;
					deutBaseCost = 30000;
					energyBaseCost = 30;
					metalFactor = 1.05;
					crystalFactor = 1.05;
					deutFactor = 1.05;
					energyFactor = 1.03;
					break;
				case LFBuildables.BioModifier:
					metalBaseCost = 87500;
					crystalbaseCost = 25000;
					deutBaseCost = 30000;
					energyBaseCost = 40;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					energyFactor = 1.02;
					break;
				case LFBuildables.PsionicModulator:
					metalBaseCost = 150000;
					crystalbaseCost = 30000;
					deutBaseCost = 30000;
					energyBaseCost = 140;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					energyFactor = 1.05;
					break;
				case LFBuildables.ShipManufacturingHall:
					metalBaseCost = 75000;
					crystalbaseCost = 50000;
					deutBaseCost = 55000;
					energyBaseCost = 90;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					energyFactor = 1.04;
					break;
				case LFBuildables.SupraRefractor:
					metalBaseCost = 500000;
					crystalbaseCost = 250000;
					deutBaseCost = 250000;
					energyBaseCost = 100;
					metalFactor = 1.4;
					crystalFactor = 1.4;
					deutFactor = 1.4;
					energyFactor = 1.05;
					break;
				default:
					break;
			}

			return CalcLFPrice(level, metalBaseCost, metalFactor, crystalbaseCost, crystalFactor, deutBaseCost, deutFactor, energyBaseCost, energyFactor, populationBaseCost, populationFactor, costReduction, energyCostReduction, populationCostReduction);
		}

		public Resources CalcPrice(LFTechno buildable, int level, double costReduction = 0) {
			long metalBaseCost = 0;
			long crystalbaseCost = 0;
			long deutBaseCost = 0;
			double metalFactor = 0;
			double crystalFactor = 0;
			double deutFactor = 0;

			switch (buildable) {
				case LFTechno.IntergalacticEnvoys:
					metalBaseCost = 5000;
					crystalbaseCost = 2500;
					deutBaseCost = 500;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.HighPerformanceExtractors:
					metalBaseCost = 7000;
					crystalbaseCost = 10000;
					deutBaseCost = 5000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.FusionDrives:
					metalBaseCost = 15000;
					crystalbaseCost = 10000;
					deutBaseCost = 5000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.StealthFieldGenerator:
					metalBaseCost = 20000;
					crystalbaseCost = 15000;
					deutBaseCost = 7500;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.OrbitalDen:
					metalBaseCost = 25000;
					crystalbaseCost = 20000;
					deutBaseCost = 10000;
					metalFactor = 1.4;
					crystalFactor = 1.4;
					deutFactor = 1.4;
					break;
				case LFTechno.ResearchAI:
					metalBaseCost = 35000;
					crystalbaseCost = 25000;
					deutBaseCost = 15000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.HighPerformanceTerraformer:
					metalBaseCost = 70000;
					crystalbaseCost = 40000;
					deutBaseCost = 20000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.EnhancedProductionTechnologies:
					metalBaseCost = 80000;
					crystalbaseCost = 50000;
					deutBaseCost = 20000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.LightFighterMkII:
					metalBaseCost = 320000;
					crystalbaseCost = 240000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.CruiserMkII:
					metalBaseCost = 320000;
					crystalbaseCost = 240000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.ImprovedLabTechnology:
					metalBaseCost = 120000;
					crystalbaseCost = 30000;
					deutBaseCost = 25000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.PlasmaTerraformer:
					metalBaseCost = 100000;
					crystalbaseCost = 40000;
					deutBaseCost = 30000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.LowTemperatureDrives:
					metalBaseCost = 200000;
					crystalbaseCost = 100000;
					deutBaseCost = 100000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.BomberMkII:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.DestroyerMkII:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.BattlecruiserMkII:
					metalBaseCost = 320000;
					crystalbaseCost = 240000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.RobotAssistants:
					metalBaseCost = 300000;
					crystalbaseCost = 180000;
					deutBaseCost = 120000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.Supercomputer:
					metalBaseCost = 500000;
					crystalbaseCost = 300000;
					deutBaseCost = 200000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.VolcanicBatteries:
					metalBaseCost = 10000;
					crystalbaseCost = 6000;
					deutBaseCost = 1000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.AcousticScanning:
					metalBaseCost = 7500;
					crystalbaseCost = 12500;
					deutBaseCost = 5000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.HighEnergyPumpSystems:
					metalBaseCost = 15000;
					crystalbaseCost = 10000;
					deutBaseCost = 5000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.CargoHoldExpansionCivilianShips:
					metalBaseCost = 20000;
					crystalbaseCost = 15000;
					deutBaseCost = 7500;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.MagmaPoweredProduction:
					metalBaseCost = 25000;
					crystalbaseCost = 20000;
					deutBaseCost = 10000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.GeothermalPowerPlants:
					metalBaseCost = 50000;
					crystalbaseCost = 50000;
					deutBaseCost = 20000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.DepthSounding:
					metalBaseCost = 70000;
					crystalbaseCost = 40000;
					deutBaseCost = 20000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.IonCrystalEnhancementHeavyFighter:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.ImprovedStellarator:
					metalBaseCost = 75000;
					crystalbaseCost = 55000;
					deutBaseCost = 25000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.HardenedDiamondDrillHeads:
					metalBaseCost = 85000;
					crystalbaseCost = 40000;
					deutBaseCost = 35000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.SeismicMiningTechnology:
					metalBaseCost = 120000;
					crystalbaseCost = 30000;
					deutBaseCost = 25000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.MagmaPoweredPumpSystems:
					metalBaseCost = 100000;
					crystalbaseCost = 40000;
					deutBaseCost = 30000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.IonCrystalModules:
					metalBaseCost = 200000;
					crystalbaseCost = 100000;
					deutBaseCost = 100000;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					break;
				case LFTechno.OptimisedSiloConstructionMethod:
					metalBaseCost = 220000;
					crystalbaseCost = 110000;
					deutBaseCost = 110000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.DiamondEnergyTransmitter:
					metalBaseCost = 240000;
					crystalbaseCost = 120000;
					deutBaseCost = 120000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.ObsidianShieldReinforcement:
					metalBaseCost = 250000;
					crystalbaseCost = 250000;
					deutBaseCost = 250000;
					metalFactor = 1.4;
					crystalFactor = 1.4;
					deutFactor = 1.4;
					break;
				case LFTechno.RuneShields:
					metalBaseCost = 500000;
					crystalbaseCost = 300000;
					deutBaseCost = 200000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.RocktalCollectorEnhancement:
					metalBaseCost = 300000;
					crystalbaseCost = 180000;
					deutBaseCost = 120000;
					metalFactor = 1.7;
					crystalFactor = 1.7;
					deutFactor = 1.7;
					break;
				case LFTechno.CatalyserTechnology:
					metalBaseCost = 10000;
					crystalbaseCost = 6000;
					deutBaseCost = 1000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.PlasmaDrive:
					metalBaseCost = 7500;
					crystalbaseCost = 12500;
					deutBaseCost = 5000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.EfficiencyModule:
					metalBaseCost = 15000;
					crystalbaseCost = 10000;
					deutBaseCost = 5000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.DepotAI:
					metalBaseCost = 20000;
					crystalbaseCost = 15000;
					deutBaseCost = 7500;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.GeneralOverhaulLightFighter:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.AutomatedTransportLines:
					metalBaseCost = 50000;
					crystalbaseCost = 50000;
					deutBaseCost = 20000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.ImprovedDroneAI:
					metalBaseCost = 70000;
					crystalbaseCost = 40000;
					deutBaseCost = 20000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.ExperimentalRecyclingTechnology:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.GeneralOverhaulCruiser:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.SlingshotAutopilot:
					metalBaseCost = 85000;
					crystalbaseCost = 40000;
					deutBaseCost = 35000;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					break;
				case LFTechno.HighTemperatureSuperconductors:
					metalBaseCost = 120000;
					crystalbaseCost = 30000;
					deutBaseCost = 25000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.GeneralOverhaulBattleship:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.ArtificialSwarmIntelligence:
					metalBaseCost = 200000;
					crystalbaseCost = 100000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.GeneralOverhaulBattlecruiser:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.GeneralOverhaulBomber:
					metalBaseCost = 320000;
					crystalbaseCost = 240000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.GeneralOverhaulDestroyer:
					metalBaseCost = 320000;
					crystalbaseCost = 240000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.ExperimentalWeaponsTechnology:
					metalBaseCost = 500000;
					crystalbaseCost = 300000;
					deutBaseCost = 200000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.MechanGeneralEnhancement:
					metalBaseCost = 300000;
					crystalbaseCost = 180000;
					deutBaseCost = 120000;
					metalFactor = 1.7;
					crystalFactor = 1.7;
					deutFactor = 1.7;
					break;
				case LFTechno.HeatRecovery:
					metalBaseCost = 10000;
					crystalbaseCost = 6000;
					deutBaseCost = 1000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.SulphideProcess:
					metalBaseCost = 7500;
					crystalbaseCost = 12500;
					deutBaseCost = 5000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.PsionicNetwork:
					metalBaseCost = 15000;
					crystalbaseCost = 10000;
					deutBaseCost = 5000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.TelekineticTractorBeam:
					metalBaseCost = 20000;
					crystalbaseCost = 15000;
					deutBaseCost = 7500;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.EnhancedSensorTechnology:
					metalBaseCost = 25000;
					crystalbaseCost = 20000;
					deutBaseCost = 10000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.NeuromodalCompressor:
					metalBaseCost = 50000;
					crystalbaseCost = 50000;
					deutBaseCost = 20000;
					metalFactor = 1.3;
					crystalFactor = 1.3;
					deutFactor = 1.3;
					break;
				case LFTechno.NeuroInterface:
					metalBaseCost = 70000;
					crystalbaseCost = 40000;
					deutBaseCost = 20000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.InterplanetaryAnalysisNetwork:
					metalBaseCost = 80000;
					crystalbaseCost = 50000;
					deutBaseCost = 20000;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					break;
				case LFTechno.OverclockingHeavyFighter:
					metalBaseCost = 320000;
					crystalbaseCost = 240000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.TelekineticDrive:
					metalBaseCost = 85000;
					crystalbaseCost = 40000;
					deutBaseCost = 35000;
					metalFactor = 1.2;
					crystalFactor = 1.2;
					deutFactor = 1.2;
					break;
				case LFTechno.SixthSense:
					metalBaseCost = 120000;
					crystalbaseCost = 30000;
					deutBaseCost = 25000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.Psychoharmoniser:
					metalBaseCost = 100000;
					crystalbaseCost = 40000;
					deutBaseCost = 30000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.EfficientSwarmIntelligence:
					metalBaseCost = 200000;
					crystalbaseCost = 100000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.OverclockingLargeCargo:
					metalBaseCost = 160000;
					crystalbaseCost = 120000;
					deutBaseCost = 50000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.GravitationSensors:
					metalBaseCost = 240000;
					crystalbaseCost = 120000;
					deutBaseCost = 120000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.OverclockingBattleship:
					metalBaseCost = 320000;
					crystalbaseCost = 240000;
					deutBaseCost = 100000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.PsionicShieldMatrix:
					metalBaseCost = 500000;
					crystalbaseCost = 300000;
					deutBaseCost = 200000;
					metalFactor = 1.5;
					crystalFactor = 1.5;
					deutFactor = 1.5;
					break;
				case LFTechno.KaeleshDiscovererEnhancement:
					metalBaseCost = 300000;
					crystalbaseCost = 180000;
					deutBaseCost = 120000;
					metalFactor = 1.7;
					crystalFactor = 1.7;
					deutFactor = 1.7;
					break;
				default:
					break;
			}

			return CalcLFPrice(level, metalBaseCost, metalFactor, crystalbaseCost, crystalFactor, deutBaseCost, deutFactor, 0, 0, 0, 0, costReduction);
		}

		private long CalcLFPrice(long baseCost, double factor, int level, double costReduction = 0) {
			return (long) Math.Ceiling(((double) 1 - (costReduction/100)) * ((double) baseCost * (double) level * Math.Pow(factor, level - 1)));
		}

		private long CalcLFEnergyPrice(long baseCost, double factor, int level, double costReduction = 0) {
			return (long) Math.Round(((double) 1 - (costReduction / 100)) * ((double) baseCost * (double) level * Math.Pow(factor, level)));
		}

		private long CalcLFPopulationPrice(long baseCost, double factor, int level, double costReduction = 0) {
			return (long)  Math.Ceiling(((double) 1 - (costReduction / 100)) * ((double) baseCost * Math.Pow(factor, level - 1)));
		}

		private Resources CalcLFPrice(int level, long metalBaseCost, double metalFactor, long crystalBaseCost, double crystalFactor, long deutBaseCost = 0, double deutFactor = 0, long energyBaseCost = 0, double energyFactor = 0, long populationBaseCost = 0, double populationFactor = 0, double costReduction = 0, double energyCostReduction = 0, double populationCostReduction = 0) {
			var output = new Resources() {
				Metal = CalcLFPrice(metalBaseCost, metalFactor, level, costReduction),
				Crystal = CalcLFPrice(crystalBaseCost, crystalFactor, level, costReduction),
				Deuterium = CalcLFPrice(deutBaseCost, deutFactor, level, costReduction),
				Energy = CalcLFEnergyPrice(energyBaseCost, energyFactor, level, energyCostReduction),
				Population = CalcLFPopulationPrice(populationBaseCost, populationFactor, level, populationCostReduction)
			};
			return output;
		}

		public int CalcCumulativeLabLevel(List<Celestial> celestials, Researches researches) {
			int output = 0;

			if (celestials == null) {
				return 0;
			}

			output = celestials
				.Where(c => c.Coordinate.Type == Celestials.Planet)
				.Where(c => c.Facilities != null)
				.OrderByDescending(c => c.Facilities.ResearchLab)
				.Take(researches.IntergalacticResearchNetwork + 1)
				.Sum(c => c.Facilities.ResearchLab);

			return output;
		}

		public long CalcProductionTime(Buildables buildable, int level, ServerData serverData, Facilities facilities, int cumulativeLabLevel = 0) {
			return CalcProductionTime(buildable, level, serverData.Speed, facilities, cumulativeLabLevel);
		}

		public long CalcProductionTime(Buildables buildable, int level, int speed = 1, Facilities facilities = null, int cumulativeLabLevel = 0, bool isDiscoverer = false, bool hasTechnocrat = false) {
			if (facilities == null) {
				facilities = new() {
					RoboticsFactory = 0,
					NaniteFactory = 0,
					Shipyard = 1,
					ResearchLab = 1
				};
			}

			double output = 1;
			long structuralIntegrity = CalcPrice(buildable, level).StructuralIntegrity;

			switch (buildable) {
				case Buildables.MetalMine:
				case Buildables.CrystalMine:
				case Buildables.DeuteriumSynthesizer:
				case Buildables.SolarPlant:
				case Buildables.FusionReactor:
				case Buildables.MetalStorage:
				case Buildables.CrystalStorage:
				case Buildables.DeuteriumTank:
				case Buildables.ShieldedMetalDen:
				case Buildables.UndergroundCrystalDen:
				case Buildables.SeabedDeuteriumDen:
				case Buildables.AllianceDepot:
				case Buildables.RoboticsFactory:
				case Buildables.Shipyard:
				case Buildables.ResearchLab:
				case Buildables.MissileSilo:
				case Buildables.NaniteFactory:
				case Buildables.Terraformer:
				case Buildables.SpaceDock:
				case Buildables.InterstellarAnomalyScanner:
				case Buildables.LunarBase:
				case Buildables.SensorPhalanx:
				case Buildables.JumpGate:
					output = (double) structuralIntegrity / ((double) 2500 * ((double) 1 + (double) facilities.RoboticsFactory) * (double) speed * (double) Math.Pow(2, facilities.NaniteFactory));
					break;

				case Buildables.RocketLauncher:
				case Buildables.LightLaser:
				case Buildables.HeavyLaser:
				case Buildables.GaussCannon:
				case Buildables.IonCannon:
				case Buildables.PlasmaTurret:
				case Buildables.SmallShieldDome:
				case Buildables.LargeShieldDome:
				case Buildables.AntiBallisticMissiles:
				case Buildables.InterplanetaryMissiles:
				case Buildables.SmallCargo:
				case Buildables.LargeCargo:
				case Buildables.LightFighter:
				case Buildables.HeavyFighter:
				case Buildables.Cruiser:
				case Buildables.Battleship:
				case Buildables.ColonyShip:
				case Buildables.Recycler:
				case Buildables.EspionageProbe:
				case Buildables.Bomber:
				case Buildables.SolarSatellite:
				case Buildables.Destroyer:
				case Buildables.Deathstar:
				case Buildables.Battlecruiser:
				case Buildables.Crawler:
				case Buildables.Reaper:
				case Buildables.Pathfinder:
					output = (double) structuralIntegrity / ((double) 2500 * ((double) 1 + (double) facilities.Shipyard) * (double) speed * (double) Math.Pow(2, facilities.NaniteFactory));
					break;

				case Buildables.EspionageTechnology:
				case Buildables.ComputerTechnology:
				case Buildables.WeaponsTechnology:
				case Buildables.ShieldingTechnology:
				case Buildables.ArmourTechnology:
				case Buildables.EnergyTechnology:
				case Buildables.HyperspaceTechnology:
				case Buildables.CombustionDrive:
				case Buildables.ImpulseDrive:
				case Buildables.HyperspaceDrive:
				case Buildables.LaserTechnology:
				case Buildables.IonTechnology:
				case Buildables.PlasmaTechnology:
				case Buildables.IntergalacticResearchNetwork:
				case Buildables.Astrophysics:
				case Buildables.GravitonTechnology:
					if (cumulativeLabLevel == 0) {
						cumulativeLabLevel = facilities.ResearchLab;
					}
					output = (double) structuralIntegrity / ((double) 1000 * ((double) 1 + (double) cumulativeLabLevel) * (double) speed);
					if (isDiscoverer) {
						output = output * 3 / 4;
					}
					if (hasTechnocrat) {
						output = output * 3 / 4;
					}
					break;

				case Buildables.Null:
				default:
					break;
			}

			return (long) Math.Round(output * 3600, 0, MidpointRounding.ToPositiveInfinity);
		}

		public long CalcProductionTime(LFBuildables buildable, int level, int speed = 1, Celestial celestial = null) {
			int baseTime = 0;
			double increaseFactor = 0;
			double speedReduction = 0;

			if (celestial == null)
				celestial = new() {
					LFtype = LFTypes.None,
					LFBuildings = new(),
					LFBonuses = new(),
					Facilities = new(),
				};

			switch (celestial.LFtype) {
				case LFTypes.Rocktal:
					speedReduction = celestial.LFBuildings.Megalith;
					break;
				default:
					break;
			}

			switch (buildable) {
				case LFBuildables.ResidentialSector:
					increaseFactor = 1.21;
					baseTime = 40;
					break;
				case LFBuildables.BiosphereFarm:
					increaseFactor = 1.25;
					baseTime = 40;
					break;
				case LFBuildables.ResearchCentre:
					increaseFactor = 1.25;
					baseTime = 16000;
					break;
				case LFBuildables.AcademyOfSciences:
					increaseFactor = 1.60;
					baseTime = 16000;
					break;
				case LFBuildables.NeuroCalibrationCentre:
					increaseFactor = 1.70;
					baseTime = 64000;
					break;
				case LFBuildables.HighEnergySmelting:
					increaseFactor = 1.30;
					baseTime = 2000;
					break;
				case LFBuildables.FoodSilo:
					increaseFactor = 1.17;
					baseTime = 12000;
					break;
				case LFBuildables.FusionPoweredProduction:
					increaseFactor = 1.20;
					baseTime = 28000;
					break;
				case LFBuildables.Skyscraper:
					increaseFactor = 1.20;
					baseTime = 40000;
					break;
				case LFBuildables.BiotechLab:
					increaseFactor = 1.20;
					baseTime = 52000;
					break;
				case LFBuildables.Metropolis:
					increaseFactor = 1.30;
					baseTime = 90000;
					break;
				case LFBuildables.PlanetaryShield:
					increaseFactor = 1.20;
					baseTime = 95000;
					break;
				case LFBuildables.MeditationEnclave:
					increaseFactor = 1.21;
					baseTime = 40;
					break;
				case LFBuildables.CrystalFarm:
					increaseFactor = 1.21;
					baseTime = 40;
					break;
				case LFBuildables.RuneTechnologium:
					increaseFactor = 1.25;
					baseTime = 16000;
					break;
				case LFBuildables.RuneForge:
					increaseFactor = 1.60;
					baseTime = 16000;
					break;
				case LFBuildables.Oriktorium:
					increaseFactor = 1.70;
					baseTime = 64000;
					break;
				case LFBuildables.MagmaForge:
					increaseFactor = 1.30;
					baseTime = 2000;
					break;
				case LFBuildables.DisruptionChamber:
					increaseFactor = 1.25;
					baseTime = 16000;
					break;
				case LFBuildables.Megalith:
					increaseFactor = 1.40;
					baseTime = 40000;
					break;
				case LFBuildables.CrystalRefinery:
					increaseFactor = 1.20;
					baseTime = 40000;
					break;
				case LFBuildables.DeuteriumSynthesiser:
					increaseFactor = 1.20;
					baseTime = 52000;
					break;
				case LFBuildables.MineralResearchCentre:
					increaseFactor = 1.30;
					baseTime = 90000;
					break;
				case LFBuildables.AdvancedRecyclingPlant:
					increaseFactor = 1.30;
					baseTime = 95000;
					break;
				case LFBuildables.AssemblyLine:
					increaseFactor = 1.22;
					baseTime = 40;
					break;
				case LFBuildables.FusionCellFactory:
					increaseFactor = 1.20;
					baseTime = 48;
					break;
				case LFBuildables.RoboticsResearchCentre:
					increaseFactor = 1.25;
					baseTime = 16000;
					break;
				case LFBuildables.UpdateNetwork:
					increaseFactor = 1.60;
					baseTime = 16000;
					break;
				case LFBuildables.QuantumComputerCentre:
					increaseFactor = 1.70;
					baseTime = 64000;
					break;
				case LFBuildables.AutomatisedAssemblyCentre:
					increaseFactor = 1.30;
					baseTime = 2000;
					break;
				case LFBuildables.HighPerformanceTransformer:
					increaseFactor = 1.40;
					baseTime = 16000;
					break;
				case LFBuildables.MicrochipAssemblyLine:
					increaseFactor = 1.17;
					baseTime = 12000;
					break;
				case LFBuildables.ProductionAssemblyHall:
					increaseFactor = 1.30;
					baseTime = 40000;
					break;
				case LFBuildables.HighPerformanceSynthesiser:
					increaseFactor = 1.20;
					baseTime = 52000;
					break;
				case LFBuildables.ChipMassProduction:
					increaseFactor = 1.30;
					baseTime = 50000;
					break;
				case LFBuildables.NanoRepairBots:
					increaseFactor = 1.40;
					baseTime = 95000;
					break;
				case LFBuildables.Sanctuary:
					increaseFactor = 1.22;
					baseTime = 40;
					break;
				case LFBuildables.AntimatterCondenser:
					increaseFactor = 1.22;
					baseTime = 40;
					break;
				case LFBuildables.VortexChamber:
					increaseFactor = 1.25;
					baseTime = 16000;
					break;
				case LFBuildables.HallsOfRealisation:
					increaseFactor = 1.70;
					baseTime = 16000;
					break;
				case LFBuildables.ForumOfTranscendence:
					increaseFactor = 1.80;
					baseTime = 64000;
					break;
				case LFBuildables.AntimatterConvector:
					increaseFactor = 1.35;
					baseTime = 2000;
					break;
				case LFBuildables.CloningLaboratory:
					increaseFactor = 1.20;
					baseTime = 12000;
					break;
				case LFBuildables.ChrysalisAccelerator:
					increaseFactor = 1.18;
					baseTime = 16000;
					break;
				case LFBuildables.BioModifier:
					increaseFactor = 1.20;
					baseTime = 40000;
					break;
				case LFBuildables.PsionicModulator:
					increaseFactor = 1.80;
					baseTime = 52000;
					break;
				case LFBuildables.ShipManufacturingHall:
					increaseFactor = 1.30;
					baseTime = 90000;
					break;
				case LFBuildables.SupraRefractor:
					increaseFactor = 1.30;
					baseTime = 95000;
					break;

				default:
					break;
			}
			return CalcLFTime(level, baseTime, increaseFactor, speed, celestial.Facilities.RoboticsFactory, celestial.Facilities.NaniteFactory, speedReduction);
		}
		public long CalcProductionTime(LFBuildables buildable, int level, ServerData serverData, Celestial celestial) {
			return CalcProductionTime(buildable, level, serverData.Speed, celestial);
		}
		public long CalcProductionTime(LFTechno buildable, int level, int speed = 1, double speedReduction = 0) {
			int baseTime = 0;
			double increaseFactor = 0;

			switch (buildable) {
				case LFTechno.IntergalacticEnvoys:
					increaseFactor = 1.2;
					baseTime = 1000;
					break;
				case LFTechno.HighPerformanceExtractors:
					increaseFactor = 1.3;
					baseTime = 2000;
					break;
				case LFTechno.FusionDrives:
					increaseFactor = 1.3;
					baseTime = 2500;
					break;
				case LFTechno.StealthFieldGenerator:
					increaseFactor = 1.3;
					baseTime = 3500;
					break;
				case LFTechno.OrbitalDen:
					increaseFactor = 1.2;
					baseTime = 4500;
					break;
				case LFTechno.ResearchAI:
					increaseFactor = 1.3;
					baseTime = 5000;
					break;
				case LFTechno.HighPerformanceTerraformer:
					increaseFactor = 1.3;
					baseTime = 8000;
					break;
				case LFTechno.EnhancedProductionTechnologies:
					increaseFactor = 1.3;
					baseTime = 6000;
					break;
				case LFTechno.LightFighterMkII:
					increaseFactor = 1.4;
					baseTime = 6500;
					break;
				case LFTechno.CruiserMkII:
					increaseFactor = 1.4;
					baseTime = 7000;
					break;
				case LFTechno.ImprovedLabTechnology:
					increaseFactor = 1.3;
					baseTime = 7500;
					break;
				case LFTechno.PlasmaTerraformer:
					increaseFactor = 1.3;
					baseTime = 10000;
					break;
				case LFTechno.LowTemperatureDrives:
					increaseFactor = 1.3;
					baseTime = 8500;
					break;
				case LFTechno.BomberMkII:
					increaseFactor = 1.4;
					baseTime = 9000;
					break;
				case LFTechno.DestroyerMkII:
					increaseFactor = 1.4;
					baseTime = 9500;
					break;
				case LFTechno.BattlecruiserMkII:
					increaseFactor = 1.4;
					baseTime = 10000;
					break;
				case LFTechno.RobotAssistants:
					increaseFactor = 1.3;
					baseTime = 11000;
					break;
				case LFTechno.Supercomputer:
					increaseFactor = 1.3;
					baseTime = 13000;
					break;
				case LFTechno.VolcanicBatteries:
					increaseFactor = 1.3;
					baseTime = 1000;
					break;
				case LFTechno.AcousticScanning:
					increaseFactor = 1.3;
					baseTime = 2000;
					break;
				case LFTechno.HighEnergyPumpSystems:
					increaseFactor = 1.3;
					baseTime = 2500;
					break;
				case LFTechno.CargoHoldExpansionCivilianShips:
					increaseFactor = 1.4;
					baseTime = 3500;
					break;
				case LFTechno.MagmaPoweredProduction:
					increaseFactor = 1.3;
					baseTime = 4500;
					break;
				case LFTechno.GeothermalPowerPlants:
					increaseFactor = 1.3;
					baseTime = 5000;
					break;
				case LFTechno.DepthSounding:
					increaseFactor = 1.3;
					baseTime = 5500;
					break;
				case LFTechno.IonCrystalEnhancementHeavyFighter:
					increaseFactor = 1.4;
					baseTime = 6000;
					break;
				case LFTechno.ImprovedStellarator:
					increaseFactor = 1.3;
					baseTime = 6500;
					break;
				case LFTechno.HardenedDiamondDrillHeads:
					increaseFactor = 1.3;
					baseTime = 7000;
					break;
				case LFTechno.SeismicMiningTechnology:
					increaseFactor = 1.3;
					baseTime = 7500;
					break;
				case LFTechno.MagmaPoweredPumpSystems:
					increaseFactor = 1.3;
					baseTime = 8000;
					break;
				case LFTechno.IonCrystalModules:
					increaseFactor = 1.3;
					baseTime = 8500;
					break;
				case LFTechno.OptimisedSiloConstructionMethod:
					increaseFactor = 1.3;
					baseTime = 9000;
					break;
				case LFTechno.DiamondEnergyTransmitter:
					increaseFactor = 1.3;
					baseTime = 9500;
					break;
				case LFTechno.ObsidianShieldReinforcement:
					increaseFactor = 1.4;
					baseTime = 10000;
					break;
				case LFTechno.RuneShields:
					increaseFactor = 1.3;
					baseTime = 13000;
					break;
				case LFTechno.RocktalCollectorEnhancement:
					increaseFactor = 1.4;
					baseTime = 11000;
					break;
				case LFTechno.CatalyserTechnology:
					increaseFactor = 1.3;
					baseTime = 1000;
					break;
				case LFTechno.PlasmaDrive:
					increaseFactor = 1.3;
					baseTime = 2000;
					break;
				case LFTechno.EfficiencyModule:
					increaseFactor = 1.4;
					baseTime = 2500;
					break;
				case LFTechno.DepotAI:
					increaseFactor = 1.3;
					baseTime = 3500;
					break;
				case LFTechno.GeneralOverhaulLightFighter:
					increaseFactor = 1.4;
					baseTime = 4500;
					break;
				case LFTechno.AutomatedTransportLines:
					increaseFactor = 1.3;
					baseTime = 5000;
					break;
				case LFTechno.ImprovedDroneAI:
					increaseFactor = 1.3;
					baseTime = 5500;
					break;
				case LFTechno.ExperimentalRecyclingTechnology:
					increaseFactor = 1.4;
					baseTime = 6000;
					break;
				case LFTechno.GeneralOverhaulCruiser:
					increaseFactor = 1.4;
					baseTime = 6500;
					break;
				case LFTechno.SlingshotAutopilot:
					increaseFactor = 1.3;
					baseTime = 7000;
					break;
				case LFTechno.HighTemperatureSuperconductors:
					increaseFactor = 1.3;
					baseTime = 7500;
					break;
				case LFTechno.GeneralOverhaulBattleship:
					increaseFactor = 1.4;
					baseTime = 8000;
					break;
				case LFTechno.ArtificialSwarmIntelligence:
					increaseFactor = 1.3;
					baseTime = 8500;
					break;
				case LFTechno.GeneralOverhaulBattlecruiser:
					increaseFactor = 1.4;
					baseTime = 9000;
					break;
				case LFTechno.GeneralOverhaulBomber:
					increaseFactor = 1.4;
					baseTime = 9500;
					break;
				case LFTechno.GeneralOverhaulDestroyer:
					increaseFactor = 1.4;
					baseTime = 10000;
					break;
				case LFTechno.ExperimentalWeaponsTechnology:
					increaseFactor = 1.3;
					baseTime = 13000;
					break;
				case LFTechno.MechanGeneralEnhancement:
					increaseFactor = 1.4;
					baseTime = 11000;
					break;
				case LFTechno.HeatRecovery:
					increaseFactor = 1.4;
					baseTime = 1000;
					break;
				case LFTechno.SulphideProcess:
					increaseFactor = 1.3;
					baseTime = 2000;
					break;
				case LFTechno.PsionicNetwork:
					increaseFactor = 1.4;
					baseTime = 2500;
					break;
				case LFTechno.TelekineticTractorBeam:
					increaseFactor = 1.4;
					baseTime = 3500;
					break;
				case LFTechno.EnhancedSensorTechnology:
					increaseFactor = 1.4;
					baseTime = 4500;
					break;
				case LFTechno.NeuromodalCompressor:
					increaseFactor = 1.4;
					baseTime = 5000;
					break;
				case LFTechno.NeuroInterface:
					increaseFactor = 1.3;
					baseTime = 5500;
					break;
				case LFTechno.InterplanetaryAnalysisNetwork:
					increaseFactor = 1.2;
					baseTime = 6000;
					break;
				case LFTechno.OverclockingHeavyFighter:
					increaseFactor = 1.4;
					baseTime = 6500;
					break;
				case LFTechno.TelekineticDrive:
					increaseFactor = 1.2;
					baseTime = 7000;
					break;
				case LFTechno.SixthSense:
					increaseFactor = 1.4;
					baseTime = 7500;
					break;
				case LFTechno.Psychoharmoniser:
					increaseFactor = 1.3;
					baseTime = 8000;
					break;
				case LFTechno.EfficientSwarmIntelligence:
					increaseFactor = 1.3;
					baseTime = 8500;
					break;
				case LFTechno.OverclockingLargeCargo:
					increaseFactor = 1.4;
					baseTime = 9000;
					break;
				case LFTechno.GravitationSensors:
					increaseFactor = 1.4;
					baseTime = 9500;
					break;
				case LFTechno.OverclockingBattleship:
					increaseFactor = 1.4;
					baseTime = 10000;
					break;
				case LFTechno.PsionicShieldMatrix:
					increaseFactor = 1.3;
					baseTime = 13000;
					break;
				case LFTechno.KaeleshDiscovererEnhancement:
					increaseFactor = 1.4;
					baseTime = 11000;
					break;

				default:
					break;
			}
			return CalcLFTime(level, baseTime, increaseFactor, speed, speedReduction);
		}
		public long CalcProductionTime(LFTechno buildable, int level, ServerData serverData, double speedReduction = 0) {
			return CalcProductionTime(buildable, level, serverData.Speed, speedReduction);
		}

		private long CalcLFTime(int level, int baseTime, double increaseFactor, int speed = 1, double speedReduction = 0) {
			long duration = (long) Math.Floor((double) level * (double) baseTime * (double) Math.Pow(increaseFactor, level));
			duration = (long) Math.Floor((double)(1 - 0.01 * speedReduction) * duration);
			duration = (long) Math.Floor((double) duration / (double) speed);
			return duration;
		}

		private long CalcLFTime(int level, int baseTime, double increaseFactor, int speed = 1, int robots = 0, int nanites = 1, double speedReduction = 0) {
			long duration = (long) Math.Round((double) level * (double) baseTime * (double) Math.Pow(increaseFactor, level));
			duration = (long) Math.Round((double) duration / (double) ((double) (robots + 1) * Math.Pow(2, nanites)));
			duration = (long) Math.Round((double) (1 - speedReduction / 100) * (double) duration / (double) speed);
			
			return duration;
		}

		public long CalcMaxBuildableNumber(Buildables buildable, Resources resources) {
			long output;
			Resources oneItemCost = CalcPrice(buildable, 1);

			long maxPerMet = long.MaxValue;
			long maxPerCry = long.MaxValue;
			long maxPerDeut = long.MaxValue;

			if (oneItemCost.Metal > 0)
				maxPerMet = (long) Math.Round((float) resources.Metal / (float) oneItemCost.Metal, 0, MidpointRounding.ToZero);
			if (oneItemCost.Crystal > 0)
				maxPerCry = (long) Math.Round((float) resources.Crystal / (float) oneItemCost.Crystal, 0, MidpointRounding.ToZero);
			if (oneItemCost.Deuterium > 0)
				maxPerDeut = (long) Math.Round((float) resources.Deuterium / (float) oneItemCost.Deuterium, 0, MidpointRounding.ToZero);

			output = Math.Min(maxPerMet, Math.Min(maxPerCry, maxPerDeut));
			if (output == long.MaxValue)
				output = 0;

			return output;
		}

		public Defences CalcmaxDefencesBuildable(Defences defences, Resources resources) {
			Defences output = new();
			Dictionary<Buildables, long> defenceTypes = defences.GetDefenceTypesWithAmount();
			Resources resourcesLeft = resources;

			bool canBuild = true;
			while (canBuild) {
				canBuild = false;
				foreach (var (defenceType, amountNeeded) in defenceTypes) {
					if (amountNeeded <= 0)
						continue;
					Resources unitCost = CalcPrice(defenceType, 1);
					if (resourcesLeft.IsEnoughFor(unitCost)) {
						output.Add(defenceType.ToString(), 1);
						resourcesLeft = resourcesLeft.Difference(unitCost);
						defenceTypes[defenceType]--;
						canBuild = true;
					}
				}
			}
			return output;
		}
	}
}
