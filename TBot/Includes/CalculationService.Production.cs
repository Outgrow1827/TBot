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
	// Production calculations part of CalculationService; moved out without changing the logic.
	public partial class CalculationService {
		public long CalcEnergyProduction(Buildables buildable, int level, int energyTechnology = 0, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasEngineer = false, bool hasStaff = false) {
			long prod = 0;
			if (buildable == Buildables.SolarPlant) {
				prod = (long) Math.Round(20 * level * Math.Pow(1.1, level) * ratio);
			} else if (buildable == Buildables.FusionReactor) {
				prod = (long) Math.Round(30 * level * Math.Pow(1.05 + (0.01 * energyTechnology), level) * ratio);
			}

			if (hasEngineer) {
				prod += (long) Math.Round(prod * 0.1);
			}
			if (hasStaff) {
				prod += (long) Math.Round(prod * 0.02);
			}
			if (playerClass == CharacterClass.Collector) {
				prod += (long) Math.Round(prod * 0.1);
			}

			return prod;
		}

		public long CalcEnergyProduction(Buildables buildable, int level, Researches researches, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasEngineer = false, bool hasStaff = false) {
			return CalcEnergyProduction(buildable, level, researches.EnergyTechnology, ratio, playerClass, hasEngineer, hasStaff);
		}

		public long CalcMetalProduction(int level, int position, int speedFactor, float ratio = 1, int plasma = 0, float metalLFBonus = 0, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			int baseProd = position switch {
				6 => (int) Math.Round(30 + (30 * 0.17)),
				7 => (int) Math.Round(30 + (30 * 0.23)),
				8 => (int) Math.Round(30 + (30 * 0.35)),
				9 => (int) Math.Round(30 + (30 * 0.23)),
				10 => (int) Math.Round(30 + (30 * 0.17)),
				_ => 30,
			};
			baseProd *= speedFactor;
			if (level == 0)
				return baseProd;
			int prod = (int) Math.Round((float) (baseProd * level * Math.Pow(1.1, level)));
			int plasmaProd = (int) Math.Round(prod * 0.01 * plasma);
			int geologistProd = 0;
			if (hasGeologist) {
				geologistProd = (int) Math.Round(prod * 0.1);
			}
			int staffProd = 0;
			if (hasStaff) {
				staffProd = (int) Math.Round(prod * 0.02);
			}
			int classProd = 0;
			if (playerClass == CharacterClass.Collector) {
				classProd = (int) Math.Round(prod * 0.25);
			}
			int crawlerProd = 0;
			if (crawlers > 0) {
				crawlerProd = (int) Math.Round(prod * crawlers * 0.003);
			}
			int bonusProd = 0;
			if (metalLFBonus > 0) {
				bonusProd = (int) Math.Round(prod * metalLFBonus / 100);
			}
			return (long) Math.Round(((prod + plasmaProd + geologistProd + staffProd + classProd + bonusProd) * ratio + crawlerProd * crawlerRatio), 0);
		}

		public long CalcMetalProduction(Buildings buildings, int position, int speedFactor, float ratio = 1, Researches researches = null, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			if (researches == null)
				researches = new Researches() { PlasmaTechnology = 0 };
			if (lfBonuses == null)
				lfBonuses = new() { Production = new() { Metal = 0 } };
			return CalcMetalProduction(buildings.MetalMine, position, speedFactor, ratio, researches.PlasmaTechnology, lfBonuses.Production.Metal, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio);
		}

		public long CalcMetalProduction(Planet planet, int speedFactor, float ratio = 1, Researches researches = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			if (planet.Buildings == null)
				return 0;
			if (researches == null)
				researches = new Researches() { PlasmaTechnology = 0 };
			if (planet.LFBonuses == null)
				planet.LFBonuses = new() { Production = new() { Metal = 0 } };
			return CalcMetalProduction(planet.Buildings.MetalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio);
		}

		public long CalcCrystalProduction(int level, int position, int speedFactor, float ratio = 1, int plasma = 0, float crystalLFBonus = 0, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			int baseProd = position switch {
				1 => (int) Math.Round(20 + (20 * 0.3)),
				2 => (int) Math.Round(20 + (20 * 0.2)),
				3 => (int) Math.Round(20 + (20 * 0.1)),
				_ => 20,
			};
			baseProd *= speedFactor;
			if (level == 0)
				return baseProd;
			int prod = (int) Math.Round((float) (baseProd * level * Math.Pow(1.1, level)));
			int plasmaProd = (int) Math.Round(prod * 0.0066 * plasma);
			int geologistProd = 0;
			if (hasGeologist) {
				geologistProd = (int) Math.Round(prod * 0.1);
			}
			int staffProd = 0;
			if (hasStaff) {
				staffProd = (int) Math.Round(prod * 0.02);
			}
			int classProd = 0;
			if (playerClass == CharacterClass.Collector) {
				classProd = (int) Math.Round(prod * 0.25);
			}
			int crawlerProd = 0;
			if (crawlers > 0) {
				crawlerProd = (int) Math.Round(prod * crawlers * 0.003);
			}
			int bonusProd = 0;
			if (crystalLFBonus > 0) {
				bonusProd = (int) Math.Round(prod * crystalLFBonus / 100);
			}
			return (long) Math.Round(((prod + plasmaProd + geologistProd + staffProd + classProd + bonusProd) * ratio + crawlerProd * crawlerRatio), 0);
		}

		public long CalcCrystalProduction(Buildings buildings, int position, int speedFactor, float ratio = 1, Researches researches = null, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			if (researches == null)
				researches = new Researches() { PlasmaTechnology = 0 };
			if (lfBonuses == null)
				lfBonuses = new() { Production = new() { Crystal = 0 } };
			return CalcCrystalProduction(buildings.CrystalMine, position, speedFactor, ratio, researches.PlasmaTechnology, lfBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio);
		}

		public long CalcCrystalProduction(Planet planet, int speedFactor, float ratio = 1, Researches researches = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			if (planet.Buildings == null)
				return 0;
			if (researches == null)
				researches = new Researches() { PlasmaTechnology = 0 };
			if (planet.LFBonuses == null)
				planet.LFBonuses = new() { Production = new() { Crystal = 0 } };
			return CalcCrystalProduction(planet.Buildings.CrystalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio);
		}

		public long CalcDeuteriumProduction(int level, float temp, int speedFactor, float ratio = 1, int plasma = 0, float deuteriumLFBonus = 0, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			if (level == 0)
				return 0;
			int baseProd = 10 * speedFactor;
			int prod = (int) Math.Round((float) (baseProd * level * Math.Pow(1.1, level) * ((-0.004 * temp) + 1.36)));
			int plasmaProd = (int) Math.Round(prod * 0.0033 * plasma);
			int geologistProd = 0;
			if (hasGeologist) {
				geologistProd = (int) Math.Round(prod * 0.1);
			}
			int staffProd = 0;
			if (hasStaff) {
				staffProd = (int) Math.Round(prod * 0.02);
			}
			int classProd = 0;
			if (playerClass == CharacterClass.Collector) {
				classProd = (int) Math.Round(prod * 0.25);
			}
			int crawlerProd = 0;
			if (crawlers > 0) {
				crawlerProd = (int) Math.Round(prod * crawlers * 0.003);
			}
			int bonusProd = 0;
			if (deuteriumLFBonus > 0) {
				bonusProd = (int) Math.Round(prod * deuteriumLFBonus / 100);
			}
			return (long) Math.Round(((prod + plasmaProd + geologistProd + staffProd + classProd + bonusProd) * ratio + crawlerProd * crawlerRatio), 0);
		}

		public long CalcDeuteriumProduction(Buildings buildings, Temperature temp, int speedFactor, float ratio = 1, Researches researches = null, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			if (researches == null)
				researches = new Researches() { PlasmaTechnology = 0 };
			if (lfBonuses == null)
				lfBonuses = new() { Production = new() { Deuterium = 0 } };
			return CalcDeuteriumProduction(buildings.DeuteriumSynthesizer, temp.Average, speedFactor, ratio, researches.PlasmaTechnology, lfBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio);
		}

		public long CalcDeuteriumProduction(Planet planet, int speedFactor, float ratio = 1, Researches researches = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			if (planet.Buildings == null)
				return 0;
			if (researches == null)
				researches = new Researches() { PlasmaTechnology = 0 };
			if (planet.LFBonuses == null)
				planet.LFBonuses = new() { Production = new() { Deuterium = 0 } };
			return CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio);
		}

		public Resources CalcPlanetHourlyProduction(Planet planet, int speedFactor, float ratio = 1, Researches researches = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, int crawlers = 0, float crawlerRatio = 1) {
			Resources hourlyProduction = new() {
				Metal = CalcMetalProduction(planet, speedFactor, ratio, researches, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio),
				Crystal = CalcCrystalProduction(planet, speedFactor, ratio, researches, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio),
				Deuterium = CalcDeuteriumProduction(planet, speedFactor, ratio, researches, playerClass, hasGeologist, hasStaff, crawlers, crawlerRatio)
			};
			return hourlyProduction;
		}

		// Port of Bontchev's "Optimal Defense": only RocketLauncher/LightLaser/HeavyLaser/GaussCannon/PlasmaTurret; the rest comes from DefenceToReach.
		public Defences CalcNeededDefenceFromProduction(Planet celestial, Researches researches, ServerData serverData, int coverageHours, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false) {
			Resources hourlyProduction = CalcPlanetHourlyProduction(celestial, serverData.Speed, 1, researches, playerClass, hasGeologist, hasStaff);

			// Fusion Reactor deuterium consumption isn't accounted for in CalcDeuteriumProduction -
			// subtract it separately, capped so production never goes negative.
			if (celestial.Buildings.FusionReactor > 0) {
				long fusionConsumption = (long) Math.Round(10 * celestial.Buildings.FusionReactor * Math.Pow(1.1, celestial.Buildings.FusionReactor), 0, MidpointRounding.ToPositiveInfinity);
				hourlyProduction.Deuterium = Math.Max(0, hourlyProduction.Deuterium - fusionConsumption);
			}

			long productionOverPeriod = (hourlyProduction.Metal + hourlyProduction.Crystal + hourlyProduction.Deuterium) * coverageHours;
			long currentStock = celestial.Resources.Metal + celestial.Resources.Crystal + celestial.Resources.Deuterium;

			// Debris value of the fleet currently sitting idle on this celestial - only a fraction
			// of a destroyed ship's cost survives as debris (ServerData.DebrisFactor).
			long fleetCost = 0;
			foreach (Buildables shipType in Enum.GetValues<Buildables>()) {
				long amount = celestial.Ships.GetAmount(shipType);
				if (amount <= 0)
					continue;
				Resources unitCost = CalcPrice(shipType, 1);
				fleetCost += (unitCost.Metal + unitCost.Crystal) * amount;
			}
			long fleetDebrisValue = (long) (fleetCost * serverData.DebrisFactor);

			const float lootPercent = 75f;
			// debrisPct is capped below 100 so the (100.0 - debrisPct) denominators can't become 0 and turn the needed* values into Infinity/NaN.
			double debrisPct = Math.Min(99.0, serverData.DebrisFactorDef * 100);
			double totalLoot = fleetDebrisValue + (productionOverPeriod + currentStock) * (lootPercent / 100.0);

			double neededPT = Math.Ceiling(5.0658556 * totalLoot * (70.0 / (100.0 - debrisPct)) / 100000.0);
			double neededGC = Math.Max(0, Math.Ceiling(totalLoot / (10000.0 * (100.0 - debrisPct) / 100.0) - neededPT));
			double neededHL = Math.Max(0, Math.Ceiling((totalLoot / (4000.0 * (100.0 - debrisPct) / 100.0) - neededPT - neededGC) / 0.6));
			double neededRLLL = Math.Max(0, Math.Ceiling(totalLoot / (1000.0 * (100.0 - debrisPct) / 100.0) - neededPT - neededGC - neededHL));
			long neededRL = (long) Math.Ceiling(neededRLLL * 2.0 / 3.0);
			long neededLL = (long) Math.Ceiling(neededRLLL / 3.0);

			return new Defences(
				rocketlauncher: neededRL,
				lightlaser: neededLL,
				heavylaser: (long) neededHL,
				gausscannon: (long) neededGC,
				plasmaturret: (long) neededPT
			);
		}
	}
}
