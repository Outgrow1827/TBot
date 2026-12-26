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
	// Dashboard reader: why a target is not attacked, and the blacklist.
	public partial class AutoFarmDashboardReader {
		// Cargo refusals name their own target; without it the last 'Attacking target' line is used.
		private static readonly Regex ExplicitTarget = new(@"for target (?<coord>\[[^\]]+\])", RegexOptions.Compiled);

		private static Dictionary<string, string> BuildTargetReasons(List<LogRecord> logs) {
			var reasons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			string? currentAttackTarget = null;
			foreach (var log in logs.Where(log => log.Sender.Equals("AutoFarm", StringComparison.OrdinalIgnoreCase))) {
				var coordinate = ExtractCoordinate(log.Message);
				if (log.Message.Contains("Attacking target", StringComparison.OrdinalIgnoreCase) && coordinate != null)
					currentAttackTarget = coordinate;

				if (log.Message.Contains("Insufficient", StringComparison.OrdinalIgnoreCase)) {
					var explicitTarget = ExplicitTarget.Match(log.Message);
					var key = explicitTarget.Success ? ExtractCoordinate(explicitTarget.Groups["coord"].Value) : currentAttackTarget;
					if (key != null) {
					var cargo = RequiredCargo.Match(log.Message);
					reasons[key] = cargo.Success
						? $"Blocked: {cargo.Groups["amount"].Value.Trim()} {cargo.Groups["ship"].Value} required"
						: "Blocked: insufficient fleet capacity";
					}
				}

				if (log.Message.Contains("Ignoring previously handled non-actionable espionage report", StringComparison.OrdinalIgnoreCase) && coordinate != null)
					reasons[coordinate] = "Report already processed";

				if (coordinate != null && log.Message.Contains("No origin celestial available", StringComparison.OrdinalIgnoreCase))
					reasons[coordinate] = "No suitable origin";

				if (coordinate != null && log.Message.Contains("Attack dispatch failed", StringComparison.OrdinalIgnoreCase))
					reasons[coordinate] = "Attack dispatch failed";
			}
			return reasons;
		}

		private static (string Label, string Detail) ResolveTargetReason(string state, string coordinate, int reportId, int? consumedReportId, ISet<int> consumedReportIds, Dictionary<string, BlacklistEntry> blacklist, Dictionary<string, string> logReasons) {
			// A target that was blocked earlier and attacked later must show the attack, not the stale log reason.
			if (state == "AttackSent")
				return ("Attack sent", "Fleet dispatch was recorded");
			if (logReasons.TryGetValue(coordinate, out var loggedReason))
				return (loggedReason, "Taken from the latest AutoFarm log");
			if (blacklist.TryGetValue(coordinate, out var entry))
				return ($"Blacklisted until {entry.ExpiresAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}", $"Reason: {entry.Reason}");
			if (reportId > 0 && ((consumedReportId.HasValue && consumedReportId.Value == reportId) || consumedReportIds.Contains(reportId)))
				return ("Report already processed", $"Report #{reportId} is recorded as consumed");

			return state switch {
				"AttackPending" => ("Attack pending", "Waiting for a valid attack dispatch"),
				"NotSuitable" => ("Not suitable", "Report did not meet AutoFarm requirements"),
				"ProbesSent" => ("Waiting for report", "Espionage fleet is returning"),
				"ProbesRequired" => ("More probes required", "The report did not contain enough information"),
				"FailedProbesRequired" => ("More probes required", "The previous probe attempt was insufficient"),
				_ => (state, "No additional reason was recorded")
			};
		}

		private static Dictionary<string, BlacklistEntry> ReadBlacklist(string instanceAlias) {
			var result = new Dictionary<string, BlacklistEntry>(StringComparer.OrdinalIgnoreCase);
			var path = Path.Combine(AppContext.BaseDirectory, "data", $"autofarm_blacklist_{Path.GetFileName(instanceAlias)}.json");
			if (!File.Exists(path))
				return result;

			try {
				// AutoFarmBlacklist saves { Targets, Players }; the older format was a bare array of targets.
				var root = JToken.Parse(File.ReadAllText(path));
				var entries = root is JObject rootObject ? rootObject["Targets"] as JArray : root as JArray;
				if (entries == null)
					return result;
				foreach (var item in entries.OfType<JObject>()) {
					var coordinate = item["Coordinate"] as JObject;
					if (coordinate == null)
						continue;
					var galaxy = coordinate.Value<int?>("Galaxy");
					var system = coordinate.Value<int?>("System");
					var position = coordinate.Value<int?>("Position");
					var celestialType = coordinate.Value<int?>("Type") ?? coordinate.Value<int?>("CelestialType") ?? (int)Celestials.Planet;
					if (!galaxy.HasValue || !system.HasValue || !position.HasValue)
						continue;
					if (!DateTime.TryParse(item.Value<string>("ExpiresAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var expiresAt))
						continue;
					result[FormatCoordinate(galaxy.Value, system.Value, position.Value, celestialType)] = new BlacklistEntry(item.Value<string>("Reason") ?? "Unknown", expiresAt);
				}
			} catch {
				return new Dictionary<string, BlacklistEntry>(StringComparer.OrdinalIgnoreCase);
			}
			return result;
		}
	}
}
