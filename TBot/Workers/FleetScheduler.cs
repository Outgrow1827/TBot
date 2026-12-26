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
	public partial class FleetScheduler : IFleetScheduler {
		private readonly object _fleetLock = new();
		private ITBotMain _tbotInstance = null;
		private ITBotOgamedBridge _tbotOgameBridge;
		private readonly IOgameService _ogameService;
		private readonly ICalculationService _calcService;
		

		private readonly Dictionary<string, Timer> timers = new();
		private readonly object _timersLock = new();

		public void SetTBotInstance(ITBotMain tbotInstance) {
			_tbotInstance = tbotInstance;
		}

		public void SetTBotOgameBridge(ITBotOgamedBridge tbotOgameBridge) {
			_tbotOgameBridge = tbotOgameBridge;
		}

		// Fills the payload in priority order (default Deuterium, Crystal, Metal; General.ResourcePriority overrides it) up to the fleet's real cargo capacity, instead of sending raw amounts and leaving the fill order to the game, which tends to take Metal first. Nothing changes when everything fits.
		private Resources ApplyResourcePriority(Resources payload, Ships ships, Celestial origin, CharacterClass playerClass) {
			long totalRequested = payload.Metal + payload.Crystal + payload.Deuterium;
			if (totalRequested <= 0)
				return payload;

			long capacity = 0;
			foreach (Buildables type in Enum.GetValues(typeof(Buildables))) {
				long count = ships.GetAmount(type);
				if (count <= 0)
					continue;
				float bonus = origin.LFBonuses?.GetShipCargoBonus(type) ?? 0;
				capacity += (long) _calcService.CalcShipCapacity(type, _tbotInstance.UserData.researches.HyperspaceTechnology, _tbotInstance.UserData.serverData, bonus, playerClass, _tbotInstance.UserData.serverData.ProbeCargo) * count;
			}
			if (totalRequested <= capacity)
				return payload;

			var priorityOrder = new List<string> { "Deuterium", "Crystal", "Metal" };
			try {
				if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.General, "ResourcePriority"))
					priorityOrder = ((IEnumerable<object>) _tbotInstance.InstanceSettings.General.ResourcePriority).Select(o => o.ToString()).ToList();
			} catch {
				// An unreadable list keeps the default order.
			}

			Resources result = new() { Food = payload.Food };
			long remaining = capacity;
			foreach (var res in priorityOrder) {
				long requested = res switch { "Metal" => payload.Metal, "Crystal" => payload.Crystal, "Deuterium" => payload.Deuterium, _ => 0 };
				long take = Math.Min(requested, remaining);
				switch (res) {
					case "Metal": result.Metal = take; break;
					case "Crystal": result.Crystal = take; break;
					case "Deuterium": result.Deuterium = take; break;
				}
				remaining -= take;
			}
			_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"Requested payload ({totalRequested}) exceeds cargo capacity ({capacity}); filled in priority order [{string.Join(",", priorityOrder)}]: {result}.");
			return result;
		}
		public async Task<int> SendFleet(Celestial origin, Ships ships, Coordinate destination, Missions mission, decimal speed, Resources payload = null, CharacterClass playerClass = CharacterClass.NoClass, bool force = false, bool allowSpeedReduction = false, long deutToLeave = 0) {
			int result = await SendFleetInternal(origin, ships, destination, mission, speed, payload, playerClass, force, allowSpeedReduction, deutToLeave);
			// Every fleetsave send goes through here, so the id of a sent fleet is recorded for AutoFleetSaveWithResult.
			if (result.WasSent() && _sentFleetSlot.Value != null)
				_sentFleetSlot.Value[0] = result;
			return result;
		}

		private async Task<int> SendFleetInternal(Celestial origin, Ships ships, Coordinate destination, Missions mission, decimal speed, Resources payload, CharacterClass playerClass, bool force, bool allowSpeedReduction, long deutToLeave) {
			_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"Sending fleet from {origin.Coordinate.ToString()} to {destination.ToString()}. Mission: {mission.ToString()}. Speed: {(speed * 10).ToString()}% Ships: {ships.ToString()}");

			if (playerClass == CharacterClass.NoClass)
				playerClass = _tbotInstance.UserData.userInfo.Class;

			if (!ships.HasMovableFleet()) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, "Unable to send fleet: there are no ships to send");
				return (int) SendFleetCode.GenericError;
			}
			if (mission == Missions.Expedition && ships.IsOnlyProbes()) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, "Unable to send fleet: cannot send an expedition with no ships");
				return (int) SendFleetCode.GenericError;
			}
			if (origin.Coordinate.IsSame(destination)) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, "Unable to send fleet: origin and destination are the same");
				return (int) SendFleetCode.GenericError;
			}
			if (destination.Galaxy <= 0 || destination.Galaxy > _tbotInstance.UserData.serverData.Galaxies || destination.Position <= 0 || destination.Position > 17) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, "Unable to send fleet: invalid destination");
				return (int) SendFleetCode.GenericError;
			}
			if (destination.System <= 0 || destination.System > _tbotInstance.UserData.serverData.Systems) {
				if (_tbotInstance.UserData.serverData.DonutGalaxy) {
					if (destination.System <= 0) {
						destination.System += _tbotInstance.UserData.serverData.Systems;
					} else if (destination.System > _tbotInstance.UserData.serverData.Systems) {
						destination.System -= _tbotInstance.UserData.serverData.Systems;
					}
				} else {
					_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, "Unable to send fleet: invalid destination");
					return (int) SendFleetCode.GenericError;
				}
			}

