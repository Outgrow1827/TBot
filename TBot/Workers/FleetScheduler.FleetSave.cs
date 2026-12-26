using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using Tbot.Includes;
using TBot.Common.Logging;
using Tbot.Services;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using System.ComponentModel.Design;
using TBot.Model;
using System.Threading;
using System.Globalization;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;
using System.Numerics;

namespace Tbot.Workers {
	// Fleet scheduler: probe crash, jump of spare ships and the automatic fleetsave.
	public partial class FleetScheduler {
		public async Task SpyCrash(Celestial fromCelestial, Coordinate target = null) {
			decimal speed = Speeds.HundredPercent;
			fromCelestial = await _tbotOgameBridge.UpdatePlanet(fromCelestial, UpdateTypes.Ships);
			fromCelestial = await _tbotOgameBridge.UpdatePlanet(fromCelestial, UpdateTypes.Resources);
			var payload = fromCelestial.Resources;
			Random random = new Random();

			if (fromCelestial.Ships.EspionageProbe == 0 || payload.Deuterium < 1) {
				_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"No probes or no Fuel on {fromCelestial.Coordinate.ToString()}!");
				await _tbotInstance.SendTelegramMessage($"No probes or no Fuel on {fromCelestial.Coordinate.ToString()}!");
				return;
			}
                         List<Coordinate> spycrash = new();

                           if (target == null) {
                                int playerid = _tbotInstance.UserData.userInfo.PlayerID;

                               for (int sys = fromCelestial.Coordinate.System - 2; sys <= fromCelestial.Coordinate.System + 2; sys++) {
                              int clampedSys = GeneralHelper.ClampSystem(sys);

                                  GalaxyInfo galaxyInfo = await _ogameService.GetGalaxyInfo(fromCelestial.Coordinate.Galaxy, clampedSys);
                              if (galaxyInfo?.Planets == null) continue;

                               foreach (var planet in galaxyInfo.Planets) {
                                   try {
                                           if (planet != null
                                         && !planet.Administrator
                                         && !planet.Inactive
                                         && !planet.StrongPlayer
                                         && !planet.Newbie
                                         && !planet.Banned
                                         && !planet.Vacation
                                         && planet.Player != null
                                         && planet.Player.ID != playerid) {

                    spycrash.Add(new Coordinate(
                        planet.Coordinate.Galaxy,
                        planet.Coordinate.System,
                        planet.Coordinate.Position,
                        Celestials.Planet));
                }
            } catch (NullReferenceException) {
                continue;
            }
        }
    }

                               if (spycrash.Count == 0) {
                                  await _tbotInstance.SendTelegramMessage("No planet to spycrash on could be found over system -2 -> +2");
                                   return;
                          }

                                         target = spycrash[random.Next(spycrash.Count)];
                              }
	              		var attackingShips = new Ships().Add(Buildables.EspionageProbe, 1);

                         int fleetId = await SendFleet(fromCelestial, attackingShips, target, Missions.Attack, speed);

                   if (fleetId.WasSent())
                 {
                  _tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler,
                                $"EspionageProbe sent to crash on {target}");

                         await _tbotInstance.SendTelegramMessage(
                                     $"EspionageProbe sent to crash on {target}");
                                     }

