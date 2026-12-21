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
	// Dashboard reader: settings, parsing helpers and database checks.
	public partial class AutoFarmDashboardReader {
		private static DashboardSettings ReadSettings(string instanceAlias) {
			var settings = new DashboardSettings();
			try {
				var globalPath = SettingsService.GlobalSettingsPath;
				if (string.IsNullOrWhiteSpace(globalPath) || !File.Exists(globalPath))
					globalPath = Path.Combine(AppContext.BaseDirectory, "settings.json");
				var global = JObject.Parse(File.ReadAllText(globalPath));
				var instancePath = ResolveInstanceSettingsPath(global, instanceAlias, Path.GetDirectoryName(globalPath));
				if (!File.Exists(instancePath))
					return settings;
				var instance = JObject.Parse(File.ReadAllText(instancePath));
				var general = instance["General"] as JObject;
				settings.Host = general?.Value<string>("Host");
				settings.Port = general?.Value<string>("Port");

				var autoFarm = instance["AutoFarm"] as JObject;
				if (autoFarm == null)
					return settings;

				settings.MaxSlots = autoFarm.Value<int?>("MaxSlots") ?? 0;
				settings.SystemDataDays = Math.Max(1, autoFarm.Value<int?>("DaysToKeepOldSystemData") ?? 7);
				settings.EmptySystemCooldownDays = Math.Max(1, autoFarm.Value<int?>("EmptySystemCooldownDays") ?? 30);
				foreach (var range in autoFarm["ScanRange"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>()) {
					var galaxy = range.Value<int?>("Galaxy");
					var start = range.Value<int?>("StartSystem");
					var end = range.Value<int?>("EndSystem");
					if (galaxy.HasValue && start.HasValue && end.HasValue)
						settings.Ranges.Add(new DashboardRange(galaxy.Value, Math.Min(start.Value, end.Value), Math.Max(start.Value, end.Value)));
				}
			} catch {
				return settings;
			}
			return settings;
		}

		private static string ResolveInstanceSettingsPath(JObject global, string instanceAlias, string? globalDirectory) {
			foreach (var instance in global["Instances"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>()) {
				if (!string.Equals(instance.Value<string>("Alias"), instanceAlias, StringComparison.OrdinalIgnoreCase))
					continue;
				var configured = instance.Value<string>("Settings");
				if (string.IsNullOrWhiteSpace(configured))
					break;
				return Path.IsPathRooted(configured) ? configured : Path.GetFullPath(Path.Combine(globalDirectory ?? AppContext.BaseDirectory, configured));
			}
			return Path.Combine(AppContext.BaseDirectory, "instance_settings.json");
		}

		private static DateTime? ParseNextExecution(string message) {
			const string marker = "Next autofarm check at ";
			var start = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
			if (start < 0)
				return null;
			start += marker.Length;
			var end = message.IndexOf(" (", start, StringComparison.Ordinal);
			var value = end > start ? message[start..end] : message[start..];
			return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed) ? parsed : null;
		}

		private static bool IsError(LogRecord log) => log.Level.Equals("Error", StringComparison.OrdinalIgnoreCase) || log.Level.Equals("Warning", StringComparison.OrdinalIgnoreCase) || log.Message.Contains("Exception", StringComparison.OrdinalIgnoreCase);

		private static bool IsAutoFarmLog(LogRecord log) => log.Sender.Equals("AutoFarm", StringComparison.OrdinalIgnoreCase) && !IsAdminLifecycleLine(log.Message);

		// WorkerBase's own Starting/Restarting/Closing lines are plumbing already summarized by the status panel.
		private static bool IsAdminLifecycleLine(string message) {
			// Contains, not StartsWith: the stored message carries a "[Player@Server] " account prefix.
			return message.Contains("Starting Worker \"", StringComparison.OrdinalIgnoreCase)
				|| message.Contains("Restarting Worker \"", StringComparison.OrdinalIgnoreCase)
				|| message.Contains("Closing Worker \"", StringComparison.OrdinalIgnoreCase)
				|| (message.Contains("Worker \"", StringComparison.OrdinalIgnoreCase) && message.Contains("closed!", StringComparison.OrdinalIgnoreCase))
				|| message.Contains("not enabled by settings", StringComparison.OrdinalIgnoreCase);
		}

		private static string? ExtractCoordinate(string message) {
			var match = CoordinatePattern.Match(message ?? string.Empty);
			return match.Success ? $"[{NormalizeCoordinateType(match.Groups["type"].Value)}:{match.Groups["galaxy"].Value}:{match.Groups["system"].Value}:{match.Groups["position"].Value}]" : null;
		}

		private static string NormalizeCoordinateType(string type) => type.Equals("M", StringComparison.OrdinalIgnoreCase) ? "M" : "P";

		private static JObject? TryParseReport(string json) {
			try { return JObject.Parse(json); } catch { return null; }
		}

		private static DateTime? ParseDate(string? value) {
			return string.IsNullOrWhiteSpace(value) || !DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
				? null
				: parsed.ToUniversalTime();
		}

		private static string GetStateName(int state) => Enum.IsDefined(typeof(FarmState), state) ? ((FarmState)state).ToString() : "Unknown";

		private static string FormatCoordinate(int galaxy, int system, int position, int celestialType) {
			var code = (Celestials)celestialType == Celestials.Moon ? "M" : "P";
			return $"[{code}:{galaxy}:{system}:{position}]";
		}

		private static string GetDatabasePath(string instanceAlias) {
			return Path.Combine(AppContext.BaseDirectory, "data", Path.GetFileName($"autofarm_{instanceAlias}.db"));
		}

		private static async Task<(long InUse, long Total)?> ReadLiveSlots(string? host, string? port) {
			if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(port))
				return null;

			try {
				var response = await Http.GetAsync($"http://{host}:{port}/bot/fleets/slots");
				if (!response.IsSuccessStatusCode)
					return null;

				var envelope = JObject.Parse(await response.Content.ReadAsStringAsync());
				var result = (envelope["Result"] as JObject) ?? (envelope["result"] as JObject);
				if (result == null)
					return null;

				return (result.Value<long?>("InUse") ?? 0, result.Value<long?>("Total") ?? 0);
			} catch {
				return null;
			}
		}

		private static bool HasTable(SqliteConnection connection, string tableName) {
			using var command = connection.CreateCommand();
			command.CommandText = "SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name);";
			command.Parameters.AddWithValue("$name", tableName);
			return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
		}

		private static bool HasColumn(SqliteConnection connection, string tableName, string columnName) {
			using var command = connection.CreateCommand();
			command.CommandText = $"PRAGMA table_info([{tableName}]);";
			using var reader = command.ExecuteReader();
			while (reader.Read())
				if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
					return true;
			return false;
		}

		private sealed class LogEntry {
			public string type { get; set; } = string.Empty;
			public string sender { get; set; } = string.Empty;
			public string datetime { get; set; } = string.Empty;
			public string message { get; set; } = string.Empty;
		}
	}
}
