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
	// Calculation service: lifeform food, living space and consumption.
	public partial class CalculationService {
		public long CalcFoodProduction(Planet planet) {
			var foodFactory = GetFoodBuilding(planet.LFtype);
			var level = planet.GetLevel(foodFactory);
			var bonus = CalcFoodProductionBonus(planet);
			return CalcFoodProduction(foodFactory, level, bonus);
		}

		public long CalcFoodProduction(LFBuildables foodFactory, int level, double bonus = 0) {
			long output = 0;
			long baseProd = 0;
			double increaseFactor = 0;

			switch (foodFactory) {
				case LFBuildables.BiosphereFarm:
					baseProd = 10;
					increaseFactor = 1.14;
					break;
				case LFBuildables.CrystalFarm:
					baseProd = 6;
					increaseFactor = 1.14;
					break;
				case LFBuildables.FusionCellFactory:
					baseProd = 23;
					increaseFactor = 1.12;
					break;
				case LFBuildables.AntimatterCondenser:
					baseProd = 12;
					increaseFactor = 1.14;
					break;
				default:
					break;
			}

			output = (long) Math.Floor(baseProd * Math.Pow(increaseFactor, level) * (level + 1) * (1 + bonus));
			return output;
		}

		public double CalcFoodProductionBonus(Planet planet) {
			double bonus = 0;

			switch (planet.LFtype) {
				case LFTypes.Humans:
					bonus += planet.GetLevel(LFBuildables.BiotechLab) * 0.05;
					break;
				case LFTypes.Mechas:
					bonus += planet.GetLevel(LFBuildables.MicrochipAssemblyLine) * 0.02;
					break;
				case LFTypes.Rocktal:
				case LFTypes.Kaelesh:
				default:
					break;
			}

			return bonus;
		}

		public long CalcLivingSpace(Planet planet) {
			var popuFactory = GetPopulationBuilding(planet.LFtype);
			var level = planet.GetLevel(popuFactory);
			var bonus = CalcLivingSpaceBonus(planet);
			return CalcLivingSpace(popuFactory, level, bonus);
		}

		public long CalcLivingSpace(LFBuildables populationFactory, int level, double bonus = 0) {
			long output = 0;
			long baseProd = 0;			
			double prodIncreaseFactor = 0;

			switch (populationFactory) {
				case LFBuildables.ResidentialSector:
					baseProd = 210;
					prodIncreaseFactor = 1.21;
					break;
				case LFBuildables.MeditationEnclave:
					baseProd = 150;
					prodIncreaseFactor = 1.216;
					break;
				case LFBuildables.AssemblyLine:
					baseProd = 500;
					prodIncreaseFactor = 1.205;
					break;
				case LFBuildables.Sanctuary:
					baseProd = 250;
					prodIncreaseFactor = 1.21;
					break;
				default:
					break;
			}

			output = (long) Math.Floor(baseProd * Math.Pow(prodIncreaseFactor, level) * (level + 1) * (1 + bonus));
			return output;
		}

		public double CalcLivingSpaceBonus(Planet planet) {
			double bonus = 0;

			switch (planet.LFtype) {
				case LFTypes.Humans:
					bonus += planet.GetLevel(LFBuildables.Skyscraper) * 0.015;
					break;
				case LFTypes.Mechas:
					bonus += planet.GetLevel(LFBuildables.ProductionAssemblyHall) * 0.02;
					break;
				case LFTypes.Kaelesh:
					bonus += planet.GetLevel(LFBuildables.ChrysalisAccelerator) * 0.02;
					break;
				case LFTypes.Rocktal:
				default:
					break;
			}

			return bonus;
		}
		
		public long CalcFoodConsumption(Planet planet) {
			var popuFactory = GetPopulationBuilding(planet.LFtype);
			var level = planet.GetLevel(popuFactory);
			var bonus = CalcFoodConsumptionBonus(planet);
			return CalcFoodConsumption(popuFactory, level, bonus);
		}

		public long CalcFoodConsumption(LFBuildables populationFactory, int level, double bonus = 0) {
			long output = 0;
			long consumptionBase = 0;
			double consumptionIncreaseFactor = 0;

			switch (populationFactory) {
				case LFBuildables.ResidentialSector:
					consumptionBase = 9;
					consumptionIncreaseFactor = 1.15;
					break;
				case LFBuildables.MeditationEnclave:
					consumptionBase = 5;
					consumptionIncreaseFactor = 1.15;
					break;
				case LFBuildables.AssemblyLine:
					consumptionBase = 22;
					consumptionIncreaseFactor = 1.15;
					break;
				case LFBuildables.Sanctuary:
					consumptionBase = 11;
					consumptionIncreaseFactor = 1.15;
					break;
				default:
					break;
			}

			output = (long) Math.Floor(consumptionBase * Math.Pow(consumptionIncreaseFactor, level) * (level + 1) * (1 + bonus));
			return output;
		}

		public double CalcFoodConsumptionBonus(Planet planet) {
			double bonus = 0;

			switch (planet.LFtype) {
				case LFTypes.Humans:
					bonus += planet.GetLevel(LFBuildables.FoodSilo) * 0.01;
					break;
				case LFTypes.Kaelesh:
					bonus += planet.GetLevel(LFBuildables.AntimatterConvector) * 0.01;
					break;
				case LFTypes.Rocktal:
				case LFTypes.Mechas:
				default:
					break;
			}

			return bonus;
		}
	}
}
