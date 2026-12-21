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
	// Checks right before one AutoFarm attack (live inactivity recheck, report age, shared reservation, combat fleet), taken out of Execute unchanged.
	public partial class AutoFarmWorker {
		private async Task<(bool Proceed, Ships AttackingShips, Ships CombatShipsNeeded, Resources PredictedDebris)> CheckAttackPreflight(FarmTarget target, Buildables cargoShip, Celestial fromCelestial, Ships attackingShips) {
			// The report backing this target can be many minutes old by the time the loop reaches it, so a fresh galaxy scan decides: an active or inconclusive recheck aborts the attack.
			var targetCoord = target.Celestial.Coordinate;
			var isInactive = await _universeViewChecker.IsStillInactiveLive(targetCoord, (target.Celestial as Planet)?.Player?.ID);
			if (isInactive != true) {
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Aborting attack on {targetCoord}: {(isInactive == false ? "player is ACTIVE per live recheck" : "live recheck was inconclusive")} (report is stale).");
				_tbotInstance.UserData.farmTargets.Remove(target);
				return (false, attackingShips, default, default);
			}

			// The live recheck only covers the player's activity, not defenses, so the report age is capped at MaxReportAgeMinutesForAttack (default 120) and a stale one is requeued for a fresh probe.
			int maxReportAgeMinutesForAttack = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm, "MaxReportAgeMinutesForAttack", 120);
			var dispatchNow = await _tbotOgameBridge.GetDateTime();
			var reportAge = dispatchNow - target.Report.Date;
			if (reportAge.TotalMinutes > maxReportAgeMinutesForAttack) {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
					$"Aborting attack on {targetCoord}: espionage report is {reportAge.TotalMinutes:F0}min old (max {maxReportAgeMinutesForAttack}min) - defenses may have changed since. Requesting a fresh probe.");
				target.State = FarmState.ProbesPending;
				target.Report = null;
				return (false, attackingShips, default, default);
			}

			if (!SharedTargetReservation.TryClaimSharedTarget(target.Celestial.Coordinate))
				return (false, attackingShips, default, default);
			bool isUsingProbesForDefenceCheck = cargoShip == Buildables.EspionageProbe && _tbotInstance.UserData.serverData.ProbeCargo == 1;
			// The combat ships from the simulation are kept in their own variable, because the cargo retry loop rebuilds attackingShips and would drop them, sending pure cargo against a defended planet.
			Ships combatShipsNeeded = new();
			Resources predictedDebris = new();
			if (!target.Report.IsDefenceless(isUsingProbesForDefenceCheck)) {
				if (!TryGetAcceptableCombatFleet(target.Report, fromCelestial.Ships, out Ships combatShips, out _, out predictedDebris)) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping defended target {target.Celestial.Coordinate}: no acceptable combat fleet available at {fromCelestial}.");
					return (false, attackingShips, default, default);
				}
				foreach (var type in GetAllowedFarmCombatShips()) {
					long qty = combatShips.GetAmount(type);
					if (qty > 0) {
						attackingShips = attackingShips.Add(type, qty);
						combatShipsNeeded = combatShipsNeeded.Add(type, qty);
					}
				}
			}
			return (true, attackingShips, combatShipsNeeded, predictedDebris);
		}
	}
}
