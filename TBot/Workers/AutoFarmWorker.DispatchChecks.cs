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
	// Checks before the AutoFarm attack dispatch (ScanOnly, empty queue, cargo ship), taken out of Execute.
	public partial class AutoFarmWorker {
		private bool CanDispatchAttacks(List<FarmTarget> attackTargets, Buildables configuredCargoType) {
		bool scanOnly = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly")
			&& (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly;
		if (scanOnly) {
			// ScanOnly classifies every report but never dispatches a cargo attack, while still honoring the normal cache.
			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
				$"ScanOnly=true: {attackTargets.Count()} target(s) currently classified as attack-pending, not dispatched.");
			return false;
		}

		// There is no wait for a full sweep of the ScanRange: the scan stops by itself once the qualifying targets fill the attack slots, so attacking has to follow right away.

		if (attackTargets.Count() > 0) {
			var resourceAmount = new Resources();
			attackTargets.ForEach(target => resourceAmount = resourceAmount.Sum(target.Report.Loot(_tbotInstance.UserData.userInfo.Class)));
			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Attacking suitable farm targets... (Estimated total profit: {resourceAmount.TransportableResources})");
		} else {
			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, "No suitable targets found.");
			return false;
		}

		Buildables cargoShip = configuredCargoType;
		if (cargoShip == Buildables.Null) {
			_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, "Unable to send attack: cargoShip is Null");
			return false;
		}
		if (cargoShip == Buildables.EspionageProbe && _tbotInstance.UserData.serverData.ProbeCargo == 0) {
			_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, "Unable to send attack: cargoShip set to EspionageProbe, but this universe does not have probe cargo.");
			return false;
		}
			return true;
		}
	}
}
