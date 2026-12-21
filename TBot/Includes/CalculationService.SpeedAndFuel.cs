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
	// Calculation service: ship and fleet speed, consumption, flight time and fuel.
	public partial class CalculationService {
		public int CalcShipSpeed(Buildables buildable, Researches researches, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			if (lfBonuses == null)
				lfBonuses = new() {
					Ships = new()
				};
			float lfBonus = lfBonuses.GetShipSpeedBonus(buildable);
			return CalcShipSpeed(buildable, researches.CombustionDrive, researches.ImpulseDrive, researches.HyperspaceDrive, lfBonus, playerClass, allyClass);
		}

		public int CalcShipSpeed(Buildables buildable, int combustionDrive, int impulseDrive, int hyperspaceDrive, float lfBonus = 0, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			int baseSpeed;
			int bonus = combustionDrive;
			switch (buildable) {
				case Buildables.SmallCargo:
					baseSpeed = 5000;
					if (impulseDrive >= 5) {
						baseSpeed = 10000;
						bonus = impulseDrive * 2;
					}
					if (playerClass == CharacterClass.Collector)
						bonus += 10;
					if (allyClass == AllianceClass.Trader)
						bonus += 1;
					break;
				case Buildables.LargeCargo:
					baseSpeed = 7500;
					if (playerClass == CharacterClass.Collector)
						bonus += 10;
					if (allyClass == AllianceClass.Trader)
						bonus += 1;
					break;
				case Buildables.LightFighter:
					baseSpeed = 12500;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.HeavyFighter:
					baseSpeed = 10000;
					bonus = impulseDrive * 2;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.Cruiser:
					baseSpeed = 15000;
					bonus = impulseDrive * 2;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.Battleship:
					baseSpeed = 10000;
					bonus = hyperspaceDrive * 3;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.ColonyShip:
					bonus = impulseDrive * 2;
					baseSpeed = 2500;
					break;
				case Buildables.Recycler:
					baseSpeed = 2000;
					if (impulseDrive >= 17) {
						baseSpeed = 4000;
						bonus = impulseDrive * 2;
					}
					if (hyperspaceDrive >= 15) {
						baseSpeed = 6000;
						bonus = hyperspaceDrive * 3;
					}
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.EspionageProbe:
					baseSpeed = 100000000;
					break;
				case Buildables.Bomber:
					baseSpeed = 4000;
					bonus = impulseDrive * 2;
					if (hyperspaceDrive >= 8) {
						baseSpeed = 5000;
						bonus = hyperspaceDrive * 3;
					}
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.Destroyer:
					baseSpeed = 5000;
					bonus = hyperspaceDrive * 3;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.Deathstar:
					baseSpeed = 100;
					bonus = hyperspaceDrive * 3;
					break;
				case Buildables.Battlecruiser:
					baseSpeed = 10000;
					bonus = hyperspaceDrive * 3;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.Reaper:
					baseSpeed = 7000;
					bonus = hyperspaceDrive * 3;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				case Buildables.Pathfinder:
					baseSpeed = 12000;
					bonus = hyperspaceDrive * 3;
					if (playerClass == CharacterClass.General)
						bonus += 10;
					break;
				default:
					return 0;
			}
			var output = ((float) baseSpeed * (lfBonus)) + ((float) baseSpeed * ((float) bonus + 10) / 10);
			return (int) Math.Round(output, MidpointRounding.ToZero);
		}

		public int CalcSlowestSpeed(Ships fleet, Researches researches, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			return CalcSlowestSpeed(fleet, researches.CombustionDrive, researches.ImpulseDrive, researches.HyperspaceDrive, lfBonuses, playerClass, allyClass);
		}

		public int CalcSlowestSpeed(Ships fleet, int combustionDrive, int impulseDrive, int hyperspaceDrive, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			if (lfBonuses == null)
				lfBonuses = new() {
					Ships = new()
				};
			int lowest = int.MaxValue;
			foreach (PropertyInfo prop in fleet.GetType().GetProperties()) {
				long qty = (long) prop.GetValue(fleet, null);

				if (qty == 0)
					continue;
				if (Enum.TryParse<Buildables>(prop.Name, out Buildables buildable)) {
					if (buildable == Buildables.SolarSatellite || buildable == Buildables.Crawler)
						continue;
					float lfBonus = lfBonuses.GetShipSpeedBonus(buildable);
					int speed = CalcShipSpeed(buildable, combustionDrive, impulseDrive, hyperspaceDrive, lfBonus, playerClass, allyClass);
					if (speed < lowest)
						lowest = speed;
				}
			}
			return lowest;
		}

		public int CalcFleetSpeed(Ships fleet, Researches researches, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			return CalcFleetSpeed(fleet, researches.CombustionDrive, researches.ImpulseDrive, researches.HyperspaceDrive, lfBonuses, playerClass, allyClass);
		}

		public int CalcFleetSpeed(Ships fleet, int combustionDrive, int impulseDrive, int hyperspaceDrive, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			if (lfBonuses == null)
				lfBonuses = new() {
					Ships = new()
				};
			int minSpeed = 0;
			foreach (PropertyInfo prop in fleet.GetType().GetProperties()) {
				long qty = (long) prop.GetValue(fleet, null);
				if (qty == 0)
					continue;
				if (Enum.TryParse<Buildables>(prop.Name, out Buildables buildable)) {
					float lfBonus = lfBonuses.GetShipSpeedBonus(buildable);
					int thisSpeed = CalcShipSpeed(buildable, combustionDrive, impulseDrive, hyperspaceDrive, lfBonus, playerClass, allyClass);
					if (thisSpeed < minSpeed)
						minSpeed = thisSpeed;
				}
			}
			return minSpeed;
		}

		public int CalcShipConsumption(Buildables buildable, Researches researches, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass) {
			if (lfBonuses == null)
				lfBonuses = new() {
					Ships = new()
				};
			float lfBonus = lfBonuses.GetShipConsumptionBonus(buildable);
			return CalcShipConsumption(buildable, researches.ImpulseDrive, researches.HyperspaceDrive, serverData.GlobalDeuteriumSaveFactor, lfBonus, playerClass);
		}

		public int CalcShipConsumption(Buildables buildable, int impulseDrive, int hyperspaceDrive, double deuteriumSaveFactor, float lfBonus = 0, CharacterClass playerClass = CharacterClass.NoClass) {
			int baseConsumption;
			switch (buildable) {
				case Buildables.SmallCargo:
					baseConsumption = 10;
					if (impulseDrive >= 5)
						baseConsumption *= 2;
					break;
				case Buildables.LargeCargo:
					baseConsumption = 50;
					break;
				case Buildables.LightFighter:
					baseConsumption = 20;
					break;
				case Buildables.HeavyFighter:
					baseConsumption = 75;
					break;
				case Buildables.Cruiser:
					baseConsumption = 300;
					break;
				case Buildables.Battleship:
					baseConsumption = 500;
					break;
				case Buildables.ColonyShip:
					baseConsumption = 1000;
					break;
				case Buildables.Recycler:
					baseConsumption = 300;
					if (hyperspaceDrive >= 15)
						baseConsumption *= 3;
					else if (impulseDrive >= 17)
						baseConsumption *= 2;
					break;
				case Buildables.EspionageProbe:
					baseConsumption = 1;
					break;
				case Buildables.Bomber:
					baseConsumption = 700;
					break;
				case Buildables.Destroyer:
					baseConsumption = 1000;
					break;
				case Buildables.Deathstar:
					baseConsumption = 1;
					break;
				case Buildables.Battlecruiser:
					baseConsumption = 250;
					break;
				case Buildables.Reaper:
					baseConsumption = 1100;
					break;
				case Buildables.Pathfinder:
					baseConsumption = 300;
					break;
				default:
					return 0;
			}
			double fuelConsumption = (double) deuteriumSaveFactor * (double) baseConsumption * (1 - lfBonus);
			if (playerClass == CharacterClass.General)
				fuelConsumption /= 2;
			fuelConsumption = Math.Round(fuelConsumption);
			if (fuelConsumption < 1) {
				return 1;
			} else {
				return (int) fuelConsumption;
			}
		}

		public long CalcFlightTime(Coordinate origin, Coordinate destination, Ships ships, Missions mission, decimal speed, Researches researches, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			var fleetSpeed = mission switch {
				// The game flies anomaly missions at war speed (measured 2026-11-15: real flights took about 3.4x the peaceful-speed estimate).
				Missions.Attack or Missions.FederalAttack or Missions.Destroy or Missions.Spy or Missions.Harvest or Missions.AnomalyEncounter => serverData.SpeedFleetWar,
				Missions.FederalDefense => serverData.SpeedFleetHolding,
				_ => serverData.SpeedFleetPeaceful,
			};
			return CalcFlightTime(origin, destination, ships, speed, researches.CombustionDrive, researches.ImpulseDrive, researches.HyperspaceDrive, serverData.Galaxies, serverData.Systems, serverData.DonutGalaxy, serverData.DonutSystem, fleetSpeed, lfBonuses, playerClass, allyClass);
		}

		public long CalcFlightTime(Coordinate origin, Coordinate destination, Ships ships, decimal speed, int combustionDrive, int impulseDrive, int hyperspaceDrive, int numberOfGalaxies, int numberOfSystems, bool donutGalaxies, bool donutSystems, int fleetSpeed, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			int slowestShipSpeed = CalcSlowestSpeed(ships, combustionDrive, impulseDrive, hyperspaceDrive, lfBonuses, playerClass, allyClass);
			int distance = CalcDistance(origin, destination, numberOfGalaxies, numberOfSystems, donutGalaxies, donutSystems);
			double s = (double) speed;
			double v = (double) slowestShipSpeed;
			double a = (double) fleetSpeed;
			double d = (double) distance;
			long output = (long) Math.Round((((double) 35000 / s) * Math.Sqrt(d * (double) 10 / v) + (double) 10) / a);
			return output;
		}

		public long CalcFuelConsumption(Coordinate origin, Coordinate destination, Ships ships, Missions mission, long flightTime, Researches researches, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			var fleetSpeed = mission switch {
				Missions.Attack or Missions.FederalAttack or Missions.Destroy or Missions.Harvest or Missions.Spy or Missions.AnomalyEncounter => serverData.SpeedFleetWar,
				Missions.FederalDefense => serverData.SpeedFleetHolding,
				_ => serverData.SpeedFleetPeaceful,
			};
			return CalcFuelConsumption(origin, destination, ships, flightTime, researches.CombustionDrive, researches.ImpulseDrive, researches.HyperspaceDrive, serverData.Galaxies, serverData.Systems, serverData.DonutGalaxy, serverData.DonutSystem, fleetSpeed, serverData.GlobalDeuteriumSaveFactor, lfBonuses, playerClass, allyClass);
		}

		public long CalcFuelConsumption(Coordinate origin, Coordinate destination, Ships ships, long flightTime, int combustionDrive, int impulseDrive, int hyperspaceDrive, int numberOfGalaxies, int numberOfSystems, bool donutGalaxies, bool donutSystems, int fleetSpeed, float deuteriumSaveFactor, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			if (lfBonuses == null)
				lfBonuses = new() {
					Ships = new()
				};
			int distance = CalcDistance(origin, destination, numberOfGalaxies, numberOfSystems, donutGalaxies, donutSystems);
			double tempFuel = (double) 0;
			foreach (PropertyInfo prop in ships.GetType().GetProperties()) {
				long qty = (long) prop.GetValue(ships, null);
				if (qty == 0)
					continue;
				if (Enum.TryParse<Buildables>(prop.Name, out Buildables buildable)) {
					float lfSpeedBonus = lfBonuses.GetShipSpeedBonus(buildable);
					float lfConsBonus = lfBonuses.GetShipConsumptionBonus(buildable);
					double tempSpeed = 35000 / (((double) flightTime * (double) fleetSpeed) - (double) 10) * (double) Math.Sqrt((double) distance * (double) 10 / (double) CalcShipSpeed(buildable, combustionDrive, impulseDrive, hyperspaceDrive, lfSpeedBonus, playerClass, allyClass));
					int shipConsumption = CalcShipConsumption(buildable, impulseDrive, hyperspaceDrive, deuteriumSaveFactor, lfConsBonus, playerClass);
					double thisFuel = ((double) shipConsumption * (double) qty * (double) distance) / (double) 35000 * Math.Pow(((double) tempSpeed / (double) 10) + (double) 1, 2);
					tempFuel += thisFuel;
				}
			}
			long output = (long) (1 + Math.Round(tempFuel));
			return output;
		}
		
		public FleetPrediction CalcFleetPrediction(Coordinate origin, Coordinate destination, Ships ships, Missions mission, decimal speed, Researches researches, ServerData serverData, LFBonuses lfBonuses = null, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			long time = CalcFlightTime(origin, destination, ships, mission, speed, researches, serverData, lfBonuses, playerClass, allyClass);
			long fuel = CalcFuelConsumption(origin, destination, ships, mission, time, researches, serverData, lfBonuses, playerClass, allyClass);
			return new() {
				Fuel = fuel,
				Time = time
			};
		}

		public FleetPrediction CalcFleetPrediction(Celestial origin, Coordinate destination, Ships ships, Missions mission, decimal speed, Researches researches, ServerData serverData, CharacterClass playerClass = CharacterClass.NoClass, AllianceClass allyClass = AllianceClass.NoClass) {
			return CalcFleetPrediction(origin.Coordinate, destination, ships, mission, speed, researches, serverData, origin.LFBonuses, playerClass, allyClass);
		}

		public List<decimal> GetValidSpeedsForClass(CharacterClass playerClass) {
			var speeds = new List<decimal>();
			/* TODO: fix general speeds
			if (playerClass == CharacterClass.General*) {
				speeds.Add(Speeds.HundredPercent);
				speeds.Add(Speeds.NinetyfivePercent);
				speeds.Add(Speeds.NinetyPercent);
				speeds.Add(Speeds.EightyfivePercent);
				speeds.Add(Speeds.EightyPercent);
				speeds.Add(Speeds.SeventyfivePercent);
				speeds.Add(Speeds.SeventyPercent);
				speeds.Add(Speeds.SixtyfivePercent);
				speeds.Add(Speeds.SixtyPercent);
				speeds.Add(Speeds.FiftyfivePercent);
				speeds.Add(Speeds.FiftyPercent);
				speeds.Add(Speeds.FourtyfivePercent);
				speeds.Add(Speeds.FourtyPercent);
				speeds.Add(Speeds.ThirtyfivePercent);
				speeds.Add(Speeds.ThirtyPercent);
				speeds.Add(Speeds.TwentyfivePercent);
				speeds.Add(Speeds.TwentyPercent);
				speeds.Add(Speeds.FifteenPercent);
				speeds.Add(Speeds.TenPercent);
				speeds.Add(Speeds.FivePercent);
			} else {
				speeds.Add(Speeds.HundredPercent);
				speeds.Add(Speeds.NinetyPercent);
				speeds.Add(Speeds.EightyPercent);
				speeds.Add(Speeds.SeventyPercent);
				speeds.Add(Speeds.SixtyPercent);
				speeds.Add(Speeds.FiftyPercent);
				speeds.Add(Speeds.FourtyPercent);
				speeds.Add(Speeds.ThirtyPercent);
				speeds.Add(Speeds.TwentyPercent);
				speeds.Add(Speeds.TenPercent);
			}
			*/
			speeds.Add(Speeds.HundredPercent);
			speeds.Add(Speeds.NinetyPercent);
			speeds.Add(Speeds.EightyPercent);
			speeds.Add(Speeds.SeventyPercent);
			speeds.Add(Speeds.SixtyPercent);
			speeds.Add(Speeds.FiftyPercent);
			speeds.Add(Speeds.FourtyPercent);
			speeds.Add(Speeds.ThirtyPercent);
			speeds.Add(Speeds.TwentyPercent);
			speeds.Add(Speeds.TenPercent);
			return speeds;
		}
	}
}
