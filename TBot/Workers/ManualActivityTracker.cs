using System;
using System.Collections.Generic;
using System.Linq;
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
	// Detects attacks and espionage done by hand and records them; moved out of AutoFarmWorker without changing the logic.
	public class ManualActivityTracker {
		private readonly ITBotMain _tbotInstance;

		public ManualActivityTracker(ITBotMain tbotInstance) {
			_tbotInstance = tbotInstance;
		}

	// Manual activity log, gated by AutoFarm.Blacklist.ProcessAllReports: attacks and espionage done by hand are warned about and appended to a csv.
		private bool IsManualActivityLogEnabled() =>
			SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist")
				&& SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ProcessAllReports")
				&& (bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.ProcessAllReports;

		private class ManualActivitySeenState {
			public List<int> FleetIds { get; set; } = new();
			public List<int> ReportIds { get; set; } = new();
		}

		private string ManualActivityPath(string fileName) =>
			System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_tbotInstance.InstanceSettingsPath)) ?? ".", "data", fileName);
		private string ManualActivitySeenStatePath => ManualActivityPath($"manual_activity_seen_{_tbotInstance.InstanceAlias}.json");
		private string ManualActivityCsvPath => ManualActivityPath($"manual_activity_{_tbotInstance.InstanceAlias}.csv");

		private bool _manualActivityStateLoaded;
		private HashSet<int> _seenFleetIds = new();
		private HashSet<int> _seenReportIds = new();

		private void LoadManualActivitySeenState() {
			if (_manualActivityStateLoaded)
				return;
			_manualActivityStateLoaded = true;
			try {
				if (System.IO.File.Exists(ManualActivitySeenStatePath)) {
					var state = Newtonsoft.Json.JsonConvert.DeserializeObject<ManualActivitySeenState>(System.IO.File.ReadAllText(ManualActivitySeenStatePath));
					if (state != null) {
						_seenFleetIds = new HashSet<int>(state.FleetIds);
						_seenReportIds = new HashSet<int>(state.ReportIds);
					}
				}
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Unable to load manual activity state, starting fresh: {e.Message}");
			}
		}

		private void SaveManualActivitySeenState() {
			if (!_manualActivityStateLoaded)
				return;
			try {
				System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ManualActivitySeenStatePath));
				// Server ids grow over time, so the highest values are the most recent ones.
				const int maxTracked = 5000;
				var state = new ManualActivitySeenState {
					FleetIds = _seenFleetIds.OrderByDescending(id => id).Take(maxTracked).ToList(),
					ReportIds = _seenReportIds.OrderByDescending(id => id).Take(maxTracked).ToList(),
				};
				System.IO.File.WriteAllText(ManualActivitySeenStatePath, Newtonsoft.Json.JsonConvert.SerializeObject(state));
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Unable to save manual activity state: {e.Message}");
			}
		}

		private void AppendManualActivityCsv(string type, string from, string to, string details) {
			try {
				System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ManualActivityCsvPath));
				bool isNew = !System.IO.File.Exists(ManualActivityCsvPath);
				using var writer = new System.IO.StreamWriter(ManualActivityCsvPath, append: true, System.Text.Encoding.UTF8);
				if (isNew)
					writer.WriteLine("Timestamp,Type,From,To,Details");
				string Escape(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
				writer.WriteLine($"{DateTime.UtcNow:O},{Escape(type)},{Escape(from)},{Escape(to)},{Escape(details)}");
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Unable to write manual activity csv: {e.Message}");
			}
		}

		// Manual attacks and espionage: any outgoing Attack/Spy fleet whose id the bot never sent, taken from the fleet list the cycle already fetched.
		public void DetectManualActivityFleets(List<Fleet> fleets) {
			if (!IsManualActivityLogEnabled() || fleets == null)
				return;
			LoadManualActivitySeenState();
			foreach (var fleet in fleets.Where(f => !f.ReturnFlight && (f.Mission == Missions.Attack || f.Mission == Missions.Spy || f.Mission == Missions.FederalAttack)).ToList()) {
				if (!_seenFleetIds.Add(fleet.ID) || _tbotInstance.UserData.BotSentFleetIds.ContainsKey(fleet.ID))
					continue;
				string type = fleet.Mission == Missions.Spy ? "Manual Espionage (fleet)" : "Manual Attack";
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"{type} detected: {fleet.Origin} -> {fleet.Destination} ({fleet.Ships})");
				AppendManualActivityCsv(type, fleet.Origin?.ToString(), fleet.Destination?.ToString(), fleet.Ships?.ToString());
			}
			SaveManualActivitySeenState();
		}

		// Manual espionage reports: the game gives no fleet id for a report, so a report on a coordinate that is not an AutoFarm target counts as manual.
		public void DetectManualActivityReport(EspionageReportSummary summary) {
			if (!IsManualActivityLogEnabled())
				return;
			LoadManualActivitySeenState();
			if (!_seenReportIds.Add(summary.ID))
				return;
			if (summary.Target != null && _tbotInstance.UserData.farmTargets.Any(t => t.HasCoords(summary.Target)))
				return;
			_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Manual Espionage detected: report on {summary.Target} from {summary.From}");
			AppendManualActivityCsv("Manual Espionage (report)", summary.From, summary.Target?.ToString(), $"LootPercentage={summary.LootPercentage}");
		}
	}
}
