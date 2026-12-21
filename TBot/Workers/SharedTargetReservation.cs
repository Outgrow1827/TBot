using System;
using TBot.Common.Logging;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using Tbot.Services;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	public class SharedTargetReservation {
		private readonly ITBotMain _tbotInstance;
		private readonly ICalculationService _calculationService;
		private readonly Func<string> _getSharedFarmStatePath;
		private readonly Func<string> _sharedBotName;

		public SharedTargetReservation(ITBotMain tbotInstance, ICalculationService calculationService, Func<string> getSharedFarmStatePath, Func<string> sharedBotName) {
			_tbotInstance = tbotInstance;
			_calculationService = calculationService;
			_getSharedFarmStatePath = getSharedFarmStatePath;
			_sharedBotName = sharedBotName;
		}

		// True when this account may attack the target: nobody else holds it. A short claim covers the dispatch; ConfirmSharedAttack extends it to the return of the fleet.
		public bool TryClaimSharedTarget(Coordinate coordinate) {
			try {
				string path = _getSharedFarmStatePath();
				if (path == null)
					return true;
				if (SharedFarmState.TryClaimAttackAtomic(path, coordinate, _sharedBotName(), DateTime.UtcNow.AddMinutes(10)))
					return true;
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping {coordinate}: another account holds this target.");
				return false;
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Shared farm state unavailable, attacking without coordination: {e.Message}");
				return true;
			}
		}

		public void ConfirmSharedAttack(Celestial origin, Coordinate destination, Ships ships, decimal speed) {
			try {
				string path = _getSharedFarmStatePath();
				if (path == null)
					return;
				var prediction = _calculationService.CalcFleetPrediction(origin.Coordinate, destination, ships, Missions.Attack, speed, _tbotInstance.UserData.researches, _tbotInstance.UserData.serverData, origin.LFBonuses, _tbotInstance.UserData.userInfo.Class, _tbotInstance.UserData.allianceClass);
				SharedFarmState.TryClaimAttackAtomic(path, destination, _sharedBotName(), DateTime.UtcNow.AddSeconds(2 * prediction.Time + 300));
				SharedFarmState.MarkAttackSentAtomic(path, destination, _sharedBotName());
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Unable to record the attack in the shared farm state: {e.Message}");
			}
		}
	}
}