if (!_calcService.GetValidSpeedsForClass(playerClass).Any(s => s == speed)) {
    _tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler,
        "Unable to send fleet: speed not available for your class");
    return (int)SendFleetCode.GenericError;
}

origin = await _tbotOgameBridge.UpdatePlanet(origin, UpdateTypes.LFBonuses);

FleetPrediction fleetPrediction = _calcService.CalcFleetPrediction(
    origin.Coordinate,
    destination,
    ships,
    mission,
    speed,
    _tbotInstance.UserData.researches,
    _tbotInstance.UserData.serverData,
    origin.LFBonuses,
    _tbotInstance.UserData.userInfo.Class,
    _tbotInstance.UserData.allianceClass
);

_tbotInstance.log(LogLevel.Debug, LogSender.FleetScheduler,
    $"Calculated flight time (one-way): {TimeSpan.FromSeconds(fleetPrediction.Time)}");

var flightTime = mission switch
{
    Missions.Deploy => fleetPrediction.Time,
    Missions.Expedition => (long)Math.Round((double)(2 * fleetPrediction.Time) + 3600, 0, MidpointRounding.ToPositiveInfinity),
    _ => (long)Math.Round((double)(2 * fleetPrediction.Time), 0, MidpointRounding.ToPositiveInfinity)
};
_tbotInstance.log(LogLevel.Debug, LogSender.FleetScheduler,
    $"Calculated flight time (full trip): {TimeSpan.FromSeconds(flightTime)}");
_tbotInstance.log(LogLevel.Debug, LogSender.FleetScheduler,
    $"Calculated flight fuel: {fleetPrediction.Fuel}");

origin = await _tbotOgameBridge.UpdatePlanet(origin, UpdateTypes.Resources);

long fuelCapacity = _calcService.CalcFleetFuelCapacity(
    ships,
    _tbotInstance.UserData.serverData,
    _tbotInstance.UserData.researches.HyperspaceTechnology,
    _tbotInstance.UserData.userInfo.Class,
    _tbotInstance.UserData.serverData.ProbeCargo
);

