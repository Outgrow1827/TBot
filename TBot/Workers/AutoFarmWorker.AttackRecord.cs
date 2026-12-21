using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TBot.Common.Logging;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using Tbot.Services;
using System.Threading;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	// Bookkeeping after an AutoFarm attack fleet was sent: report mapping, state store, shared reservation and recyclers, taken out of DispatchAttack unchanged.
	public partial class AutoFarmWorker {
		private async Task RecordSentAttack(FarmTarget target, Resources loot, Celestial fromCelestial, Ships attackingShips, decimal speed, Resources predictedDebris, int fleetId, int throttlingDelayMs) {
			_pendingCombatReports[fleetId] = target.Celestial.Coordinate;
			await RecordFarmedPlayer(target);
			await ClearCachedResources(target.Celestial.Coordinate);
			_tbotInstance.UserData.farmTargets.Remove(target);
			target.State = FarmState.AttackSent;
			target.ConsumedReportId = target.Report?.ID > 0 ? target.Report.ID : target.ConsumedReportId;
			if (target.Report?.ID > 0) {
				try {
					await DeleteReportUnlessDefended(target.Report);
				} catch (Exception e) {
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Unable to delete consumed espionage report {target.Report.ID}: {e.Message}");
				}
			}
			_tbotInstance.UserData.farmTargets.Add(target);
			if (!_stateStore.RecordAttack(target, loot, DateTime.UtcNow, fromCelestial.Coordinate, Missions.Attack.ToString()))
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
					$"Attack sent to {target.Celestial.Coordinate}, but it could not be recorded in the AutoFarm database.");
			PersistTargets();
			SharedTargetReservation.ConfirmSharedAttack(fromCelestial, target.Celestial.Coordinate, attackingShips, speed);
			await ScheduleRecyclersForAttack(fromCelestial, target.Celestial.Coordinate, predictedDebris, fleetId);
			// Adaptive throttling delay between fleet sends
			if (!_ct.IsCancellationRequested)
				await Task.Delay(throttlingDelayMs, _ct);
		}
	}
}
