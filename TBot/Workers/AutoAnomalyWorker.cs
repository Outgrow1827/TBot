using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Tbot.Common.Settings;
using Tbot.Helpers;
using Tbot.Includes;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Model;
using TBot.Ogame.Infrastructure;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Workers {
	// First stage: collects finished rewards, activates scanned anomalies that pass the Missions filter and, for warship
	// missions, only plans (logs) the fleet the simulator would send. It scans for new anomalies when Lithium allows it
	// (Scan.MinLithiumToStart), and it spends Lithium for real. It sends large cargo ships to delivery missions; it never sends a combat fleet.
	public class AutoAnomalyWorker : WorkerBase {
		private readonly IOgameService _ogameService;
		private readonly IFleetScheduler _fleetScheduler;
		private readonly ICalculationService _calculationService;
		private readonly ITBotOgamedBridge _tbotOgameBridge;
		// Delivery missions that already got their cargo fleet in this run; forgotten once the mission is gone.
		private readonly HashSet<long> _deliveriesSent = new();
		// Per type (PvP or not) and galaxy: the lowest level whose wave no planet could beat, and the warships at home then.
		// Galaxy is part of the key so a level beaten-or-not in one galaxy does not block anomalies in another. Kept in memory only.
		private readonly Dictionary<(bool IsPvp, int Galaxy), (long Level, long Ships)> _unbeatable = new();
		private long _combatShipCount;
		// Set when a fleet could not leave for lack of a free fleet slot; the next check then comes sooner.
		private bool _noFleetSlot;

		public AutoAnomalyWorker(ITBotMain parentInstance, IOgameService ogameService, IFleetScheduler fleetScheduler, ICalculationService calculationService, ITBotOgamedBridge tbotOgameBridge) :
			base(parentInstance) {
			_ogameService = ogameService;
			_fleetScheduler = fleetScheduler;
			_calculationService = calculationService;
			_tbotOgameBridge = tbotOgameBridge;
		}

		private static bool Flag(dynamic section, string name, bool fallback) {
			return SettingsService.IsSettingSet(section, name) ? (bool) section[name] : fallback;
		}

		// Same idea as AutoFarm.AcceptableFleetLossPercentage; here 0 means no loss is accepted, so a missing key falls back to 10.
		private double AcceptableLossPercentage =>
			SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoAnomaly, "AcceptableFleetLossPercentage")
				? (double) _tbotInstance.InstanceSettings.AutoAnomaly.AcceptableFleetLossPercentage : 10;

		// Typed readers with a fallback for an absent key. An absent key read directly yields 0 (NullExceptionPreventer), or false, silently.
		private static double Num(dynamic section, string name, double fallback) =>
			SettingsService.IsSettingSet(section, name) ? Convert.ToDouble((object) section[name], CultureInfo.InvariantCulture) : fallback;

		private static int Int(dynamic section, string name, int fallback) => (int) Num(section, name, fallback);

		private static bool Bool(dynamic section, string name, bool fallback) =>
			SettingsService.IsSettingSet(section, name) ? Convert.ToBoolean((object) section[name], CultureInfo.InvariantCulture) : fallback;

		// Null when the key is absent: reading an absent dynamic key would otherwise yield 0 through NullExceptionPreventer.
		private long? IntervalSetting(string name) {
			var autoAnomaly = _tbotInstance.InstanceSettings.AutoAnomaly;
			return SettingsService.IsSettingSet(autoAnomaly, name) ? (long?) Convert.ToInt64((object) autoAnomaly[name]) : null;
		}

		private bool MissionFlag(string name, bool fallback) => Flag(_tbotInstance.InstanceSettings.AutoAnomaly.Missions, name, fallback);

		private double MinDurationHours() {
			var autoAnomaly = _tbotInstance.InstanceSettings.AutoAnomaly;
			return Num(autoAnomaly, "MinDurationHours", 0);
		}

		// Galaxy of Scan.Planet, set at the start of each run; results from another galaxy (an old wrong scan) are ignored so a new scan can run.
		private int _scanGalaxy;

		// Rewards works like Missions: one true/false key per reward type; a missing key means accepted.
		private bool RewardFlag(string name) {
			var autoAnomaly = _tbotInstance.InstanceSettings.AutoAnomaly;
			return !SettingsService.IsSettingSet(autoAnomaly, "Rewards") || Flag(autoAnomaly.Rewards, name, true);
		}

		private bool AcceptsRewards(OrionScanResult s) => AnomalyScanPolicy.AcceptsRewards(s.RewardTypes, RewardFlag);

		private bool AcceptsScan(OrionScanResult s) => Accepts(s.IsPvp, s.IsDelivery) && AcceptsRewards(s) && AnomalyScanPolicy.InGalaxy(s.Coordinate.Galaxy, _scanGalaxy) &&
			AnomalyScanPolicy.MeetsMinDuration(s.DurationSeconds, MinDurationHours());

		private bool Accepts(bool isPvp, bool isDelivery) =>
			AnomalyScanPolicy.Accepts(isPvp, isDelivery, MissionFlag("PvE", false), MissionFlag("PvP", false), MissionFlag("Delivery", false), MissionFlag("Combat", true));

		protected override async Task Execute() {
			try {
				DoLog(LogLevel.Information, "Starting AutoAnomaly...");
				_noFleetSlot = false;
				// Rewards are claimed even while the bot sleeps: a mission that ends overnight would lose them.
				// The panel redirects when the selected planet has no scanner, so every call starts from Scan.Planet.
				var autoAnomaly = _tbotInstance.InstanceSettings.AutoAnomaly;
				_scanGalaxy = 0;
				bool centerMissing = false;
				if (SettingsService.IsSettingSet(autoAnomaly, "Scan") && SettingsService.IsSettingSet(autoAnomaly.Scan, "Planet")) {
					var center = await FindPlanet(autoAnomaly.Scan.Planet);
					if (center != null) {
						_scanGalaxy = center.Coordinate.Galaxy;
						await _ogameService.SetOrionPlanet(center.ID);
					} else {
						// Without a center every galaxy would pass the filter, so nothing is scanned, activated or sent this run.
						centerMissing = true;
						DoLog(LogLevel.Warning, "AutoAnomaly.Scan.Planet matches none of your planets: no scan, activation or fleet this run; rewards are still collected.");
					}
				}
				var missions = await _ogameService.GetOrionMissions() ?? new List<OrionMission>();
				await CollectRewards(missions);
				if (!_tbotInstance.UserData.isSleeping && !centerMissing) {
					bool combatOk = await HasCombatFleet();
					await ScanIfNeeded(combatOk);
					await ActivateScanned(missions, combatOk);
					// Fleets go out in the priority order of AnomalyScanPolicy.KindRank.
					// Read the panel again: a mission activated a moment ago was not in the list fetched at the start.
					missions = await _ogameService.GetOrionMissions() ?? new List<OrionMission>();
					await PlanFleets(missions);
					await SendDeliveries();
				}
			} catch (Exception e) {
				DoLog(LogLevel.Error, $"An error occured: {e.Message}");
				DoLog(LogLevel.Debug, e.StackTrace);
			} finally {
				var (minMinutes, maxMinutes) = AnomalyScanPolicy.CheckIntervalMinutes(IntervalSetting("CheckIntervalMin"), IntervalSetting("CheckIntervalMax"));
				long interval = RandomizeHelper.CalcRandomInterval(minMinutes, maxMinutes);
				// A cargo or combat fleet that found no free slot waits for the next check; other workers free slots within minutes.
				if (_noFleetSlot && interval > 60000)
					interval = 60000;
				ChangeWorkerPeriod(interval);
				var now = await _tbotOgameBridge.GetDateTime();
				DoLog(LogLevel.Information, $"Next AutoAnomaly check at {now.AddMilliseconds(interval)}");
			}
		}

		private async Task CollectRewards(List<OrionMission> missions) {
			foreach (var mission in missions.Where(m => m.CanCollect)) {
				var result = await _ogameService.OrionCollectRewards(mission.SpaceObjectID);
				DoLog(result.Success ? LogLevel.Information : LogLevel.Warning, $"Collect \"{mission.Name}\": {result.Message}");
			}
		}

		// Scans only when no acceptable anomaly waits and the Lithium stock is at least Scan.MinLithiumToStart.
		// The level is always the maximum the scanner offers; it goes to the "anomalyQuantity" field of the panel request.
		private async Task ScanIfNeeded(bool combatOk) {
			var autoAnomaly = _tbotInstance.InstanceSettings.AutoAnomaly;
			if (!SettingsService.IsSettingSet(autoAnomaly, "Scan"))
				return;
			var scan = autoAnomaly.Scan;
			if ((!MissionFlag("Combat", true) || (!MissionFlag("PvE", false) && !MissionFlag("PvP", false))) && !MissionFlag("Delivery", false))
				return; // nothing could be activated, so a scan would only waste Lithium
			if (!combatOk && !MissionFlag("Delivery", false))
				return; // no combat fleet and no Delivery: nothing a scan finds could be activated
			if (!SettingsService.IsSettingSet(scan, "Range"))
				return;
			int range = Int(scan, "Range", 1);
			double minToStart = Num(scan, "MinLithiumToStart", 0);

			var waiting = (await _ogameService.GetOrionScanResults() ?? new List<OrionScanResult>()).Any(s => AcceptsScan(s) && AnomalyScanPolicy.CanActivate(s.IsDelivery, combatOk));
			var lithium = await _ogameService.GetOrionLithium();
			var scanner = await _ogameService.GetOrionScannerInfo();
			if (scanner == null) {
				DoLog(LogLevel.Warning, "Not scanning: the scanner panel could not be read.");
				return;
			}
			int level = (int) scanner.MaxLevel;
			var why = AnomalyScanPolicy.WhyNotScan(lithium.Current, minToStart, waiting, scanner.DiscoveryUsed, scanner.DiscoveryCapacity);
			if (why != null) {
				DoLog(LogLevel.Information, $"Not scanning: {why}.");
				return;
			}
			int planetId = 0;
			if (SettingsService.IsSettingSet(scan, "Planet")) {
				var center = await FindPlanet(scan.Planet);
				if (center == null) {
					DoLog(LogLevel.Warning, "Not scanning: AutoAnomaly.Scan.Planet matches none of your planets.");
					return;
				}
				if (scanner.CenterGalaxy != 0 && (scanner.CenterGalaxy != center.Coordinate.Galaxy || scanner.CenterSystem != center.Coordinate.System)) {
					DoLog(LogLevel.Warning, $"Not scanning: the scanner is centered on {scanner.CenterGalaxy}:{scanner.CenterSystem}, not on Scan.Planet {center.Coordinate}.");
					return;
				}
				planetId = center.ID;
			}
			var result = await _ogameService.OrionPerformScan(level, range, planetId);
			DoLog(result.Success ? LogLevel.Information : LogLevel.Warning, $"Scan at the maximum level {level}, range {range}{(planetId > 0 ? $" around planet {planetId}" : "")}: {result.Message}");
		}

		// The first planet of a coordinate list (same format as the Origin lists) that is one of the account's planets.
		private async Task<Celestial> FindPlanet(dynamic coordinates) {
			var planets = await _tbotOgameBridge.UpdatePlanets(UpdateTypes.Ships);
			foreach (var o in coordinates) {
				int galaxy = Convert.ToInt32(o.Galaxy), system = Convert.ToInt32(o.System), position = Convert.ToInt32(o.Position);
				var found = planets.FirstOrDefault(c => c?.Coordinate != null && c.Coordinate.Type == Celestials.Planet &&
					c.Coordinate.Galaxy == galaxy && c.Coordinate.System == system && c.Coordinate.Position == position);
				if (found != null)
					return found;
			}
			return null;
		}

		private async Task ActivateScanned(List<OrionMission> activeMissions, bool combatOk) {
			var scanned = await _ogameService.GetOrionScanResults() ?? new List<OrionScanResult>();
			foreach (var s in scanned) {
				string kind = s.IsDelivery ? "Delivery" : (s.IsPvp ? "PvP" : "PvE");
				string verdict = AcceptsScan(s) ? (AnomalyScanPolicy.CanActivate(s.IsDelivery, combatOk) ? "accepted" : "skipped, no combat fleet to send") : (!Accepts(s.IsPvp, s.IsDelivery) ? $"skipped, {(s.IsDelivery || MissionFlag("Combat", true) ? kind : "Combat")} is off in Missions" : (!AcceptsRewards(s) ? $"skipped, no reward of it is on in Rewards ({string.Join(", ", s.RewardTypes)})" : (!AnomalyScanPolicy.InGalaxy(s.Coordinate.Galaxy, _scanGalaxy) ? $"skipped, not in galaxy {_scanGalaxy}" : $"skipped, shorter than MinDurationHours {MinDurationHours()}")));
				DoLog(LogLevel.Information, $"Scanned \"{s.Name}\" ({kind}, level {s.Level}, {s.Stars} stars, {s.DurationSeconds / 3600.0:F1} h, at {s.Coordinate.Galaxy}:{s.Coordinate.System}:{s.Coordinate.Position}, {s.LithiumCost:N0} Lithium): {verdict}.");
			}
			// The game refuses every activation while all anomaly slots are taken: skip the calls (and their warnings) instead of retrying each cycle.
			var scanner = await _ogameService.GetOrionScannerInfo();
			if (scanner != null && AnomalyScanPolicy.DiscoveryFull(scanner.DiscoveryUsed, scanner.DiscoveryCapacity)) {
				if (scanned.Any(s => AcceptsScan(s)))
					DoLog(LogLevel.Information, $"Not activating: all {scanner.DiscoveryCapacity} anomaly slots are in use.");
				return;
			}
			// PvP before PvE before Delivery; inside a kind the highest level first, since high-level missions raise the anomaly level.
			var candidates = scanned.Where(s => AcceptsScan(s)).ToList();
			if (!combatOk && candidates.Any(s => !s.IsDelivery)) {
				DoLog(LogLevel.Information, "No combat fleet to send: only Delivery anomalies will be activated.");
				candidates = candidates.Where(s => s.IsDelivery).ToList();
			}
			foreach (var skipped in candidates.Where(s => !s.IsDelivery && AnomalyScanPolicy.IsVetoed(_unbeatable, s.IsPvp, s.Coordinate.Galaxy, s.Level, _combatShipCount)).ToList()) {
				DoLog(LogLevel.Information, $"Not activating \"{skipped.Name}\" (level {skipped.Level}): a {(skipped.IsPvp ? "PvP" : "PvE")} anomaly of level {_unbeatable[(skipped.IsPvp, skipped.Coordinate.Galaxy)].Level} in galaxy {skipped.Coordinate.Galaxy} could not be beaten and the warfleet has not grown.");
				candidates.Remove(skipped);
			}
			long combatLeft = AnomalyScanPolicy.CombatSlotsFree(scanner?.DiscoveryCapacity ?? 0, activeMissions.Count(m => !m.IsDelivery));
			// With a combat fleet and Combat on, Delivery may not take the last slot, so PvP and PvE always have room.
			// A combat mission in progress means the warfleet is away, not gone: the slot stays reserved for when it returns.
			long deliveryLeft = AnomalyScanPolicy.DeliverySlotsFree(scanner?.DiscoveryCapacity ?? 0, activeMissions.Count(m => m.IsDelivery), (combatOk || activeMissions.Any(m => !m.IsDelivery)) && MissionFlag("Combat", true));
			// Each activation takes one anomaly slot; stop before the game refuses one.
			long slotsLeft = scanner != null && scanner.DiscoveryCapacity > 0 ? scanner.DiscoveryCapacity - scanner.DiscoveryUsed : long.MaxValue;
			foreach (var scan in candidates.OrderBy(s => AnomalyScanPolicy.KindRank(s.IsPvp, s.IsDelivery)).ThenByDescending(s => s.Level)) {
				if (slotsLeft <= 0) {
					DoLog(LogLevel.Information, "Not activating more: every anomaly slot is now in use.");
					break;
				}
				if (!scan.IsDelivery && combatLeft <= 0) {
					DoLog(LogLevel.Information, $"Not activating \"{scan.Name}\": combat anomalies leave one slot free for Delivery.");
					continue;
				}
				if (scan.IsDelivery && deliveryLeft <= 0) {
					DoLog(LogLevel.Information, $"Not activating \"{scan.Name}\": Delivery leaves one slot free for combat.");
					continue;
				}
				var result = await _ogameService.OrionActivateMission(scan.AnomalyMissionID);
				DoLog(result.Success ? LogLevel.Information : LogLevel.Warning, $"Activate \"{scan.Name}\": {result.Message}");
				if (!result.Success)
					break; // the panel refuses once the mission limit is reached
				slotsLeft--;
				if (scan.IsDelivery)
					deliveryLeft--;
				else
					combatLeft--;
			}
		}

		// Combat needs warships at home. An anomaly no fleet could beat is held back per level by _unbeatable, not here.
		private async Task<bool> HasCombatFleet() {
			var planets = await _tbotOgameBridge.UpdatePlanets(UpdateTypes.Ships);
			_combatShipCount = planets.Where(p => AnomalyScanPolicy.IsWarfleetLocation(p.Coordinate.Type)).Sum(p => AnomalyFleetPlanner.CountCombatShips(p.Ships));
			return _combatShipCount > 0;
		}

		// Sends cargo ships, empty, to every active delivery mission that has no fleet on the way yet. The game wants at least the
		// cargo capacity of the incoming fleet; the fleet leaves the first AutoAnomaly.Origin whose cargo ships cover it.
		private async Task SendDeliveries() {
			if (!MissionFlag("Delivery", false))
				return;
			var missions = (await _ogameService.GetOrionMissions() ?? new List<OrionMission>()).Where(m => m.IsDelivery && m.Rewards.Count > 0).ToList();
			_deliveriesSent.IntersectWith(missions.Select(m => m.SpaceObjectID));
			if (missions.Count == 0)
				return;
			var origins = await GetOrigins();
			if (origins.Count == 0) {
				DoLog(LogLevel.Warning, "No cargo fleet sent: AutoAnomaly.Origin is missing or matches none of your planets.");
				return;
			}
			_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
			foreach (var mission in missions) {
				if (_deliveriesSent.Contains(mission.SpaceObjectID))
					continue;
				var target = new Coordinate(mission.Coordinate.Galaxy, mission.Coordinate.System, mission.Coordinate.Position, Celestials.DeepSpace);
				if (_tbotInstance.UserData.fleets.Any(f => f.Mission == Missions.AnomalyEncounter && f.Destination != null &&
					f.Destination.Galaxy == target.Galaxy && f.Destination.System == target.System && f.Destination.Position == target.Position)) {
					_deliveriesSent.Add(mission.SpaceObjectID);
					continue;
				}
				long reward = mission.Rewards.Sum(r => r.Quantity);
				long incoming = IncomingCapacity(mission);
				// Without a wave in the panel the reward is the only size known.
				long required = incoming > 0 ? incoming : reward;
				bool sent = false;
				foreach (var candidate in origins) {
					var origin = await _tbotOgameBridge.UpdatePlanet(candidate, UpdateTypes.Ships);
					origin = await _tbotOgameBridge.UpdatePlanet(origin, UpdateTypes.LFBonuses);
					var serverData = _tbotInstance.UserData.serverData;
					long largeCapacity = _calculationService.CalcFleetCapacity(new Ships { LargeCargo = 1 }, serverData, 0, null, CharacterClass.NoClass);
					long smallCapacity = _calculationService.CalcFleetCapacity(new Ships { SmallCargo = 1 }, serverData, 0, null, CharacterClass.NoClass);
					var plan = AnomalyDeliveryPlanner.Plan(required, largeCapacity, origin.Ships?.LargeCargo ?? 0, smallCapacity, origin.Ships?.SmallCargo ?? 0);
					if (!plan.Enough) {
						DoLog(LogLevel.Information, $"Skipping {origin.Coordinate} for \"{mission.Name}\": it needs {required:N0} of cargo capacity and the cargo ships there cannot carry it.");
						continue;
					}
					var cargo = new Ships { LargeCargo = plan.Large, SmallCargo = plan.Small };
					var flight = _calculationService.CalcFleetPrediction(origin.Coordinate, target, cargo, Missions.AnomalyEncounter, Speeds.HundredPercent,
						_tbotInstance.UserData.researches, _tbotInstance.UserData.serverData, origin.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.allianceClass);
					long timeLeft = mission.NextWaveSeconds > 0 ? mission.NextWaveSeconds : mission.DespawnSeconds;
						if (timeLeft > 0 && flight.Time >= timeLeft) {
							DoLog(LogLevel.Information, $"Skipping {origin.Coordinate} for \"{mission.Name}\": the cargo fleet needs {TimeSpan.FromSeconds(flight.Time)}, the anomaly has {TimeSpan.FromSeconds(timeLeft)} left.");
							continue;
						}
						if (await ArrivesDuringSleep(flight.Time, mission.Name))
						continue;
					// The plan read the cargo ships a moment ago; another send may have taken them since.
					var now = await _tbotOgameBridge.UpdatePlanet(origin, UpdateTypes.Ships);
					if ((now.Ships?.LargeCargo ?? 0) < plan.Large || (now.Ships?.SmallCargo ?? 0) < plan.Small) {
						DoLog(LogLevel.Information, $"Skipping {origin.Coordinate} for \"{mission.Name}\": the cargo ships left since the plan.");
						continue;
					}
					DoLog(LogLevel.Information, $"Delivery \"{mission.Name}\" ({mission.SpaceObjectID}): needs {required:N0} of cargo capacity ({(incoming > 0 ? "incoming fleet" : "reward")}); sending {plan.Large:N0} large and {plan.Small:N0} small cargo ships ({plan.Large * largeCapacity + plan.Small * smallCapacity:N0} capacity, {(plan.Large * largeCapacity + plan.Small * smallCapacity) / (double) required:0.00}x) from {origin.Coordinate}.");
					int result = await _fleetScheduler.SendFleet(origin, cargo, target, Missions.AnomalyEncounter, Speeds.HundredPercent);
					if (result > 0) {
						DoLog(LogLevel.Information, $"Cargo fleet sent to \"{mission.Name}\" at {target}.");
						_deliveriesSent.Add(mission.SpaceObjectID);
						sent = true;
						break;
					}
					DoLog(LogLevel.Warning, $"Cargo fleet for \"{mission.Name}\" was not sent (code {result}).");
					if (result == (int) SendFleetCode.NotEnoughSlots)
						_noFleetSlot = true;
				}
				if (!sent)
					DoLog(LogLevel.Warning, $"No origin could send cargo ships to \"{mission.Name}\" ({required:N0} of capacity needed).");
			}
		}

		// Base cargo capacity (no research, class or lifeform bonus) of the biggest wave the panel shows; 0 when it shows none.
		private long IncomingCapacity(OrionMission mission) {
			var serverData = _tbotInstance.UserData.serverData;
			long best = 0;
			foreach (var wave in mission.Waves ?? new List<OrionWave>())
				best = Math.Max(best, _calculationService.CalcFleetCapacity(AnomalyFleetPlanner.WaveToShips(wave), serverData, 0, null, CharacterClass.NoClass, serverData.ProbeCargo));
			return best;
		}

		private async Task<List<Celestial>> GetOrigins() {
			var result = new List<Celestial>();
			var autoAnomaly = _tbotInstance.InstanceSettings.AutoAnomaly;
			if (!SettingsService.IsSettingSet(autoAnomaly, "Origin"))
				return result;
			var planets = await _tbotOgameBridge.UpdatePlanets(UpdateTypes.Ships);
			foreach (var o in autoAnomaly.Origin) {
				int galaxy = Convert.ToInt32(o.Galaxy), system = Convert.ToInt32(o.System), position = Convert.ToInt32(o.Position);
				var found = planets.FirstOrDefault(c => c?.Coordinate != null && c.Coordinate.Type == Celestials.Planet &&
					c.Coordinate.Galaxy == galaxy && c.Coordinate.System == system && c.Coordinate.Position == position);
				if (found != null)
					result.Add(found);
			}
			return result;
		}

		// A fleet that would arrive while the bot sleeps is not sent: nothing could react to the fight or collect the reward then.
		private async Task<bool> ArrivesDuringSleep(long flightSeconds, string missionName) {
			var settings = _tbotInstance.InstanceSettings;
			if (!SettingsService.IsSettingSet(settings, "SleepMode") || !Bool(settings.SleepMode, "Active", false))
				return false;
			if (!DateTime.TryParse((string) settings.SleepMode.GoToSleep, out DateTime goToSleep) || !DateTime.TryParse((string) settings.SleepMode.WakeUp, out DateTime wakeUp))
				return false;
			var arrival = (await _tbotOgameBridge.GetDateTime()).AddSeconds(flightSeconds);
			if (!AnomalyScanPolicy.ArrivesDuringSleep(arrival, goToSleep.TimeOfDay, wakeUp.TimeOfDay))
				return false;
			DoLog(LogLevel.Information, $"Not sending to \"{missionName}\": the fleet would arrive at {arrival:HH:mm}, inside the sleep window {goToSleep:HH:mm}-{wakeUp:HH:mm}.");
			return true;
		}

		// Plans the cheapest viable fleet for the next wave of every PvE/PvP mission and sends it, but only when it arrives before
		// that wave (NextWaveSeconds) and no fleet of ours is already on its way to the anomaly.
		private async Task PlanFleets(List<OrionMission> missions) {
			var withWaves = missions.Where(m => !m.IsDelivery && m.Waves != null && m.Waves.Count > 0 && Accepts(m.IsPvp, m.IsDelivery)).OrderBy(m => AnomalyScanPolicy.KindRank(m.IsPvp, m.IsDelivery)).ToList();
			if (withWaves.Count == 0)
				return;
			var planets = (await _tbotOgameBridge.UpdatePlanets(UpdateTypes.Ships))
				.Where(c => AnomalyScanPolicy.IsWarfleetLocation(c.Coordinate.Type) && c.Ships != null).ToList();
			_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
			foreach (var mission in withWaves) {
				var target = new Coordinate(mission.Coordinate.Galaxy, mission.Coordinate.System, mission.Coordinate.Position, Celestials.DeepSpace);
				if (_tbotInstance.UserData.fleets.Any(f => f.Mission == Missions.AnomalyEncounter && !f.ReturnFlight && f.Destination != null &&
					f.Destination.Galaxy == target.Galaxy && f.Destination.System == target.System && f.Destination.Position == target.Position)) {
					DoLog(LogLevel.Information, $"A fleet of yours is already on its way to \"{mission.Name}\" ({mission.SpaceObjectID}).");
					continue;
				}
				// The wave on the panel is the one currently fighting ("Wave: current / total"); the tooltips may list more than that.
					var currentWave = AnomalyScanPolicy.CurrentWaveNumber(mission.WaveText);
					var wave = currentWave.HasValue ? mission.Waves.FirstOrDefault(w => w.Number == currentWave.Value) : null;
					if (wave == null) {
						DoLog(LogLevel.Information, $"Skipping \"{mission.Name}\" ({mission.SpaceObjectID}): the current wave is not listed (panel says \"{mission.WaveText}\").");
						continue;
					}
				AnomalyFleetPlan best = null;
				Celestial bestOrigin = null;
				long bestFlight = 0;
				bool tooFar = false;
				foreach (var planet in planets) {
					var plan = AnomalyFleetPlanner.PlanCombat(planet.Ships, _tbotInstance.UserData.researches, wave, 0.2, AcceptableLossPercentage);
					if (!plan.Viable || (best != null && plan.ExpectedLossValue >= best.ExpectedLossValue))
						continue;
					var prediction = _calculationService.CalcFleetPrediction(planet.Coordinate, target, plan.Fleet, Missions.AnomalyEncounter, Speeds.HundredPercent,
						_tbotInstance.UserData.researches, _tbotInstance.UserData.serverData, planet.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.allianceClass);
					if (!AnomalyScanPolicy.ReachesBeforeWave(prediction.Time, mission.NextWaveSeconds)) {
						DoLog(LogLevel.Information, $"Skipping {planet.Coordinate} for \"{mission.Name}\": the fleet needs {TimeSpan.FromSeconds(prediction.Time)}, the wave arrives in {TimeSpan.FromSeconds(mission.NextWaveSeconds)}.");
						tooFar = true;
						continue;
					}
					best = plan;
					bestOrigin = planet;
					bestFlight = prediction.Time;
				}
				if (best == null) {
					// A wave that a fleet could beat but cannot reach in time says nothing about its strength, so the level is not marked.
					if (!tooFar) {
						// Ships already on their way to an anomaly are not at home but still belong to the warfleet; leaving them out
						// would record a lower count and lift the veto when they return.
						long shipsNow = planets.Sum(p => AnomalyFleetPlanner.CountCombatShips(p.Ships))
							+ _tbotInstance.UserData.fleets.Where(f => f.Mission == Missions.AnomalyEncounter).Sum(f => AnomalyFleetPlanner.CountCombatShips(f.Ships));
						AnomalyScanPolicy.RecordUnbeatable(_unbeatable, mission.IsPvp, mission.Coordinate.Galaxy, mission.Level, shipsNow);
					}
					DoLog(LogLevel.Information, $"No planet can beat wave {wave.Number} of \"{mission.Name}\" ({mission.SpaceObjectID}) in time within {AcceptableLossPercentage}% fleet loss.");
					continue;
				}
				if (await ArrivesDuringSleep(bestFlight, mission.Name))
					continue;
				DoLog(LogLevel.Information, $"Plan for \"{mission.Name}\" wave {wave.Number}: send {best.Fleet} from {bestOrigin.Coordinate} (flight {TimeSpan.FromSeconds(bestFlight)}), expected loss value {best.ExpectedLossValue:N0} ({best.LossPercentage:F1}% of the fleet sent).");
				// Read the panel again right before the send: the wave may have ended or changed, and the timer kept running since the plan.
					var fresh = (await _ogameService.GetOrionMissions() ?? new List<OrionMission>()).FirstOrDefault(m => m.SpaceObjectID == mission.SpaceObjectID);
					var freshCurrent = fresh == null ? null : AnomalyScanPolicy.CurrentWaveNumber(fresh.WaveText);
					var freshWave = freshCurrent.HasValue ? fresh.Waves.FirstOrDefault(w => w.Number == freshCurrent.Value) : null;
					if (freshWave == null || !AnomalyFleetPlanner.SameWave(freshWave, wave)) {
						DoLog(LogLevel.Information, $"Not sending to \"{mission.Name}\": the wave changed since the plan; it will be planned again on the next check.");
						continue;
					}
					if (!AnomalyScanPolicy.ReachesBeforeWave(bestFlight, fresh.NextWaveSeconds)) {
						DoLog(LogLevel.Information, $"Not sending to \"{mission.Name}\": the fleet needs {TimeSpan.FromSeconds(bestFlight)}, the wave arrives in {TimeSpan.FromSeconds(fresh.NextWaveSeconds)} (margin {AnomalyScanPolicy.WaveMarginSeconds}s).");
						continue;
					}
					int result = await _fleetScheduler.SendFleet(bestOrigin, best.Fleet, target, Missions.AnomalyEncounter, Speeds.HundredPercent);
				DoLog(result > 0 ? LogLevel.Information : LogLevel.Warning, result > 0 ? $"Combat fleet sent to \"{mission.Name}\" at {target}." : $"Combat fleet for \"{mission.Name}\" was not sent (code {result}).");
				if (result == (int) SendFleetCode.NotEnoughSlots)
					_noFleetSlot = true;
			}
		}

		public override bool IsWorkerEnabledBySettings() {
			try {
				return (bool) _tbotInstance.InstanceSettings.AutoAnomaly.Active;
			} catch (Exception) {
				return false;
			}
		}

		public override string GetWorkerName() => "AutoAnomaly";
		public override Feature GetFeature() => Feature.AutoAnomaly;
		public override LogSender GetLogSender() => LogSender.AutoAnomaly;
	}
}
