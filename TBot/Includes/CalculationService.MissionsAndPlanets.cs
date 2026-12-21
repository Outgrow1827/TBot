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
	// Fleet queries, planets and slot calculations part of CalculationService; moved out without changing the logic.
	public partial class CalculationService {
		public bool IsThereTransportTowardsCelestial(Celestial celestial, List<Fleet> fleets) {
			var transports = fleets
				.Where(f => f.Mission == Missions.Transport)
				.Where(f => f.Resources.TotalResources > 0)
				.Where(f => f.ReturnFlight == false)
				.Where(f => f.Destination.Galaxy == celestial.Coordinate.Galaxy)
				.Where(f => f.Destination.System == celestial.Coordinate.System)
				.Where(f => f.Destination.Position == celestial.Coordinate.Position)
				.Where(f => f.Destination.Type == celestial.Coordinate.Type)
				.Count();
			if (transports > 0)
				return true;
			else
				return false;
		}

		public bool AreThereIncomingResources(Celestial celestial, List<Fleet> fleets) {
			return fleets
				.Where(f => f.Mission == Missions.Transport)
				.Where(f => f.Resources.TotalResources > 0)
				.Where(f => f.ReturnFlight == false)
				.Where(f => f.Destination.IsSame(celestial.Coordinate))
				.Any();
		}

		public List<Fleet> GetIncomingFleets(Celestial celestial, List<Fleet> fleets) {
			List<Fleet> incomingFleets = new();
			incomingFleets.AddRange(fleets
				.Where(f => f.Destination.IsSame(celestial.Coordinate))
				.Where(f => (f.Mission == Missions.Transport || f.Mission == Missions.Deploy) && !f.ReturnFlight)
				.ToList());
			incomingFleets.AddRange(fleets
				.Where(f => f.Origin.IsSame(celestial.Coordinate))
				.Where(f => f.ReturnFlight == true)
				.ToList());
			return incomingFleets
				.OrderBy(f => (f.Mission == Missions.Transport || f.Mission == Missions.Deploy) && !f.ReturnFlight ? f.ArriveIn : f.BackIn)
				.ToList();
		}

		public List<Fleet> GetIncomingFleetsWithResources(Celestial celestial, List<Fleet> fleets) {
			List<Fleet> incomingFleets = GetIncomingFleets(celestial, fleets);
			incomingFleets = incomingFleets
				.Where(f => f.Resources.TotalResources > 0)
				.ToList();
			return incomingFleets;
		}

		public Fleet GetFirstReturningExpedition(Coordinate coord, List<Fleet> fleets) {
			var celestialExpos = fleets
				.Where(f => f.Origin.IsSame(coord))
				.Where(f => f.Mission == Missions.Expedition);
			if (celestialExpos.Any()) {
				return celestialExpos
					.OrderBy(fleet => fleet.BackIn).First();
			} else
				return null;
		}

		public List<Fleet> GetMissionsInProgress(Missions mission, List<Fleet> fleets) {
			var inProgress = (fleets ?? new List<Fleet>()).Where(f => f.Mission == mission);
			if (inProgress.Any()) {
				return inProgress.ToList();
			} else
				return new List<Fleet>();
		}

		public List<Fleet> GetMissionsInProgress(Coordinate origin, Missions mission, List<Fleet> fleets) {
			var inProgress = (fleets ?? new List<Fleet>())
				.Where(f => f.Origin.IsSame(origin))
				.Where(f => f.Mission == mission);
			if (inProgress.Any()) {
				return inProgress.ToList();
			} else
				return new List<Fleet>();
		}

		public Fleet GetFirstReturningEspionage(List<Fleet> fleets) {
			var celestialEspionages = GetMissionsInProgress(Missions.Spy, fleets);
			if (celestialEspionages.Count > 0) {
				return celestialEspionages
					.OrderBy(fleet => fleet.BackIn).First();
			} else
				return null;
		}

		public Fleet GetLastReturningEspionage(List<Fleet> fleets) {
			var celestialEspionages = GetMissionsInProgress(Missions.Spy, fleets);
			if (celestialEspionages.Count > 0) {
				return celestialEspionages
					.OrderBy(fleet => fleet.BackIn).Last();
			} else
				return null;
		}

		public Fleet GetFirstReturningEspionage(Coordinate origin, List<Fleet> fleets) {
			var celestialEspionages = GetMissionsInProgress(origin, Missions.Spy, fleets);
			if (celestialEspionages != null) {
				return celestialEspionages
					.OrderBy(fleet => fleet.BackIn).First();
			} else
				return null;
		}

		public List<Celestial> ParseCelestialsList(dynamic source, List<Celestial> currentCelestials) {
			List<Celestial> output = new();
			try {
				foreach (var celestialToParse in source) {
					Coordinate parsedCoords = new(
						(int) celestialToParse.Galaxy,
						(int) celestialToParse.System,
						(int) celestialToParse.Position,
						Enum.Parse<Celestials>(celestialToParse.Type.ToString())
					);

					Celestial parsedCelestial = currentCelestials
						.SingleOrDefault(cel => cel.HasCoords(parsedCoords)) ?? new Celestial() { ID = 0 };

					if (parsedCelestial.ID != 0)
						output.Add(parsedCelestial);
				}
			} catch {
				throw;
			}

			return output;
		}

		public int CalcMaxExpeditions(Researches researches, CharacterClass playerClass, Staff staff) {
			return CalcMaxExpeditions(researches.Astrophysics, playerClass == CharacterClass.Discoverer, staff.Geologist);
		}
		public int CalcMaxExpeditions(int astrophysics, bool isDiscoverer, bool hasAdmiral) {
			int slots = (int) Math.Round(Math.Sqrt(astrophysics), 0, MidpointRounding.ToZero);
			if (isDiscoverer)
				slots += 2;
			if (hasAdmiral)
				slots += 1;
			return slots;
		}

		public int CalcMaxPlanets(int astrophysics) {
			return (int) Math.Round((float) ((astrophysics + 3) / 2), 0, MidpointRounding.ToZero);
		}

		public int CalcMaxPlanets(Researches researches) {
			return researches == null ? 1 : CalcMaxPlanets(researches.Astrophysics);
		}

		public bool IsAstrophysicsPositionValid(int pos, int astrophysics) => astrophysics switch {
			8 => pos >= 1 && pos <= 15,
			7 or 6 => pos >= 2 && pos <= 14,
			5 or 4 => pos >= 3 && pos <= 13,
			3 or 2 or 1 => pos >= 4 && pos <= 12,
			// Astrophysics 0 means no colonizable position at all - practically unreachable through
			// the normal early-game flow (ColonizeWorker's CalcMaxPlanets(0)==1 already blocks a
			// fresh 1-planet account from reaching this check), but a gift/event planet could leave
			// currentPlanets > 1 while Astrophysics is still 0, and treating every position as valid
			// in that edge case (the old default) was never actually correct in-game.
			_ when astrophysics <= 0 => false,
			_ => pos >= 1 && pos <= 15
		};

		public int CalcMaxCrawlers(Planet planet, CharacterClass userClass, bool hasGeologist) {
			if (userClass == CharacterClass.Collector && hasGeologist) {
				return (int) Math.Round(8.8 * (planet.Buildings.MetalMine + planet.Buildings.CrystalMine + planet.Buildings.DeuteriumSynthesizer));
			}
			return 8 * (planet.Buildings.MetalMine + planet.Buildings.CrystalMine + planet.Buildings.DeuteriumSynthesizer);
		}

		public int CalcOptimalCrawlers(Planet planet, CharacterClass userClass, Staff staff, Researches researches, ServerData serverData) {
			int maxCrawlers = CalcMaxCrawlers(planet, userClass, staff.Geologist);
			if (planet.Ships.Crawler >= maxCrawlers) {
				return 0;
			}

			var dic = new Dictionary<int, float>();
			for (int i = (int) planet.Ships.Crawler; i <= maxCrawlers; i++) {
				long currentProd = CalcPlanetHourlyProduction(planet, serverData.Speed, 1, researches, userClass, staff.Geologist, staff.IsFull, (int) planet.Ships.Crawler, 1.5F).ConvertedDeuterium * 24;
				long nextProd = CalcPlanetHourlyProduction(planet, serverData.Speed, 1, researches, userClass, staff.Geologist, staff.IsFull, i, 1.5F).ConvertedDeuterium * 24;
				if (nextProd > currentProd) {
					long cost = CalcPrice(Buildables.Crawler, i - (int) planet.Ships.Crawler).ConvertedDeuterium;
					dic.Add(i, (float) cost / (float) (nextProd - currentProd));
				}
			}
			var nextDOIR = CalcNextDaysOfInvestmentReturn(planet, researches, serverData.Speed, 1, userClass, staff.Geologist, staff.IsFull);
			var dic2 = dic.Where(e => e.Value <= nextDOIR);
			if (dic2.Count() == 0) {
				return 0;
			}

			return dic2.OrderBy(e => e.Value).FirstOrDefault().Key - (int) planet.Ships.Crawler;
		}

		public bool ShouldAbandon(Planet celestial, int maxCases, int Temperature, Fields fieldsSettings, Temperature temperaturesSettings) {
			if (maxCases < fieldsSettings.Total || (Temperature < temperaturesSettings.Min || Temperature > temperaturesSettings.Max)) {
				return true;
			}
			return false;
		}
		
		public int CountPlanetsInRange(List<Planet> planets, int galaxy, int minSystem = 1, int maxSystem = 499, int minPosition = 1, int maxPositions = 15, int minSlots = 1, int minTemperature = -130, int maxTemperature = 260) {
			return planets
				.Where(planet => planet.Coordinate.Type == Celestials.Planet)
				.Where(planet => planet.Coordinate.Galaxy == galaxy)
				.Where(planet => planet.Coordinate.System >= minSystem && planet.Coordinate.System <= maxSystem)
				.Where(planet => planet.Coordinate.Position >= minPosition && planet.Coordinate.Position <= maxPositions)
				.Where(planet => planet.Fields.Total >= minSlots)
				.Where(planet => planet.Temperature.Max >= minTemperature && planet.Temperature.Max <= maxTemperature)
				.Count();
		}

		public int CountPlanetsInRange(List<Celestial> planets, int galaxy, int minSystem = 1, int maxSystem = 499, int minPosition = 1, int maxPositions = 15, int minSlots = 1, int minTemperature = -130, int maxTemperature = 260) {
			return planets
				.Where(planet => planet is Planet)
				.Where(planet => planet.Coordinate.Type == Celestials.Planet)
				.Where(planet => planet.Coordinate.Galaxy == galaxy)
				.Where(planet => planet.Coordinate.System >= minSystem && planet.Coordinate.System <= maxSystem)
				.Where(planet => planet.Coordinate.Position >= minPosition && planet.Coordinate.Position <= maxPositions)
				.Where(planet => planet.Fields.Total >= minSlots)
				.Where(planet => (planet as Planet).Temperature.Max >= minTemperature && (planet as Planet).Temperature.Max <= maxTemperature)
				.Count();
		}

		// The account's original planet always has the lowest ID (OGame assigns IDs in colonization
		// order) - using that instead of the configured Defender.Home coordinate means this can't
		// silently stop protecting the main planet just because that setting was never filled in or
		// went stale after switching capitals. Single source of truth: ColonizeWorker and
		// AutoMineCelestialWorker both need this to never treat the home planet as an abandon/skip
		// candidate, and used to compute it independently until that duplication let the home-planet
		// protection apply in one of them but not the other.
		public int GetHomePlanetId(List<Celestial> celestials) {
			return celestials
				.Where(c => c is Planet)
				.Select(c => c.ID)
				.DefaultIfEmpty(0)
				.Min();
		}

		public bool	IsThereMoonHere(List<Celestial> planets, Celestial celestial) {
			Celestial moon = planets.SingleOrDefault(
				c => c.HasCoords(new(
					(int) celestial.Coordinate.Galaxy,
					(int) celestial.Coordinate.System,
					(int) celestial.Coordinate.Position,
					Celestials.Moon
				)
			)) ?? new() { ID = 0 };
				/*.Where(c => c.Coordinate.Galaxy == (int) celestial.Coordinate.Galaxy)
				.Where(c => c.Coordinate.System == (int) celestial.Coordinate.System)
				.Where(c => c.Coordinate.Position == (int) celestial.Coordinate.Position)
				.Where(c => c.Coordinate.Type == Celestials.Moon)
				.SingleOrDefault() ?? new() { ID = 0 };*/

			return moon.ID == 0 ? false: true;
		}

		public int CalcSlotsPriority(Feature feature, List<RankSlotsPriority> rankSlotsPriority, Slots slots, List<Fleet> fleets, int slotsToLeaveFree = 0) {
			LogSender logsender;
			switch (feature) {
				case Feature.BrainAutoMine: logsender = LogSender.AutoMine; break;
				case Feature.BrainAutoResearch: logsender = LogSender.AutoResearch; break;
				case Feature.BrainLifeformAutoMine: logsender = LogSender.LifeformsAutoMine; break;
				case Feature.BrainLifeformAutoResearch: logsender = LogSender.LifeformsAutoResearch; break;
				case Feature.Expeditions: logsender = LogSender.Expeditions; break;
				case Feature.AutoFarm: logsender = LogSender.AutoFarm; break;
				case Feature.Colonize: logsender = LogSender.Colonize; break;
				case Feature.AutoDiscovery: logsender = LogSender.AutoDiscovery; break;
				case Feature.Harvest: logsender = LogSender.Harvest; break;
				default: logsender = LogSender.FleetScheduler; break;
			}
			RankSlotsPriority actualFeature = rankSlotsPriority.Single(f => f.Feature == feature);
			int slotsAvailable = 0;
			int reservedSlots = 0;
			int usedSlots = 0;
			int otherSlots = fleets.Count(fleet =>
				fleet.Mission != Missions.Transport &&
				fleet.Mission != Missions.Expedition &&
				fleet.Mission != Missions.Spy &&
				fleet.Mission != Missions.Attack &&
				fleet.Mission != Missions.Colonize &&
				fleet.Mission != Missions.Discovery &&
				fleet.Mission != Missions.Harvest);
				
			if (actualFeature.MaxSlots - actualFeature.SlotsUsed <= 0) {
				_logger.WriteLog(LogLevel.Information, logsender, $"All slots for feature {feature} are already used ({actualFeature.SlotsUsed}/{actualFeature.MaxSlots}).");
				return 0;
			}

			if (actualFeature.Rank > 0) {
				reservedSlots = rankSlotsPriority.Where(fp => fp.Active)
														.Where(fp => fp.Rank > 0)
														.Where(fp => fp.Rank < actualFeature.Rank)
														.Sum(fp => fp.MaxSlots);
				usedSlots = rankSlotsPriority.Where(fp => fp.Active)
														.Where(fp => fp.Rank > actualFeature.Rank)
														.Sum(fp => fp.SlotsUsed);
				otherSlots += rankSlotsPriority.Where(fp => !fp.Active)
														.Sum(fp => fp.SlotsUsed);
				slotsAvailable = slots.Total - slotsToLeaveFree - reservedSlots - usedSlots - otherSlots < 0 ? 0 : slots.Total - slotsToLeaveFree - reservedSlots - usedSlots - otherSlots;
				// AutoDiscovery only fills slots nobody is using, so it does not leave the maximum of the other features reserved for them.
				if (feature == Feature.AutoDiscovery)
					slotsAvailable = Math.Max(0, slots.Free - slotsToLeaveFree);
			} else {
				slotsAvailable = slots.Free - slotsToLeaveFree < 0 ? 0 : slots.Free - slotsToLeaveFree;
			}
			if (slotsAvailable <= 0) {
				_logger.WriteLog(LogLevel.Information, logsender, $"No slots available for feature {feature}. Slots available: {slotsAvailable}.");
				return 0;
			} else {
				if (actualFeature.Rank > 0) {
					_logger.WriteLog(LogLevel.Information, logsender, $"Slots Total: {slots.Total}, Reserved: {reservedSlots + slotsToLeaveFree}, Other: {usedSlots + otherSlots}. Available: {slotsAvailable}.");
					if (slotsAvailable < actualFeature.MaxSlots) {
						_logger.WriteLog(LogLevel.Information, logsender, $"Less slots available ({slotsAvailable}) than maximum usable slots ({actualFeature.MaxSlots}). Stepping down to usable slots.");
						actualFeature.MaxSlots = slotsAvailable;
					}
					slotsAvailable = Math.Min(slotsAvailable, actualFeature.MaxSlots - actualFeature.SlotsUsed);
					_logger.WriteLog(LogLevel.Information, logsender, $"{feature} will use {slotsAvailable} slots ({actualFeature.SlotsUsed}/{actualFeature.MaxSlots} already used).");
				} else {
					_logger.WriteLog(LogLevel.Information, logsender, $"{feature} has no rank and can use all available slots: {slotsAvailable}.");
				}
			}

			return slotsAvailable;
		}

		public List<Dictionary<Celestial, Resources>> CalcMultipleOrigin(Celestial celestialToBuild, List<Celestial> allCelestials, Resources missingResources, TransportSettings transportSettings, List<Fleet> fleets, UserData userData) {
			if (missingResources.TotalResources < transportSettings.MultipleOrigin.MinimumResourcesToSend) {
				_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Skipping transport: missing resources {missingResources.TransportableResources} is less than minimum {transportSettings.MultipleOrigin.MinimumResourcesToSend}");
				return new();
			}
			List<Dictionary<Celestial, Resources>> result = new();
			bool roundRes = transportSettings.RoundResources;
			List<Celestial> closestCelestials = transportSettings.MultipleOrigin.OnlyFromMoons ?
				allCelestials
					.Where(planet => !transportSettings.MultipleOrigin.Exclude.Has(planet))
					.Where(planet => planet.Resources != null && planet.Resources.TotalResources > 0)
					.Where(planet => planet.Coordinate.Type == Celestials.Moon)
					.OrderByDescending(planet => planet.Coordinate.Type == Celestials.Moon)
					.ToList():
				allCelestials
					.Where(c => !transportSettings.MultipleOrigin.Exclude.Has(c))
					.Where(c => c.Resources != null && c.Resources.TotalResources > 0)
					.ToList();

			Resources TotalResources = closestCelestials.Aggregate(new Resources(), (total, celestial) => total.Sum(celestial.Resources.Difference(new Resources(0, 0, transportSettings.DeutToLeaveFor(celestial)))) );
			if (!TotalResources.IsEnoughFor(missingResources)) {
				// missingResources may cover several future levels worth of a StockpileForRoundTrip
				// window, which can exceed what the whole account can gather. Rather than send nothing,
				// cap the request to what's actually available across all celestials - as long as that
				// still clears the configured minimum, it's still real progress.
				if (TotalResources.TotalResources >= transportSettings.MultipleOrigin.MinimumResourcesToSend) {
					_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Not enough resources available on all celestials for the full stockpile window: Needed: {missingResources.TransportableResources} - Available: {TotalResources.TransportableResources}. Sending what's available instead.");
					missingResources = new Resources(
						Math.Min(missingResources.Metal, TotalResources.Metal),
						Math.Min(missingResources.Crystal, TotalResources.Crystal),
						Math.Min(missingResources.Deuterium, TotalResources.Deuterium)
					);
				} else {
					_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Not enough resources available on all celestials: Needed: {missingResources.TransportableResources} - Available: {TotalResources.TransportableResources}");
					return new();
				}
			} else {
				_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Enough resources available on all celestials: Needed: {missingResources.TransportableResources} - Available: {TotalResources.TransportableResources}");
			}

			closestCelestials = transportSettings.MultipleOrigin.PriorityToProximityOverQuantity ?
				closestCelestials.OrderBy(c => CalcDistance(c.Coordinate, celestialToBuild.Coordinate, userData.serverData)).ToList() :
				closestCelestials.OrderByDescending(c => c.Resources.TotalResources).ToList();

			Celestial destination = celestialToBuild;
			if ((bool) transportSettings.SendToTheMoonIfPossible && celestialToBuild.Coordinate.Type == Celestials.Planet && IsThereMoonHere(allCelestials, celestialToBuild) && (!celestialToBuild.Ships.IsEmpty() || celestialToBuild.Resources.TotalResources > 0)) {
				destination = allCelestials.Unique()
					.Single(c => c.HasCoords(new(
							(int) celestialToBuild.Coordinate.Galaxy,
							(int) celestialToBuild.Coordinate.System,
							(int) celestialToBuild.Coordinate.Position,
							Celestials.Moon
						)
					));
				var destinationResources = roundRes ? destination.Resources.Round(transportSettings.RoundTo) : destination.Resources;
				if (destinationResources.IsEnoughFor(missingResources)) {
					// Combined cargo-capable capacity at the destination, not just the configured
					// CargoType - same fix as the multi-origin loop below.
					var cargoShipsAtDestination = new Ships();
					foreach (var cargoType in CargoCapableShipTypes)
						cargoShipsAtDestination.Add(cargoType, destination.Ships.GetAmount(cargoType));
					var destinationCargoCapacity = CalcFleetCapacity(cargoShipsAtDestination, userData.serverData, userData.researches.HyperspaceTechnology, destination.LFBonuses, userData.userInfo.Class, userData.serverData.ProbeCargo);
					if (destinationCargoCapacity >= missingResources.TotalResources) {
						result.Add(new Dictionary<Celestial, Resources> { { destination, missingResources } } );
						return result;
					} else if (transportSettings.DoMultipleTransportIsNotEnoughShipButSamePosition) {
						result.Add(new Dictionary<Celestial, Resources> { { destination, CalcMaxTransportableResources(destination.Ships, missingResources, userData.researches.HyperspaceTechnology, userData.serverData, destination.LFBonuses, userData.userInfo.Class, 0, userData.serverData.ProbeCargo) } } );
						return result;
					} else {
						_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Enough Resources on {destination.ToString()}, but not enough transporters and \"DoMultipleTransportIsNotEnoughShipButSamePosition\" is false.");
						return new();
					}
				} else {
					missingResources = missingResources.Difference(destinationResources);
				}
			} else {
				destination = celestialToBuild;
			}
			closestCelestials = closestCelestials.Where(c => !c.Coordinate.IsSame(destination.Coordinate))
				.Where(c => !IsThereTransportTowardsCelestial(c, fleets))
				.ToList();
			if (closestCelestials.Count() == 0) {
				_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Skipping transport: no celestial available");
				return new();
			}
			if (IsThereTransportTowardsCelestial(destination, fleets)) {
				_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Skipping transport: there is already a transport incoming in {destination.ToString()}");
				return new();
			}
			var sourceById = closestCelestials
				.GroupBy(celestial => celestial.ID)
				.ToDictionary(group => group.Key, group => group.First());
			var shipmentSources = sourceById.Values
				.Where(celestial => celestial.Resources.TotalResources >= transportSettings.MultipleOrigin.MinimumResourcesToSend)
				.Select(celestial => {
					var available = celestial.Resources.Difference(new Resources(0, 0, transportSettings.DeutToLeaveFor(celestial)));
					// Combines every cargo-capable ship type present at this origin (LargeCargo/
					// SmallCargo/Pathfinder), not just the single configured CargoType - an origin
					// with plenty of resources but holding a different ship type used to look like
					// it had almost no capacity, forcing an unnecessary split across many origins.
					var ships = new Ships();
					foreach (var cargoType in CargoCapableShipTypes)
						ships.Add(cargoType, celestial.Ships.GetAmount(cargoType));
					// This leg's own fuel cost also has to come out of this origin's deuterium, on top
					// of the DeutToLeave reserve already subtracted into `available` above - otherwise
					// the planner can report a plan "complete" using per-origin capacities that look
					// fine on paper, while the real per-leg SendFleet call (fuel-aware since this
					// session) silently ships less than promised once it shrinks to cover its own fuel.
					var fuelPrediction = CalcFleetPrediction(celestial.Coordinate, destination.Coordinate, ships, Missions.Transport, Speeds.HundredPercent, userData.researches, userData.serverData, celestial.LFBonuses, userData.userInfo.Class, userData.allianceClass);
					available.Deuterium = Math.Max(0, available.Deuterium - fuelPrediction.Fuel);
					// The planner gets the origin's real stock plus the fleet capacity as two separate
					// numbers, and picks the metal/crystal/deut mix itself (CalculateTake caps it by
					// capacity). It used to get CalcMaxTransportableResources' result instead, which fills
					// the hold deuterium-first: an origin holding more deut than its cargo can carry
					// looked like it offered ONLY deuterium, so a demand for metal/crystal could never be
					// met - real case 2026-10-18, 616 LargeCargo + 4.9 billion metal on the homeworld and
					// every cycle "Not enough resources transportable ... within the 2 slot(s)".
					var capacity = Math.Min(
						CalcFleetCapacity(ships, userData.serverData, userData.researches.HyperspaceTechnology, celestial.LFBonuses, userData.userInfo.Class, userData.serverData.ProbeCargo),
						available.TotalResources);
					var distance = CalcDistance(celestial.Coordinate, destination.Coordinate, userData.serverData);
					var selectionScore = transportSettings.MultipleOrigin.PriorityToProximityOverQuantity ? distance : -capacity;
					return new ResourceSource(celestial.ID, available, capacity, distance, selectionScore);
				})
				.Where(source => source.Available.TotalResources > 0)
				.ToList();

			// The planner used to be called with no shipment-count cap at all, so it happily built
			// a plan needing as many origins as it took to cover the demand (e.g. 8, picked by
			// whatever ordering MultipleOrigin.PriorityToProximityOverQuantity selected) - only
			// for the caller to discover AFTERWARD that the worker's actual slot budget (shared
			// across up to 4 Brain sub-workers, see BrainTransportCoordinator) was far smaller,
			// and discard the entire plan every single cycle forever ("Not enough slots... 8/2",
			// "Delaying..."), never retrying with a plan that could actually fit. Real report:
			// a player's transport never went out despite having enough total resources, because
			// distance-first ordering kept picking many small/medium contributors before reaching
			// the one large one that alone (or with 1-2 others) would have fit the slot budget.
			// Capping maxShipments here makes an infeasible-within-budget attempt fail fast and
			// cleanly instead of being silently thrown away post-hoc; falling back to a
			// quantity-first (biggest contributors first) attempt gives a real chance of fitting
			// within the budget when the user's preferred proximity-first ordering can't.
			int? slotBudget = transportSettings.MaxSlots > 0 ? (int) transportSettings.MaxSlots : null;
			var demand = new[] { new ResourceDemand(destination.ID, roundRes ? missingResources.Round(transportSettings.RoundTo) : missingResources) };
			var shipmentPlan = ResourceShipmentPlanner.Plan(
				demand,
				shipmentSources,
				maxShipments: slotBudget ?? int.MaxValue,
				minimumShipmentResources: transportSettings.MultipleOrigin.MinimumResourcesToSend);
			if (!shipmentPlan.IsComplete && slotBudget.HasValue && transportSettings.MultipleOrigin.PriorityToProximityOverQuantity) {
				var byQuantitySources = shipmentSources
					.Select(source => new ResourceSource(source.OriginId, source.Available, source.Capacity, source.Distance, -source.Capacity))
					.ToList();
				var fallbackPlan = ResourceShipmentPlanner.Plan(
					demand,
					byQuantitySources,
					maxShipments: slotBudget.Value,
					minimumShipmentResources: transportSettings.MultipleOrigin.MinimumResourcesToSend);
				if (fallbackPlan.IsComplete) {
					_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Proximity-first plan needed more than the {slotBudget.Value} available slot(s); a quantity-first plan fits instead.");
					shipmentPlan = fallbackPlan;
				}
			}
			if (!shipmentPlan.IsComplete) {
				_logger.WriteLog(LogLevel.Information, LogSender.Brain, $"Not enough resources transportable for {destination.ToString()} within the {slotBudget?.ToString() ?? "available"} slot(s).");
				return new();
			}

			foreach (var shipment in shipmentPlan.Shipments) {
				var origin = sourceById[shipment.OriginId];
				_logger.WriteLog(LogLevel.Information, LogSender.Tbot, $"Planned shipment from: {origin.Coordinate.ToString()} to {destination.Coordinate.ToString()} - Resources: {shipment.Amount.TransportableResources}");
				result.Add(new Dictionary<Celestial, Resources> { { origin, shipment.Amount } });
			}
			_logger.WriteLog(LogLevel.Information, LogSender.Tbot, $"{result.Count()} transports will be send to {destination.ToString()}");
			return result;

		}
	}
}