// Long trips are blocked by the ship's fuel tank as often as by deuterium stock, and the reserve has to survive the flight's own fuel on top of the payload, so speed is reduced until both constraints hold.
long deuteriumInPayload = payload?.Deuterium ?? 0;
bool notEnoughDeuterium = (origin.Resources.Deuterium - deuteriumInPayload - deutToLeave) < fleetPrediction.Fuel;
bool notEnoughFuelCapacity = fuelCapacity != 0 && fuelCapacity < fleetPrediction.Fuel;
if (notEnoughDeuterium || notEnoughFuelCapacity) {
    bool speedReduced = false;
    if (allowSpeedReduction) {
        var validSpeeds = _calcService.GetValidSpeedsForClass(playerClass);
        var lowerSpeeds = validSpeeds.Where(s => s < speed).OrderByDescending(s => s).ToList();
        foreach (var lowerSpeed in lowerSpeeds) {
            var lowerPrediction = _calcService.CalcFleetPrediction(
                origin.Coordinate, destination, ships, mission, lowerSpeed,
                _tbotInstance.UserData.researches, _tbotInstance.UserData.serverData,
                origin.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.allianceClass);
            if ((origin.Resources.Deuterium - deuteriumInPayload - deutToLeave) >= lowerPrediction.Fuel && (fuelCapacity == 0 || fuelCapacity >= lowerPrediction.Fuel)) {
                _tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler,
                    $"Insufficient fuel at {speed * 10}% speed ({fleetPrediction.Fuel} fuel needed, {origin.Resources.Deuterium} available, tank capacity {fuelCapacity}). Reducing to {lowerSpeed * 10}% speed ({lowerPrediction.Fuel} fuel needed).");
                fleetPrediction = lowerPrediction;
                flightTime = mission switch {
                    Missions.Deploy => fleetPrediction.Time,
                    Missions.Expedition => (long)Math.Round((double)(2 * fleetPrediction.Time) + 3600, 0, MidpointRounding.ToPositiveInfinity),
                    _ => (long)Math.Round((double)(2 * fleetPrediction.Time), 0, MidpointRounding.ToPositiveInfinity)
                };
                speed = lowerSpeed;
                speedReduced = true;
                break;
            }
        }
    }
    if (!speedReduced) {
        if (fuelCapacity != 0 && fuelCapacity < fleetPrediction.Fuel) {
            _tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler,
                "Unable to send fleet: ships don't have enough fuel capacity, even at the lowest speed!");
            return (int)SendFleetCode.GenericError;
        }
        // The deuterium payload is shrunk to what fits once the reserve and this flight's fuel are set aside, instead of aborting; the game would carry less, not refuse the flight.
        long availableForDeuteriumCargo = Math.Max(0, origin.Resources.Deuterium - deutToLeave - fleetPrediction.Fuel);
        if (payload != null && deuteriumInPayload > availableForDeuteriumCargo) {
            _tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler,
                $"Not enough deuterium to ship {deuteriumInPayload} and still cover {fleetPrediction.Fuel} fuel plus the {deutToLeave} reserve - shipping {availableForDeuteriumCargo} deuterium instead.");
            payload.Deuterium = availableForDeuteriumCargo;
            deuteriumInPayload = availableForDeuteriumCargo;
        } else {
            _tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler,
                "Unable to send fleet: not enough deuterium!");
            return (int)SendFleetCode.NotEnoughDeuterium;
        }
    }
}

bool ignoreSleepForExpeditions =
    mission == Missions.Expedition &&
    (bool)_tbotInstance.InstanceSettings.Expeditions.IgnoreSleep;

