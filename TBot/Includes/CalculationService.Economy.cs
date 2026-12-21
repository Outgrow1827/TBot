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
	// Economy and return-on-investment calculations part of CalculationService; moved out without changing the logic.
	public partial class CalculationService {
		public long GetRequiredEnergyDelta(Buildables buildable, int level) {
			if (buildable == Buildables.MetalMine || buildable == Buildables.CrystalMine || buildable == Buildables.DeuteriumSynthesizer) {
				if (level > 1) {
					var prevLevelResources = CalcPrice(buildable, level - 1);
					var thisLevelResources = CalcPrice(buildable, level);
					return thisLevelResources.Energy - prevLevelResources.Energy;
				} else
					return CalcPrice(buildable, 1).Energy;
			} else
				return 0;
		}

		public long GetProductionEnergyDelta(Buildables buildable, int level, int energyTechnology = 0, float ratio = 1, CharacterClass userClass = CharacterClass.NoClass, bool hasEngineer = false, bool hasStaff = false) {
			if (buildable == Buildables.SolarSatellite || buildable == Buildables.SolarPlant || buildable == Buildables.FusionReactor) {
				if (level > 1) {
					var prevLevelEnergy = CalcEnergyProduction(buildable, level - 1, energyTechnology, ratio, userClass, hasEngineer, hasStaff);
					var thisLevelEnergy = CalcEnergyProduction(buildable, level, energyTechnology, ratio, userClass, hasEngineer, hasStaff);
					return thisLevelEnergy - prevLevelEnergy;
				} else
					return CalcEnergyProduction(buildable, 1, energyTechnology, ratio, userClass, hasEngineer, hasStaff);
			} else
				return 0;
		}

		public int GetNextLevel(Celestial planet, Buildables buildable, bool isCollector = false, bool hasEngineer = false, bool hasFullStaff = false) {
			int output = 0;
			if (buildable == Buildables.SolarSatellite) {
				if (planet is Planet)
					output = CalcNeededSolarSatellites(planet as Planet, Math.Abs(planet.Resources.Energy), isCollector, hasEngineer, hasFullStaff);
			} else if (output == 0 && planet is Planet) {
				foreach (PropertyInfo prop in planet.Buildings.GetType().GetProperties()) {
					if (prop.Name == buildable.ToString()) {
						output = (int) prop.GetValue(planet.Buildings) + 1;
					}
				}
			}

			if (output == 0) {
				foreach (PropertyInfo prop in planet.Facilities.GetType().GetProperties()) {
					if (prop.Name == buildable.ToString()) {
						output = (int) prop.GetValue(planet.Facilities) + 1;
					}
				}
			}
			return output;
		}

		public int GetNextLevel(Researches researches, Buildables buildable) {
			int output = 0;
			if (output == 0) {
				foreach (PropertyInfo prop in researches.GetType().GetProperties()) {
					if (prop.Name == buildable.ToString()) {
						output = (int) prop.GetValue(researches) + 1;
					}
				}
			}
			return output;
		}

		public int GetNextLevel(Celestial planet, LFBuildables buildable) {
			int output = 0;
			if (planet is Planet) {
				foreach (PropertyInfo prop in planet.LFBuildings.GetType().GetProperties()) {
					if (prop.Name == buildable.ToString()) {
						output = (int) prop.GetValue(planet.LFBuildings) + 1;
					}
				}
			}
			return output;
		}

		public int GetNextLevel(Celestial planet, LFTechno buildable) {
			int output = 0;
			if (buildable is LFTechno.None) {
				return output;
			}
			if (planet is Celestial) {
				int? level = planet.LFTechs.GetLevel(buildable);
				if (level is null) {
					return output;
				}
				output = planet.LFTechs.GetLevel(buildable) + 1;
			}
			return output;
		}

		public long CalcDepositCapacity(int level) {
			return 5000 * (long) (2.5 * Math.Pow(Math.E, (20.0 * level / 33.0)));
		}

		public bool ShouldBuildMetalStorage(Planet planet, int maxLevel, int speedFactor, int hours = 12, float ratio = 1, Researches researches = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool forceIfFull = false) {
			long metalProduction = CalcMetalProduction(planet, speedFactor, ratio, researches, playerClass, hasGeologist, hasStaff);
			long metalCapacity = CalcDepositCapacity(planet.Buildings.MetalStorage);
			if (forceIfFull && planet.Resources.Metal >= metalCapacity && GetNextLevel(planet, Buildables.MetalStorage) <= maxLevel)
				return true;
			if (metalCapacity < hours * metalProduction && GetNextLevel(planet, Buildables.MetalStorage) <= maxLevel)
				return true;
			else
				return false;
		}

		public bool ShouldBuildCrystalStorage(Planet planet, int maxLevel, int speedFactor, int hours = 12, float ratio = 1, Researches researches = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool forceIfFull = false) {
			long crystalProduction = CalcCrystalProduction(planet, speedFactor, ratio, researches, playerClass, hasGeologist, hasStaff);
			long crystalCapacity = CalcDepositCapacity(planet.Buildings.CrystalStorage);
			if (forceIfFull && planet.Resources.Crystal >= crystalCapacity && GetNextLevel(planet, Buildables.CrystalStorage) <= maxLevel)
				return true;
			if (crystalCapacity < hours * crystalProduction && GetNextLevel(planet, Buildables.CrystalStorage) <= maxLevel)
				return true;
			else
				return false;
		}

		public bool ShouldBuildDeuteriumTank(Planet planet, int maxLevel, int speedFactor, int hours = 12, float ratio = 1, Researches researches = null, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool forceIfFull = false) {
			long deuteriumProduction = CalcDeuteriumProduction(planet, speedFactor, ratio, researches, playerClass, hasGeologist, hasStaff);
			long deuteriumCapacity = CalcDepositCapacity(planet.Buildings.DeuteriumTank);
			if (forceIfFull && planet.Resources.Deuterium >= deuteriumCapacity && GetNextLevel(planet, Buildables.DeuteriumTank) <= maxLevel)
				return true;
			if (deuteriumCapacity < hours * deuteriumProduction && GetNextLevel(planet, Buildables.DeuteriumTank) <= maxLevel)
				return true;
			else
				return false;
		}

		public bool ShouldBuildEnergySource(Planet planet) {
			if (planet.ResourcesProduction.Energy.Available < 0)
				return true;
			else
				return false;
		}

		public Buildables GetNextEnergySourceToBuild(Planet planet, int maxSolarPlant, int maxFusionReactor, bool buildSolarSatellites = true) {
			if (planet.Buildings.SolarPlant < maxSolarPlant)
				return Buildables.SolarPlant;
			if (planet.Buildings.DeuteriumSynthesizer >= 5 && planet.Buildings.FusionReactor < maxFusionReactor)
				return Buildables.FusionReactor;
			if (buildSolarSatellites) {
				if (planet.Facilities.Shipyard >= 1)
					return Buildables.SolarSatellite;
				else if (planet.Facilities.RoboticsFactory >= 2)
					return Buildables.Shipyard;
				else
					return Buildables.RoboticsFactory;
			}
			return Buildables.Null;
		}

		public int GetSolarSatelliteOutput(Planet planet, bool isCollector = false, bool hasEngineer = false, bool hasFullStaff = false) {
			float production = (planet.Temperature.Average + 160) / 6;
			float collectorProd = 0;
			float engineerProd = 0;
			float staffProd = 0;
			if (isCollector)
				collectorProd = (float) 0.1 * production;
			if (hasEngineer)
				engineerProd = (float) 0.1 * production;
			if (hasFullStaff)
				staffProd = (float) 0.02 * production;
			return (int) Math.Round(production + collectorProd + engineerProd + staffProd);
		}

		public int CalcNeededSolarSatellites(Planet planet, long requiredEnergy = 0, bool isCollector = false, bool hasEngineer = false, bool hasFullStaff = false) {
			if (requiredEnergy <= 0) {
				if (planet.Resources.Energy > 0)
					return 0;
				return (int) Math.Round((float) (Math.Abs(planet.Resources.Energy) / (float) GetSolarSatelliteOutput(planet, isCollector, hasEngineer, hasFullStaff)), MidpointRounding.ToPositiveInfinity);
			} else
				return (int) Math.Round((float) (Math.Abs(requiredEnergy) / (float) GetSolarSatelliteOutput(planet, isCollector, hasEngineer, hasFullStaff)), MidpointRounding.ToPositiveInfinity);
		}

		public Buildables GetNextMineToBuild(Planet planet, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, bool optimizeForStart = true) {
			if (planet.Buildings == null)
				return Buildables.Null;
			if (optimizeForStart && (planet.Buildings.MetalMine < 10 || planet.Buildings.CrystalMine < 7 || planet.Buildings.DeuteriumSynthesizer < 5)) {
				if (planet.Buildings.MetalMine <= planet.Buildings.CrystalMine + 2 && planet.Buildings.MetalMine < maxMetalMine)
					return Buildables.MetalMine;
				else if (planet.Buildings.CrystalMine <= planet.Buildings.DeuteriumSynthesizer + 2 && planet.Buildings.CrystalMine < maxCrystalMine)
					return Buildables.CrystalMine;
				else if (planet.Buildings.DeuteriumSynthesizer < maxDeuteriumSynthetizer)
					return Buildables.DeuteriumSynthesizer;
			}

			var mines = new List<Buildables> { Buildables.MetalMine, Buildables.CrystalMine, Buildables.DeuteriumSynthesizer };
			Dictionary<Buildables, long> dic = new();
			foreach (var mine in mines) {
				if (mine == Buildables.MetalMine && GetNextLevel(planet, mine) > maxMetalMine)
					continue;
				if (mine == Buildables.CrystalMine && GetNextLevel(planet, mine) > maxCrystalMine)
					continue;
				if (mine == Buildables.DeuteriumSynthesizer && GetNextLevel(planet, mine) > maxDeuteriumSynthetizer)
					continue;

				dic.Add(mine, CalcPrice(mine, GetNextLevel(planet, mine)).ConvertedDeuterium);
			}
			if (dic.Count == 0)
				return Buildables.Null;

			dic = dic.OrderBy(m => m.Value)
				.ToDictionary(m => m.Key, m => m.Value);
			return dic.FirstOrDefault().Key;
		}

		public Buildables GetNextMineToBuild(Planet planet, Researches researches = null, int speedFactor = 1, int maxMetalMine = 100, int maxCrystalMine = 100, int maxDeuteriumSynthetizer = 100, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false, bool optimizeForStart = true, float maxDaysOfInvestmentReturn = 36500) {
			if (planet.Buildings == null)
				return Buildables.Null;
			if (researches == null)
				researches = new() { PlasmaTechnology = 0 };
			if (planet.LFBonuses == null || planet.LFBonuses.Production == null)
				planet.LFBonuses = new() { Production = new() { Metal = 0, Crystal = 0, Deuterium = 0 } };

			if (optimizeForStart && (planet.Buildings.MetalMine < 10 || planet.Buildings.CrystalMine < 7 || planet.Buildings.DeuteriumSynthesizer < 5)) {
				if (planet.Buildings.MetalMine <= planet.Buildings.CrystalMine + 2 && planet.Buildings.MetalMine < maxMetalMine)
					return Buildables.MetalMine;
				else if (planet.Buildings.CrystalMine <= planet.Buildings.DeuteriumSynthesizer + 2 && planet.Buildings.CrystalMine < maxCrystalMine)
					return Buildables.CrystalMine;
				else if (planet.Buildings.DeuteriumSynthesizer < maxDeuteriumSynthetizer)
					return Buildables.DeuteriumSynthesizer;
			}

			var mines = new List<Buildables> { Buildables.MetalMine, Buildables.CrystalMine, Buildables.DeuteriumSynthesizer };
			Dictionary<Buildables, float> dic = new();
			foreach (var mine in mines) {
				if (mine == Buildables.MetalMine && GetNextLevel(planet, mine) > maxMetalMine)
					continue;
				if (mine == Buildables.CrystalMine && GetNextLevel(planet, mine) > maxCrystalMine)
					continue;
				if (mine == Buildables.DeuteriumSynthesizer && GetNextLevel(planet, mine) > maxDeuteriumSynthetizer)
					continue;

				dic.Add(mine, CalcDaysOfInvestmentReturn(planet, mine, researches, speedFactor, ratio, playerClass, hasGeologist, hasStaff));
			}
			if (dic.Count == 0)
				return Buildables.Null;
			
			dic = dic.OrderBy(m => m.Value)
				.ToDictionary(m => m.Key, m => m.Value);
			var bestMine = dic.FirstOrDefault().Key;

			if (maxDaysOfInvestmentReturn >= CalcDaysOfInvestmentReturn(planet, bestMine, researches, speedFactor, ratio, playerClass, hasGeologist, hasStaff))
				return bestMine;
			else
				return Buildables.Null;
		}

		public float CalcROI(Planet planet, Buildables buildable, Researches researches = null, int speedFactor = 1, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false) {
			if (researches == null)
				researches = new() { PlasmaTechnology = 0 };
			if (planet.LFBonuses == null || planet.LFBonuses.Production == null)
				planet.LFBonuses = new() { Production = new() { Metal = 0, Crystal = 0, Deuterium = 0 } };

			float currentProd;
			float nextLevelProd;
			float cost;
			switch (buildable) {
				case Buildables.MetalMine:
					currentProd = CalcMetalProduction(planet.Buildings.MetalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5;
					nextLevelProd = CalcMetalProduction(planet.Buildings.MetalMine + 1, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5;
					cost = CalcPrice(buildable, GetNextLevel(planet, buildable)).ConvertedDeuterium;
					break;
				case Buildables.CrystalMine:
					currentProd = CalcCrystalProduction(planet.Buildings.CrystalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5;
					nextLevelProd = CalcCrystalProduction(planet.Buildings.CrystalMine + 1, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5;
					cost = CalcPrice(buildable, GetNextLevel(planet, buildable)).ConvertedDeuterium;
					break;
				case Buildables.DeuteriumSynthesizer:
					currentProd = CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff);
					nextLevelProd = CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer + 1, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff);
					cost = CalcPrice(buildable, GetNextLevel(planet, buildable)).ConvertedDeuterium;
					break;
				default:
					return (float) 0;
			}

			float delta = nextLevelProd - currentProd;
			// A zero cost (price lookup failure) would make this Infinity/NaN, and CalcROI is used to rank
			// which mine to build next - an Infinity would always win the ranking regardless of real value.
			if (cost <= 0)
				return 0;
			return delta / cost;
		}

		public float CalcDaysOfInvestmentReturn(Planet planet, Buildables buildable, Researches researches = null, int speedFactor = 1, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false) {
			if (buildable == Buildables.MetalMine || buildable == Buildables.CrystalMine || buildable == Buildables.DeuteriumSynthesizer) {
				float currentOneDayProd = 1;
				float nextOneDayProd = 1;
				if (researches == null)
					researches = new() { PlasmaTechnology = 0 };
				if (planet.LFBonuses == null || planet.LFBonuses.Production == null)
					planet.LFBonuses = new() { Production = new() { Metal = 0, Crystal = 0, Deuterium = 0 } };
				switch (buildable) {
					case Buildables.MetalMine:
						currentOneDayProd = CalcMetalProduction(planet.Buildings.MetalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5 * 24;
						nextOneDayProd = CalcMetalProduction(planet.Buildings.MetalMine + 1, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5 * 24;
						break;
					case Buildables.CrystalMine:
						currentOneDayProd = CalcCrystalProduction(planet.Buildings.CrystalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5 * 24;
						nextOneDayProd = CalcCrystalProduction(planet.Buildings.CrystalMine + 1, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5 * 24;
						break;
					case Buildables.DeuteriumSynthesizer:
						currentOneDayProd = CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff) * 24;
						nextOneDayProd = CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer + 1, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff) * 24;
						break;
					default:

						break;
				}
				long cost = CalcPrice(buildable, GetNextLevel(planet, buildable)).ConvertedDeuterium;
				float delta = nextOneDayProd - currentOneDayProd;
				return cost / delta;
			} else
				return float.MaxValue;
		}

		public float CalcNextDaysOfInvestmentReturn(Planet planet, Researches researches = null, int speedFactor = 1, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false) {
			if (researches == null)
				researches = new() { PlasmaTechnology = 0 };
			if (planet.LFBonuses == null || planet.LFBonuses.Production == null)
				planet.LFBonuses = new() { Production = new() { Metal = 0, Crystal = 0, Deuterium = 0 } };
			
			var metalCost = CalcPrice(Buildables.MetalMine, GetNextLevel(planet, Buildables.MetalMine)).ConvertedDeuterium;
			var currentOneDayMetalProd = CalcMetalProduction(planet.Buildings.MetalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5 * 24;
			var nextOneDayMetalProd = CalcMetalProduction(planet.Buildings.MetalMine + 1, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5 * 24;
			float metalDOIR = metalCost / (float) (nextOneDayMetalProd - currentOneDayMetalProd);
			var crystalCost = CalcPrice(Buildables.CrystalMine, GetNextLevel(planet, Buildables.CrystalMine)).ConvertedDeuterium;
			var currentOneDayCrystalProd = CalcCrystalProduction(planet.Buildings.CrystalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5 * 24;
			var nextOneDayCrystalProd = CalcCrystalProduction(planet.Buildings.CrystalMine + 1, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5 * 24;
			float crystalDOIR = crystalCost / (float) (nextOneDayCrystalProd - currentOneDayCrystalProd);
			var deuteriumCost = CalcPrice(Buildables.DeuteriumSynthesizer, GetNextLevel(planet, Buildables.DeuteriumSynthesizer)).ConvertedDeuterium;
			var currentOneDayDeuteriumProd = CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff) * 24;
			var nextOneDayDeuteriumProd = CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer + 1, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff) * 24;
			float deuteriumDOIR = deuteriumCost / (float) (nextOneDayDeuteriumProd - currentOneDayDeuteriumProd);

			return Math.Min(float.IsNaN(deuteriumDOIR) ? float.MaxValue : deuteriumDOIR, Math.Min(float.IsNaN(crystalDOIR) ? float.MaxValue : crystalDOIR, float.IsNaN(metalDOIR) ? float.MaxValue : metalDOIR));
		}

		public float CalcNextPlasmaTechDOIR(List<Planet> planets, Researches researches, int speedFactor = 1, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false) {
			if (researches == null)
				researches = new() { PlasmaTechnology = 0 };

			var nextPlasmaLevel = researches.PlasmaTechnology + 1;
			var nextPlasmaCost = CalcPrice(Buildables.PlasmaTechnology, nextPlasmaLevel).ConvertedDeuterium;

			long currentProd = 0;
			long nextProd = 0;
			foreach (var planet in planets) {
				if (planet.LFBonuses == null || planet.LFBonuses.Production == null)
					planet.LFBonuses = new() { Production = new() { Metal = 0, Crystal = 0, Deuterium = 0 } };
				
				currentProd += (long) Math.Round(CalcMetalProduction(planet.Buildings.MetalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5 * 24, 0);
				currentProd += (long) Math.Round(CalcCrystalProduction(planet.Buildings.CrystalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5 * 24, 0);
				currentProd += CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff) * 24;

				nextProd += (long) Math.Round(CalcMetalProduction(planet.Buildings.MetalMine, planet.Coordinate.Position, speedFactor, ratio, nextPlasmaLevel, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5 * 24, 0);
				nextProd += (long) Math.Round(CalcCrystalProduction(planet.Buildings.CrystalMine, planet.Coordinate.Position, speedFactor, ratio, nextPlasmaLevel, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5 * 24, 0);
				nextProd += CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer, planet.Temperature.Average, speedFactor, ratio, nextPlasmaLevel, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff) * 24;
			}

			float delta = nextProd - currentProd;
			return nextPlasmaCost / delta;
		}

		public float CalcNextAstroDOIR(List<Planet> planets, Researches researches, int speedFactor = 1, float ratio = 1, CharacterClass playerClass = CharacterClass.NoClass, bool hasGeologist = false, bool hasStaff = false) {
			if (researches == null)
				researches = new() { PlasmaTechnology = 0 };

			var nextAstroCost = CalcPrice(Buildables.Astrophysics, researches.Astrophysics + 1).ConvertedDeuterium;
			if (researches.Astrophysics % 2 != 0) {
				nextAstroCost += CalcPrice(Buildables.Astrophysics, researches.Astrophysics + 2).ConvertedDeuterium;
			}
			int averageMetal = (int) Math.Round(planets.Average(p => p.Buildings.MetalMine), 0);
			long metalCost = 0;
			for (int i = 1; i <= averageMetal; i++) {
				metalCost += CalcPrice(Buildables.MetalMine, i).ConvertedDeuterium;
			}
			int averageCrystal = (int) Math.Round(planets.Average(p => p.Buildings.CrystalMine), 0);
			long crystalCost = 0;
			for (int i = 1; i <= averageCrystal; i++) {
				crystalCost += CalcPrice(Buildables.CrystalMine, i).ConvertedDeuterium;
			}
			int averageDeuterium = (int) Math.Round(planets.Average(p => p.Buildings.DeuteriumSynthesizer), 0);
			long deuteriumCost = 0;
			for (int i = 1; i <= averageDeuterium; i++) {
				deuteriumCost += CalcPrice(Buildables.DeuteriumSynthesizer, i).ConvertedDeuterium;
			}
			long totalCost = nextAstroCost + metalCost + crystalCost + deuteriumCost;
			
			long dailyProd = 0;
			foreach (var planet in planets) {
				if (planet.LFBonuses == null || planet.LFBonuses.Production == null)
					planet.LFBonuses = new() { Production = new() { Metal = 0, Crystal = 0, Deuterium = 0 } };
				
				dailyProd += (long) Math.Round(CalcMetalProduction(planet.Buildings.MetalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Metal, playerClass, hasGeologist, hasStaff) / (float) 2.5 * 24, 0);
				dailyProd += (long) Math.Round(CalcCrystalProduction(planet.Buildings.CrystalMine, planet.Coordinate.Position, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Crystal, playerClass, hasGeologist, hasStaff) / (float) 1.5 * 24, 0);
				dailyProd += CalcDeuteriumProduction(planet.Buildings.DeuteriumSynthesizer, planet.Temperature.Average, speedFactor, ratio, researches.PlasmaTechnology, planet.LFBonuses.Production.Deuterium, playerClass, hasGeologist, hasStaff) * 24;
			}
			long nextDailyProd = dailyProd + (long) Math.Round((float) dailyProd / (float) planets.Count, 0);

			float delta = nextDailyProd - dailyProd;
			return totalCost / delta;
		}
	}
}
