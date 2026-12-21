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
	// Bookkeeping at the end of a full AutoFarm scan sweep, taken out of RunScanPhase unchanged.
	public partial class AutoFarmWorker {
		private void FinishFullScan(ScanCycleState scan) {
		SaveScanCursor(0, 0, 0);
		 scan.FinishedFullScan = true;

		 if (!_tbotInstance.UserData.autoFarmFullScanCompleted) {
			 _tbotInstance.UserData.autoFarmFullScanCompleted = true;
			 _stateStore.MarkFullScanCompleted(DateTime.UtcNow);
			 _tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
				 "First full sweep of all configured ScanRange systems completed - attacks will now be dispatched.");
		 }

		 _tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
				"Full scan cycle completed, resetting scan position for next cycle");

                              if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "StopAfterFullScan") &&
                               (bool)_tbotInstance.InstanceSettings.AutoFarm.StopAfterFullScan) {

			 _tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
			"StopAfterFullScan=true -> Full scan completed. Attacks will be processed before AutoFarm stops.");
		 }
		}
	}
}