                               return;
                            }
		// Moon under attack with a jump gate: ships not needed to carry the resources jump to the configured moon first, so only a few cargo ships have to fly.
		// Any problem leaves the fleet where it is, and the normal fleetsave below handles all of it as before.
		private async Task<Celestial> JumpSpareShips(Celestial moon) {
			try {
				if (_tbotInstance.InstanceSettings.Defender is not IDictionary<string, object> defender
					|| !defender.TryGetValue("AutoFleetJumpGate", out var gateSettings)
					|| gateSettings is not IDictionary<string, object> gate)
					return moon;
				moon = await _tbotOgameBridge.UpdatePlanet(moon, UpdateTypes.Facilities);
				if (moon.Facilities.JumpGate <= 0)
					return moon;

				Celestial destination = null;
				foreach (var target in JumpGateTargetResolver.ResolveAll(gate)) {
					var candidate = _tbotInstance.UserData.celestials.Unique().FirstOrDefault(c => c.Coordinate.Type == Celestials.Moon
						&& c.Coordinate.Galaxy == target.Galaxy && c.Coordinate.System == target.System && c.Coordinate.Position == target.Position);
					if (candidate == null || candidate.ID == moon.ID)
						continue;
					candidate = await _tbotOgameBridge.UpdatePlanet(candidate, UpdateTypes.Facilities);
					if (candidate.Facilities.JumpGate > 0) {
						destination = candidate;
						break;
					}
				}
				if (destination == null)
					return moon;

				moon = await _tbotOgameBridge.UpdatePlanet(moon, UpdateTypes.LFBonuses);
				var researches = _tbotInstance.UserData.researches;
				var serverData = _tbotInstance.UserData.serverData;
				var playerClass = _tbotInstance.UserData.userInfo.Class;
				var movable = moon.Ships.GetMovableShips();
				long deutToLeave = LeaveDeutPolicy.ForFleetSave(_tbotInstance.InstanceSettings, true);
				long toCarry = moon.Resources.Metal + moon.Resources.Crystal + Math.Max(0, moon.Resources.Deuterium - deutToLeave);
				var carriers = MoonFleetSavePlanner.SelectCarriers(movable, toCarry, type =>
					_calcService.CalcShipCapacity(type, researches.HyperspaceTechnology, serverData, moon.LFBonuses?.GetShipCargoBonus(type) ?? 0, playerClass, serverData.ProbeCargo));
				var spare = MoonFleetSavePlanner.Spare(movable, carriers);
				if (spare.IsEmpty())
					return moon;

				var result = await _ogameService.JumpGate(moon, destination, spare);
				if (!result.Success) {
					_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Jump gate from {moon.Coordinate} not used for the fleetsave: {(string.IsNullOrWhiteSpace(result.Error) ? $"cooldown {result.RechargeCountdown}s" : result.Error)}");
					return moon;
				}
				_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"Fleetsave: jumped {spare} from {moon.Coordinate} to {destination.Coordinate}; {carriers} stay to carry the resources.");
				return await _tbotOgameBridge.UpdatePlanet(moon, UpdateTypes.Ships);
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Jump gate not used for the fleetsave: {e.Message}");
				return moon;
			}
		}

		private static readonly AsyncLocal<int[]> _sentFleetSlot = new();

		// Same as AutoFleetSave, but returns the id of the fleet it sent, or 0 when none left the planet.
		public async Task<int> AutoFleetSaveWithResult(Celestial celestial, long minDuration) {
			var slot = new int[1];
			_sentFleetSlot.Value = slot;
			try {
				await AutoFleetSave(celestial, false, minDuration);
			} finally {
				_sentFleetSlot.Value = null;
			}
			return slot[0];
		}

		public async Task AutoFleetSave(Celestial celestial, bool isSleepTimeFleetSave = false, long minDuration = 0, bool WaitFleetsReturn = false, Missions TelegramMission = Missions.None, bool fromTelegram = false, bool saveall = false, bool ignoreDeutReserve = false) {
			DateTime departureTime = await _tbotOgameBridge.GetDateTime();
			_tbotInstance.SleepDuration = minDuration;

			if (WaitFleetsReturn) {

				_tbotInstance.UserData.fleets = await UpdateFleets();
				long interval;
				try {
					interval = (_tbotInstance.UserData.fleets
						.Where(f => f.Mission != Missions.Discovery)
						.OrderBy(f => f.BackIn)
						.Last()
						.BackIn ?? 0
					) * 1000 + RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);
				} catch {
					interval = 0;
				}

				if (interval > 0 && (!TryGetTimer("GhostSleepTimer", out Timer value))) {
					List<Feature> features = new List<Feature> {
						Feature.Colonize,
						Feature.BrainAutoRepatriate,
						Feature.BrainAutoMine,
						Feature.BrainAutoResearch,
						Feature.BrainAutoMine,
						Feature.BrainLifeformAutoMine,
						Feature.BrainLifeformAutoResearch,
						Feature.AutoFarm,
						Feature.Harvest,
						Feature.Expeditions,
						Feature.AutoDiscovery
					};
					foreach(var feat in features) {
						await _tbotInstance.StopFeature(feat);
					}
					

					interval += RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);
					DateTime TimeToGhost = departureTime.AddMilliseconds(interval);
					_tbotInstance.NextWakeUpTime = TimeToGhost.AddMilliseconds(minDuration * 1000);

					if (saveall)
						AddTimer("GhostSleepTimer", new Timer(GhostandSleepAfterFleetsReturnAll, null, interval, Timeout.Infinite));
					else
						AddTimer("GhostSleepTimer", new Timer(GhostandSleepAfterFleetsReturn, null, interval, Timeout.Infinite));

					_tbotInstance.log(LogLevel.Information, LogSender.SleepMode, $"Fleets active, Next check at {TimeToGhost.ToString()}");
					await _tbotInstance.SendTelegramMessage($"Waiting for fleets return, delaying ghosting at {TimeToGhost.ToString()}");

					return;
				} else if (interval == 0 && (!TryGetTimer("GhostSleepTimer", out Timer value2))) {

					_tbotInstance.log(LogLevel.Information, LogSender.SleepMode, $"No fleets active, Ghosting now.");
					_tbotInstance.NextWakeUpTime = departureTime.AddMilliseconds(minDuration * 1000);
					if (saveall)
						GhostandSleepAfterFleetsReturnAll(null);
					else
						GhostandSleepAfterFleetsReturn(null);

					return;
				} else if (TryGetTimer("GhostSleepTimer", out Timer value3)) {
					await _tbotInstance.SendTelegramMessage($"GhostSleep already planned, try /cancelghostsleep");
					return;
				}
			}

			celestial = await _tbotOgameBridge.UpdatePlanet(celestial, UpdateTypes.Ships);
			if (celestial.Ships.GetMovableShips().IsEmpty()) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Skipping fleetsave from {celestial.ToString()}: there is no fleet to save!");
				if (fromTelegram)
					await _tbotInstance.SendTelegramMessage($"{celestial.ToString()}: there is no fleet!");
				return;
			}

			celestial = await _tbotOgameBridge.UpdatePlanet(celestial, UpdateTypes.Resources);
			Celestial destination = new() { ID = 0 };

			if (celestial.Resources.Deuterium == 0) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Skipping fleetsave from {celestial.ToString()}: there is no fuel!");
				if (fromTelegram)
					await _tbotInstance.SendTelegramMessage($"{celestial.ToString()}: there is no fuel!");
				return;
			}

			if (!isSleepTimeFleetSave && !fromTelegram && !ignoreDeutReserve && celestial.Coordinate.Type == Celestials.Moon) {
				celestial = await JumpSpareShips(celestial);
				if (celestial.Ships.GetMovableShips().IsEmpty()) {
					_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"Fleetsave from {celestial.ToString()}: every ship jumped, nothing left to send.");
					return;
				}
			}

			long maxDeuterium = celestial.Resources.Deuterium;

			if (isSleepTimeFleetSave) {
				if (DateTime.TryParse((string) _tbotInstance.InstanceSettings.SleepMode.WakeUp, out DateTime wakeUp)) {
					if (departureTime >= wakeUp)
						wakeUp = wakeUp.AddDays(1);
					minDuration = (long) wakeUp.Subtract(departureTime).TotalSeconds;
				} else {
					_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Could not plan fleetsave from {celestial.ToString()}: unable to parse comeback time");
					return;
				}
			}

			var payload = celestial.Resources;
			// The same reserve is passed to SendFleet as deutToLeave, so its low-fuel fallback cannot eat into the deuterium this subtraction protects.
			long autoFleetSaveDeutToLeave = ignoreDeutReserve ? 0 : LeaveDeutPolicy.ForFleetSave(_tbotInstance.InstanceSettings, celestial.Coordinate.Type == Celestials.Moon);
			if (autoFleetSaveDeutToLeave > 0)
				payload.Deuterium -= autoFleetSaveDeutToLeave;
			if (payload.Deuterium < 0)
				payload.Deuterium = 0;

			FleetHypotesis possibleFleet = new();
			int fleetId = (int) SendFleetCode.GenericError;
			bool AlreadySent = false;

			Missions mission;
			if (!Missions.TryParse(_tbotInstance.InstanceSettings.SleepMode.AutoFleetSave.DefaultMission, out mission)) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, "Error: Could not parse 'DefaultMission' from settings, value set to Harvest.");
				mission = Missions.Harvest;
			}

			if (TelegramMission != Missions.None)
				mission = TelegramMission;

			List<FleetHypotesis> fleetHypotesis = await GetFleetSaveDestination(_tbotInstance.UserData.celestials, celestial, departureTime, minDuration, mission, maxDeuterium);
			if (fleetHypotesis.Count() > 0) {
				foreach (FleetHypotesis fleet in fleetHypotesis.OrderBy(pf => pf.Fuel).ThenBy(pf => pf.Duration <= minDuration)) {
					_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"checking {mission} fleet to: {fleet.Destination}");
					if (CheckFuel(fleet, celestial)) {
						fleetId = await SendFleet(fleet.Origin, fleet.Ships, fleet.Destination, fleet.Mission, fleet.Speed, payload, _tbotInstance.UserData.userInfo.Class, true, deutToLeave: autoFleetSaveDeutToLeave);

						if (fleetId.WasSent()) {
    possibleFleet = fleet;
    AlreadySent = true;
    break;
}
					}
				}
			}

			if (fromTelegram && !AlreadySent && mission == Missions.Harvest && fleetHypotesis.Count() == 0) {
				await _tbotInstance.SendTelegramMessage($"No debris field found for {mission}, try to /spycrash.");
				return;
			} else if (fromTelegram && !AlreadySent && fleetHypotesis.Count() > 0) {
				await _tbotInstance.SendTelegramMessage($"Available fuel: {celestial.Resources.Deuterium}\nNo destination found for {mission}, try to reduce ghost time.");
				return;
			}

			if (!AlreadySent) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Fleetsave from {celestial.ToString()} no {mission} possible, checking next mission..");
				if (mission == Missions.Harvest) { mission = Missions.Deploy; } else { mission = Missions.Harvest; };
				fleetHypotesis = await GetFleetSaveDestination(_tbotInstance.UserData.celestials, celestial, departureTime, minDuration, mission, maxDeuterium);
				if (fleetHypotesis.Count > 0) {
					foreach (FleetHypotesis fleet in fleetHypotesis.OrderBy(pf => pf.Fuel).ThenBy(pf => pf.Duration <= minDuration)) {
						_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"checking {mission} fleet to: {fleet.Destination}");
						if (CheckFuel(fleet, celestial)) {
							fleetId = await SendFleet(fleet.Origin, fleet.Ships, fleet.Destination, fleet.Mission, fleet.Speed, payload, _tbotInstance.UserData.userInfo.Class, true, deutToLeave: autoFleetSaveDeutToLeave);

							if (fleetId.WasSent())
{
    possibleFleet = fleet;
    AlreadySent = true;
    break;
}
						}
					}
				}
			}
			if (!AlreadySent && celestial.Ships.ColonyShip > 0) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Fleetsave from {celestial.ToString()} no {mission} found, checking Colonize destination...");
				mission = Missions.Colonize;
				fleetHypotesis = await GetFleetSaveDestination(_tbotInstance.UserData.celestials, celestial, departureTime, minDuration, mission, maxDeuterium);
				if (fleetHypotesis.Count > 0) {
					foreach (FleetHypotesis fleet in fleetHypotesis.OrderBy(pf => pf.Fuel).ThenBy(pf => pf.Duration <= minDuration)) {
						_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"checking {mission} fleet to: {fleet.Destination}");
						if (CheckFuel(fleet, celestial)) {
							fleetId = await SendFleet(fleet.Origin, fleet.Ships, fleet.Destination, fleet.Mission, fleet.Speed, payload, _tbotInstance.UserData.userInfo.Class, true, deutToLeave: autoFleetSaveDeutToLeave);

							if (fleetId.WasSent())
{
    possibleFleet = fleet;
    AlreadySent = true;
    break;
}

						}
					}
				}
			}

			if (!AlreadySent && celestial.Ships.EspionageProbe > 0) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Fleetsave from {celestial.ToString()} no {mission} found, checking Spy destination...");
				mission = Missions.Spy;
				fleetHypotesis = await GetFleetSaveDestination(_tbotInstance.UserData.celestials, celestial, departureTime, minDuration, mission, maxDeuterium);
				if (fleetHypotesis.Count > 0) {
					foreach (FleetHypotesis fleet in fleetHypotesis.OrderBy(pf => pf.Fuel).ThenBy(pf => pf.Duration <= minDuration)) {
						_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"checking {mission} fleet to: {fleet.Destination}");
						if (CheckFuel(fleet, celestial)) {
							fleetId = await SendFleet(fleet.Origin, fleet.Ships, fleet.Destination, fleet.Mission, fleet.Speed, payload, _tbotInstance.UserData.userInfo.Class, true, deutToLeave: autoFleetSaveDeutToLeave);

							if (fleetId.WasSent())
{
    possibleFleet = fleet;
    AlreadySent = true;
    break;
}

						}
					}
				}
			}

			if (!AlreadySent) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Fleetsave from {celestial.ToString()} no {mission} found, checking Transport destination...");
				mission = Missions.Transport;
				fleetHypotesis = await GetFleetSaveDestination(_tbotInstance.UserData.celestials, celestial, departureTime, minDuration, mission, maxDeuterium);
				if (fleetHypotesis.Count > 0) {
					foreach (FleetHypotesis fleet in fleetHypotesis.OrderBy(pf => pf.Fuel).ThenBy(pf => pf.Duration <= minDuration)) {
						_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"checking {mission} fleet to: {fleet.Destination}");
						if (CheckFuel(fleet, celestial)) {
							fleetId = await SendFleet(fleet.Origin, fleet.Ships, fleet.Destination, fleet.Mission, fleet.Speed, payload, _tbotInstance.UserData.userInfo.Class, true, deutToLeave: autoFleetSaveDeutToLeave);

							if (fleetId.WasSent())
{
    possibleFleet = fleet;
    AlreadySent = true;
    break;
}

						}
					}
				}
			}

			// The reserve must never keep the fleet from leaving: without a destination under it, the fleetsave runs again with no reserve.
			if (!AlreadySent && !ignoreDeutReserve && autoFleetSaveDeutToLeave > 0) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Fleetsave from {celestial.ToString()}: no destination with {autoFleetSaveDeutToLeave} deuterium left behind; trying again without the reserve.");
				await AutoFleetSave(celestial, isSleepTimeFleetSave, minDuration, WaitFleetsReturn, TelegramMission, fromTelegram, saveall, ignoreDeutReserve: true);
				return;
			}

			bool hasMoon = _tbotInstance.UserData.celestials.Count(c => c.HasCoords(new Coordinate(celestial.Coordinate.Galaxy, celestial.Coordinate.System, celestial.Coordinate.Position, Celestials.Moon))) == 1;
			if (!AlreadySent && hasMoon && !TryGetTimer("GhostSleepTimer", out Timer val)) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Fleetsave from {celestial.ToString()} no {mission} possible (missing fuel?), checking for switch if has Moon");
				decimal speed = 10;
				AlreadySent = await _tbotInstance.TelegramSwitch(speed, celestial);
			}

			if (!AlreadySent) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Fleetsave from {celestial.Coordinate.ToString()} no suitable destination found, you gonna get hit!");
				await _tbotInstance.SendTelegramMessage($"Fleetsave from {celestial.Coordinate.ToString()} No destination found!, you gonna get hit!");
				return;
			}



			if ((bool)_tbotInstance.InstanceSettings.SleepMode.AutoFleetSave.Recall && AlreadySent)
{
    if (fleetId > 0)
    {
        Fleet fleet = _tbotInstance.UserData.fleets.SingleOrDefault(f => f.ID == fleetId);
if (fleet == null) return;
        DateTime time = await _tbotOgameBridge.GetDateTime();
        var interval = ((minDuration / 2) * 1000) + RandomizeHelper.CalcRandomInterval(IntervalType.AMinuteOrTwo);

        if (interval <= 0)
            interval = RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);

        DateTime newTime = time.AddMilliseconds(interval);
        AddTimer($"RecallTimer-{fleetId}", new Timer(RetireFleet, fleet, interval, Timeout.Infinite));
        RememberFleetSaveId(fleetId);

        _tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler,
            $"The fleet will be recalled at {newTime}");
    }
}

	else
{
    if (fleetId > 0)
    {
        Fleet fleet = _tbotInstance.UserData.fleets.SingleOrDefault(f => f.ID == fleetId);
        if (fleet == null) return;
        DateTime returntime = (DateTime)fleet.BackTime;

        _tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler,
            $"Fleet {fleetId} send to {possibleFleet.Mission} on {possibleFleet.Destination}, arrive at {possibleFleet.Duration} fuel consumed: {possibleFleet.Fuel.ToString("#,#", CultureInfo.InvariantCulture)}");

        if (fromTelegram)
            await _tbotInstance.SendTelegramMessage(
                $"Fleet {fleetId} send to {possibleFleet.Mission} on {possibleFleet.Destination}, arrive at {possibleFleet.Duration}, returned at {returntime} fuel consumed: {possibleFleet.Fuel.ToString("#,#", CultureInfo.InvariantCulture)}");
    }
}
		}
	}
}
