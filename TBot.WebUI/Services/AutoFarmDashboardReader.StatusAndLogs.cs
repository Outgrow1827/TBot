using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json.Linq;
using Tbot.Common.Settings;
using TBot.Ogame.Infrastructure.Enums;
using TBot.WebUI.Models;

namespace TBot.WebUI.Services {
	// Dashboard reader: scan, worker and slot status, log reading and log rows.
	public partial class AutoFarmDashboardReader {
		private static AutoFarmScanStatus BuildScanStatus(AutoFarmDashboardStorage storage, DashboardSettings settings, AutoFarmScanCursorRow? cursor, DateTime? lastObserved) {
			var scanned = storage.ScanMap.Count(cell =>
				settings.Ranges.Any(range => range.Galaxy == cell.Galaxy && cell.System >= range.StartSystem && cell.System <= range.EndSystem));
			var total = settings.Ranges.Sum(range => Math.Max(0, range.EndSystem - range.StartSystem + 1));
			return new AutoFarmScanStatus {
				CursorGalaxy = cursor?.Galaxy ?? 0,
				CursorSystem = cursor?.System ?? 0,
				CursorUpdatedAtUtc = cursor?.UpdatedAtUtc,
				CachedSystems = storage.CachedSystemCount,
				ScannedSystemsInRange = scanned,
				TotalSystemsInRange = total,
				ProgressPercent = total == 0 ? 0 : Math.Min(100, (int)Math.Round(scanned * 100d / total))
			};
		}

		private static AutoFarmWorkerStatus BuildWorkerStatus(List<LogRecord> logs) {
			var autoFarmLogs = logs.Where(log => log.Sender.Equals("AutoFarm", StringComparison.OrdinalIgnoreCase)).ToList();
			var last = autoFarmLogs.LastOrDefault();
			var lastExecution = autoFarmLogs.LastOrDefault(log => log.Message.Contains("Running autofarm", StringComparison.OrdinalIgnoreCase));
			var next = autoFarmLogs.LastOrDefault(log => log.Message.Contains("Next autofarm check at", StringComparison.OrdinalIgnoreCase));
			DateTime? nextExecution = next == null ? null : ParseNextExecution(next.Message);

			var state = "Unknown";
			if (last != null) {
				if (last.Message.Contains("not enabled by settings", StringComparison.OrdinalIgnoreCase))
					state = "Disabled";
				else if (IsError(last))
					state = "Error";
				else if (DateTime.UtcNow - last.DateTimeUtc.ToUniversalTime() <= TimeSpan.FromMinutes(5))
					state = "Active";
				else
					state = "Stale";
			}

			return new AutoFarmWorkerStatus {
				State = state,
				LastExecutionUtc = lastExecution?.DateTimeUtc.ToUniversalTime(),
				LastActivityUtc = last?.DateTimeUtc.ToUniversalTime(),
				NextExecutionUtc = nextExecution?.ToUniversalTime(),
				NextExecutionText = nextExecution.HasValue ? nextExecution.Value.ToString("yyyy-MM-dd HH:mm:ss") : "Unknown"
			};
		}

		private static AutoFarmSlotStatus BuildSlotStatus(List<LogRecord> logs, int configuredMaxSlots) {
			var autoFarmLogs = logs.Where(log => log.Sender.Equals("AutoFarm", StringComparison.OrdinalIgnoreCase)).ToList();
			int? maxSlots = configuredMaxSlots > 0 ? configuredMaxSlots : null;
			int? usedSlots = null;
			int? availableSlots = null;
			foreach (var log in autoFarmLogs) {
				var match = SlotBudget.Match(log.Message);
				if (match.Success) {
					availableSlots = int.Parse(match.Groups["available"].Value, CultureInfo.InvariantCulture);
					usedSlots = int.Parse(match.Groups["used"].Value, CultureInfo.InvariantCulture);
					maxSlots = int.Parse(match.Groups["max"].Value, CultureInfo.InvariantCulture);
					continue;
				}

				match = ExhaustedBudget.Match(log.Message);
				if (match.Success) {
					usedSlots = int.Parse(match.Groups["used"].Value, CultureInfo.InvariantCulture);
					maxSlots = int.Parse(match.Groups["max"].Value, CultureInfo.InvariantCulture);
					availableSlots = 0;
				}
			}

			var lastExecution = autoFarmLogs.LastOrDefault(log => log.Message.Contains("Running autofarm", StringComparison.OrdinalIgnoreCase));
			var afterExecution = lastExecution == null ? new List<LogRecord>() : logs.Where(log => log.DateTimeUtc >= lastExecution.DateTimeUtc).ToList();
			var latestReportProcessing = afterExecution.LastOrDefault(log => log.Message.Contains("Processing espionage reports", StringComparison.OrdinalIgnoreCase));
			var probes = afterExecution.Count(log => log.Sender.Equals("FleetScheduler", StringComparison.OrdinalIgnoreCase) && log.Message.Contains("Mission: Spy", StringComparison.OrdinalIgnoreCase));
			if (latestReportProcessing != null && latestReportProcessing.DateTimeUtc > (lastExecution?.DateTimeUtc ?? DateTime.MinValue))
				probes = 0;

			var attacks = afterExecution.Count(log => log.Sender.Equals("FleetScheduler", StringComparison.OrdinalIgnoreCase) && log.Message.Contains("Mission: Attack", StringComparison.OrdinalIgnoreCase));
			return new AutoFarmSlotStatus {
				MaxSlots = maxSlots,
				UsedSlots = usedSlots,
				AvailableSlots = availableSlots,
				ProbesInFlight = probes,
				AttacksInFlight = attacks
			};
		}

		private static List<LogRecord> ReadLogs() {
			var result = new List<LogRecord>();
			var logsPath = string.IsNullOrWhiteSpace(SettingsService.LogsPath)
				? Path.Combine(AppContext.BaseDirectory, "log")
				: SettingsService.LogsPath;
			var filePath = Path.Combine(logsPath, $"TBot{DateTime.Now:yyyyMMdd}.csv");
			if (!File.Exists(filePath))
				return result;

			try {
				using var file = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
				using var stream = new StreamReader(file, Encoding.Default);
				using var csv = new CsvReader(stream, CultureInfo.InvariantCulture);
				foreach (var entry in csv.GetRecords<LogEntry>()) {
					if (!DateTime.TryParse(entry.datetime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var localTime))
						continue;
					result.Add(new LogRecord(entry.type ?? "", entry.sender ?? "", localTime, entry.message ?? ""));
				}
			} catch {
				return new List<LogRecord>();
			}

			return result.OrderBy(log => log.DateTimeUtc).ToList();
		}

		private static List<AutoFarmLogRow> ToLogRows(IEnumerable<LogRecord> logs) {
			return logs.Select(log => new AutoFarmLogRow {
				Level = log.Level,
				Sender = log.Sender,
				DateTimeUtc = log.DateTimeUtc.ToUniversalTime(),
				Message = log.Message,
				CopyText = $"[{log.DateTimeUtc:yyyy-MM-dd HH:mm:ss zzz}] [{log.Sender}] [{log.Level}] {log.Message}"
			}).ToList();
		}
	}
}