if (
    (bool)_tbotInstance.InstanceSettings.SleepMode.Active &&
    DateTime.TryParse((string)_tbotInstance.InstanceSettings.SleepMode.GoToSleep, out DateTime goToSleep) &&
    DateTime.TryParse((string)_tbotInstance.InstanceSettings.SleepMode.WakeUp, out DateTime wakeUp) &&
    !force
)
{
    DateTime time = await _tbotOgameBridge.GetDateTime();

    if (GeneralHelper.ShouldSleep(time, goToSleep, wakeUp)) {
        _tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler,
            "Unable to send fleet: bed time has passed");
        return (int)SendFleetCode.AfterSleepTime;
    }

    if (goToSleep >= wakeUp) wakeUp = wakeUp.AddDays(1);
    if (goToSleep < time) goToSleep = goToSleep.AddDays(1);
    if (wakeUp < time) wakeUp = wakeUp.AddDays(1);

    DateTime returnTime = time.AddSeconds(flightTime);

    if (returnTime >= goToSleep && returnTime <= wakeUp && !ignoreSleepForExpeditions) {
        _tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler,
            "Unable to send fleet: it would come back during sleep time");
        return (int)SendFleetCode.AfterSleepTime;
    }
}
			if (RefusedTargetMemory.AppliesTo(mission) && RefusedTargetMemory.IsRemembered(_tbotInstance.InstanceAlias, destination, DateTime.UtcNow)) {
				_tbotInstance.log(LogLevel.Debug, LogSender.FleetScheduler, $"Skipping {destination}: the game refused this target; it will not be retried until the refusal expires.");
				return (int) SendFleetCode.TargetInvalid;
			}
			_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
			int slotsToLeaveFree = (int) _tbotInstance.InstanceSettings.General.SlotsToLeaveFree;
			if (_tbotInstance.UserData.slots.Free == 0) {
				_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, "Unable to send fleet, no slots available");
				return (int) SendFleetCode.NotEnoughSlots;
			} else if (_tbotInstance.UserData.slots.Free > slotsToLeaveFree || force) {
				if (payload == null)
					payload = new();
				try {
					if (payload.Metal < 0)
						payload.Metal = 0;
					if (payload.Crystal < 0)
						payload.Crystal = 0;
					if (payload.Deuterium < 0)
						payload.Deuterium = 0;
					if (payload.Food < 0)
						payload.Food = 0;
					payload = ApplyResourcePriority(payload, ships, origin, playerClass);
					if (AutoFarmCargoDiagnostics.BlocksDispatch(_tbotInstance)) {
						AutoFarmCargoDiagnostics.Write(_tbotInstance, "dispatch-blocked", origin, new { Mission = mission.ToString(), Ships = ships, Reason = "CargoDiagnostics.BlockFleetDispatch" });
						return (int) SendFleetCode.GenericError;
					}
					Fleet newFleet = await _ogameService.SendFleet(origin, ships, destination, mission, speed, payload);
					if (newFleet == null) {
						_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Unable to send fleet from {origin.Coordinate.ToString()}: no ships to send.");
						return (int) SendFleetCode.GenericError;
					}
					// Copy-on-write instead of Add(): fleets is shared and enumerated by other workers concurrently.
					_tbotInstance.UserData.fleets = _tbotInstance.UserData.fleets.Append(newFleet).ToList();
					_tbotInstance.UserData.BotSentFleetIds.TryAdd(newFleet.ID, 0);
					_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, "Fleet sent successfully!");
					_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
					return newFleet.ID;
				} catch (Exception e) when (RefusedTargetMemory.AppliesTo(mission) && RefusedTargetMemory.IsRefusal(e.Message)) {
					RefusedTargetMemory.Remember(_tbotInstance.InstanceAlias, destination, DateTime.UtcNow, e.Message);
					_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"Fleet cannot be sent to {destination}: {e.Message}");
					return (int) SendFleetCode.TargetInvalid;
				} catch (Exception e) {
					_tbotInstance.log(LogLevel.Error, LogSender.FleetScheduler, $"Unable to send fleet: an exception has occurred: {e.Message}");
					_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Stacktrace: {e.StackTrace}");
					return (int) SendFleetCode.GenericError;
				}
			} else {
				_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, "Unable to send fleet, no slots available");
				return (int) SendFleetCode.NotEnoughSlots;
			}
		}

		public async Task CancelFleet(Fleet fleet) {
			try {
				bool isUnderAttack = await _ogameService.IsUnderAttack();
				if (isUnderAttack) {
					var attacks = await _ogameService.GetAttacks();
					var attacksOnOrigin = attacks
						.Where(a => a.Destination.IsSame(fleet.Origin))
						.OrderByDescending(a => a.ArriveIn)
						.ToList();

					if (attacksOnOrigin.Any()) {
						var lastAttack = attacksOnOrigin.First();
						var currentTime = await _tbotOgameBridge.GetDateTime();
						var currentFleet = _tbotInstance.UserData.fleets.SingleOrDefault(f => f.ID == fleet.ID);
						if (currentFleet != null && currentFleet.ArriveIn > 0) {
							long estimatedReturnSeconds = currentFleet.ArriveIn * 2;

							_tbotInstance.log(LogLevel.Debug, LogSender.FleetScheduler, $"[RECALL-CHECK] Fleet {fleet.ID} would return in ~{estimatedReturnSeconds}s if recalled now");
							_tbotInstance.log(LogLevel.Debug, LogSender.FleetScheduler, $"[RECALL-CHECK] Last attack on {fleet.Origin} arrives in {lastAttack.ArriveIn}s");
							if (estimatedReturnSeconds < lastAttack.ArriveIn) {
								_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"[RECALL-BLOCKED] Fleet {fleet.ID} would return in {estimatedReturnSeconds}s but attack arrives in {lastAttack.ArriveIn}s - DELAYING RECALL!");

								var newRecallDelay = (lastAttack.ArriveIn - estimatedReturnSeconds + (lastAttack.ArriveIn / 100 * 30)) * 1000;
								if (newRecallDelay < 60000) newRecallDelay = 60000;

								_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"[RECALL-RESCHEDULED] New recall in {newRecallDelay/1000}s");

								DisposeAndRemoveTimer($"RecallTimer-{fleet.ID.ToString()}");
                                AddTimer($"RecallTimer-{fleet.ID.ToString()}", new Timer(RetireFleet, fleet, (int)newRecallDelay, Timeout.Infinite));

								if ((bool) _tbotInstance.InstanceSettings.Defender.TelegramMessenger.Active) {
									await _tbotInstance.SendTelegramMessage($"⚠️ Recall delayed! Attack still incoming on {fleet.Origin}. New recall in {newRecallDelay/1000}s");
								}
								return;
							} else {
								_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"[RECALL-OK] Fleet {fleet.ID} return time ({estimatedReturnSeconds}s) is AFTER last attack ({lastAttack.ArriveIn}s) - proceeding with recall");
							}
						}
					}
				}
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"[RECALL-CHECK] Error checking attacks before recall: {e.Message}");
			}

			try {
				await Task.Delay((int) RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));
				_tbotInstance.log(LogLevel.Debug, LogSender.FleetScheduler, $"Recall Fleet with ID: {fleet.ID}");
				await _ogameService.CancelFleet(fleet);
				await Task.Delay((int) RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));
				var updatedFleets = await UpdateFleets();
				lock (_fleetLock) {
					_tbotInstance.UserData.fleets = updatedFleets;
				}
				Fleet recalledFleet = _tbotInstance.UserData.fleets.SingleOrDefault(f => f.ID == fleet.ID) ?? new() { ID = (int) SendFleetCode.GenericError };
				if (recalledFleet.ID == (int) SendFleetCode.GenericError) {
					_tbotInstance.log(LogLevel.Error, LogSender.FleetScheduler, "Unable to recall fleet: an unknon error has occurred, already recalled ?.");
				} else {
					_tbotInstance.log(LogLevel.Information, LogSender.FleetScheduler, $"Fleet recalled. Arrival time: {recalledFleet.BackTime.ToString()}");
					if ((bool) _tbotInstance.InstanceSettings.Defender.TelegramMessenger.Active) {
						await _tbotInstance.SendTelegramMessage($"Fleet recalled. Arrival time: {recalledFleet.BackTime.ToString()}");
					}
					return;
				}
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Error, LogSender.FleetScheduler, $"Unable to recall fleet: an exception has occurred: {e.Message}");
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Stacktrace: {e.StackTrace}");
				return;
			} finally {
				DisposeAndRemoveTimer($"RecallTimer-{fleet.ID.ToString()}");
}
		}
		public async Task<List<Fleet>> UpdateFleets() {
			try {
				return await _ogameService.GetFleets();
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Debug, LogSender.Tbot, $"UpdateFleets() Exception: {e.Message}");
				_tbotInstance.log(LogLevel.Warning, LogSender.Tbot, $"Stacktrace: {e.StackTrace}");
				// On a transient failure the last known fleets are returned, so no worker believes nothing is in flight until the next successful poll.
				return _tbotInstance.UserData.fleets ?? new();
			}
		}

		// Ids of the fleets AutoFleetSave scheduled a recall for, kept on disk. Recalling by mission type alone would also catch a Deploy ordered from Telegram or sent by another worker.
		private readonly object _fleetSaveIdsLock = new();
		private readonly HashSet<int> _landedAlerted = new();
		private string FleetSaveIdsPath => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_tbotInstance.InstanceSettingsPath)) ?? ".", "data", $"fleetsave_ids_{_tbotInstance.InstanceAlias}.json");

}
}
