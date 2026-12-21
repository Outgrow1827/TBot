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
	// Fleet scheduler: registered fleetsave ids and pending recalls.
	public partial class FleetScheduler {
		private HashSet<int> LoadFleetSaveIds() {
			lock (_fleetSaveIdsLock) {
				try {
					return System.IO.File.Exists(FleetSaveIdsPath)
						? new HashSet<int>(Newtonsoft.Json.JsonConvert.DeserializeObject<List<int>>(System.IO.File.ReadAllText(FleetSaveIdsPath)) ?? new List<int>())
						: new HashSet<int>();
				} catch (Exception e) {
					_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Unable to read the fleetsave id list: {e.Message}");
					return new HashSet<int>();
				}
			}
		}

		private void RememberFleetSaveId(int fleetId) {
			lock (_fleetSaveIdsLock) {
				try {
					var ids = LoadFleetSaveIdsUnlocked();
					ids.Add(fleetId);
					// Server ids grow over time, so the highest values are the most recent.
					System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FleetSaveIdsPath));
					System.IO.File.WriteAllText(FleetSaveIdsPath, Newtonsoft.Json.JsonConvert.SerializeObject(ids.OrderByDescending(id => id).Take(200).ToList()));
				} catch (Exception e) {
					_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, $"Unable to save the fleetsave id list: {e.Message}");
				}
			}
		}

		private HashSet<int> LoadFleetSaveIdsUnlocked() =>
			System.IO.File.Exists(FleetSaveIdsPath)
				? new HashSet<int>(Newtonsoft.Json.JsonConvert.DeserializeObject<List<int>>(System.IO.File.ReadAllText(FleetSaveIdsPath)) ?? new List<int>())
				: new HashSet<int>();

		// The RecallTimer scheduled by AutoFleetSave lives only in this process' memory: if the bot restarts while a fleetsaved fleet is in flight, nobody recalls it and it lands unprotected. Called every Defender cycle, it rebuilds the missing timer for the fleets recorded in the fleetsave id list.
		public async Task ReconcilePendingRecalls() {
			if (!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.SleepMode, "AutoFleetSave") ||
				!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.SleepMode.AutoFleetSave, "Recall") ||
				!(bool) _tbotInstance.InstanceSettings.SleepMode.AutoFleetSave.Recall)
				return;
			var fleetSaveIds = LoadFleetSaveIds();
			var candidates = _tbotInstance.UserData.fleets
				.Where(f => fleetSaveIds.Contains(f.ID) && !f.ReturnFlight && !ContainsTimer($"RecallTimer-{f.ID}"))
				.ToList();
			if (!candidates.Any())
				return;

			DateTime now = await _tbotOgameBridge.GetDateTime();
			foreach (var fleet in candidates) {
				if (fleet.ArrivalTime <= now) {
					// The recall window passed while the bot was down; guessing a follow-up action could pick the wrong destination, so it is only raised, once per fleet.
					if (!_landedAlerted.Add(fleet.ID))
						continue;
					_tbotInstance.log(LogLevel.Critical, LogSender.FleetScheduler,
						$"Fleet {fleet.ID} ({fleet.Mission}) landed at {fleet.Destination} without ever being recalled; the bot was likely down during its flight. Check it manually.");
					await _tbotInstance.SendTelegramMessage($"Fleet {fleet.ID} landed at {fleet.Destination} without ever being recalled (the bot was likely down during its flight). Check it manually.");
					continue;
				}

				double remainingMs = (fleet.ArrivalTime - now).TotalMilliseconds;
				double interval = (remainingMs / 2) + RandomizeHelper.CalcRandomInterval(IntervalType.AMinuteOrTwo);
				if (interval <= 0 || interval >= remainingMs)
					interval = Math.Max(1000, remainingMs / 2);

				AddTimer($"RecallTimer-{fleet.ID}", new Timer(RetireFleet, fleet, (long) interval, Timeout.Infinite));
				_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler,
					$"Recovered the missing recall timer for fleet {fleet.ID} to {fleet.Destination}: will recall in {TimeSpan.FromMilliseconds(interval)}.");
				await _tbotInstance.SendTelegramMessage($"Recall of fleet {fleet.ID} (to {fleet.Destination}) recovered after a bot restart; it will be recalled in {TimeSpan.FromMilliseconds(interval):hh\\:mm\\:ss}.");
			}
		}
		public async void RetireFleet(object fleet) {
			try {
				await CancelFleet((Fleet)fleet);
			} catch (Exception ex) {
				_tbotInstance?.log(LogLevel.Error, LogSender.FleetScheduler, $"RetireFleet callback failed: {ex.Message}");
			}
		}
	}
}
