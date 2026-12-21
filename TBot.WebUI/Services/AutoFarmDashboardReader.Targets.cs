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
	// Dashboard reader: reads of targets, combat results, systems and the scan map from the AutoFarm database.
	public partial class AutoFarmDashboardReader {
		// Reads autofarm_successful_{alias}.json (a bare array kept by AutoFarmSuccessfulTargets): the ten targets that brought the most loot.
		private static List<AutoFarmBestTargetRow> ReadBestTargets(string instanceAlias) {
			try {
				var path = Path.Combine(AppContext.BaseDirectory, "data", $"autofarm_successful_{Path.GetFileName(instanceAlias)}.json");
				if (!File.Exists(path))
					return new List<AutoFarmBestTargetRow>();

				return JArray.Parse(File.ReadAllText(path)).OfType<JObject>()
					.Select(entry => {
						var total = entry["TotalLootCollected"] as JObject;
						return new AutoFarmBestTargetRow {
							Coordinate = entry.Value<string>("Coordinate") ?? "",
							TimesAttacked = entry.Value<int?>("TimesAttacked") ?? 0,
							Metal = total?.Value<long?>("Metal") ?? 0,
							Crystal = total?.Value<long?>("Crystal") ?? 0,
							Deuterium = total?.Value<long?>("Deuterium") ?? 0,
							LastAttackedUtc = entry.Value<DateTime?>("LastAttacked")
						};
					})
					.OrderByDescending(row => row.Metal + row.Crystal + row.Deuterium)
					.Take(10)
					.ToList();
			} catch (Exception e) {
				Serilog.Log.Warning($"Successful targets for {instanceAlias} could not be read: {e.Message}");
				return new List<AutoFarmBestTargetRow>();
			}
		}
		// Reads farm_results_{alias}.json, same entry shape as the expedition/discovery result stores.
		private static List<AutoFarmCombatResultRow> ReadCombatResults(string instanceAlias) {
			try {
				var path = Path.Combine(AppContext.BaseDirectory, "data", $"farm_results_{Path.GetFileName(instanceAlias)}.json");
				if (!File.Exists(path))
					return new List<AutoFarmCombatResultRow>();

				var entries = JArray.Parse(File.ReadAllText(path));
				return entries.OfType<JObject>()
					.Select(entry => new AutoFarmCombatResultRow {
						Coordinate = entry.Value<string>("Coordinate") ?? "",
						Summary = entry.Value<string>("Summary") ?? "",
						TimestampUtc = entry.Value<DateTime?>("TimestampUtc") ?? DateTime.MinValue
					})
					.OrderByDescending(row => row.TimestampUtc)
					.ToList();
			} catch (Exception e) {
				Serilog.Log.Warning($"Farm results for {instanceAlias} could not be read: {e.Message}");
				return new List<AutoFarmCombatResultRow>();
			}
		}

		private static void ReadSystems(SqliteConnection connection, AutoFarmDashboardStorage storage, DashboardSettings settings) {
			var hasPlanetsJson = HasColumn(connection, "systems", "planets_json");
			using var command = connection.CreateCommand();
			command.CommandText = @"
SELECT galaxy, system, observed_at_utc, is_empty, " + (hasPlanetsJson ? "planets_json" : "NULL") + @"
FROM systems
ORDER BY observed_at_utc DESC
LIMIT 1000;";

			using var reader = command.ExecuteReader();
			while (reader.Read()) {
				var galaxy = reader.GetInt32(0);
				var system = reader.GetInt32(1);
				var observedAt = ParseDate(reader.GetString(2));
				var isEmpty = reader.GetInt64(3) != 0;
				var eligibleTargetCount = reader.IsDBNull(4) ? -1 : CountEligibleTargets(reader.GetString(4));
				var nextRefresh = observedAt.HasValue
					? observedAt.Value.Add(isEmpty
						? TimeSpan.FromDays(settings.EmptySystemCooldownDays)
						: TimeSpan.FromDays(settings.SystemDataDays))
					: (DateTime?)null;

				storage.Systems.Add(new AutoFarmSystemRow {
					Coordinate = $"{galaxy}:{system}",
					Status = isEmpty ? "Cached empty" : eligibleTargetCount == 0 ? "Cached no targets" : "Cached",
					Reason = isEmpty
						? "No planets or only vacation-mode inactives"
						: eligibleTargetCount == 0
							? "Planets exist, but none currently meet AutoFarm requirements"
							: "System data is reusable",
					LastScannedUtc = observedAt,
					NextRefreshUtc = nextRefresh
				});
			}

			storage.CachedSystemCount = storage.Systems.Count;
			var observedTimes = storage.Systems
				.Select(system => system.LastScannedUtc)
				.Where(value => value.HasValue)
				.Select(value => value!.Value)
				.ToList();
			storage.LastSystemObservedAtUtc = observedTimes.Count == 0 ? null : observedTimes.Max();
		}

		// Uncapped scan of every scanned system, and the authoritative source for scan progress (ReadSystems' LIMIT 1000 pinned it at 50%).
		private static void ReadScanMap(SqliteConnection connection, AutoFarmDashboardStorage storage) {
			using var command = connection.CreateCommand();
			command.CommandText = "SELECT galaxy, system, is_empty, observed_at_utc FROM systems;";
			using var reader = command.ExecuteReader();
			DateTime? lastObserved = null;
			while (reader.Read()) {
				var observedAt = ParseDate(reader.GetString(3));
				storage.ScanMap.Add(new AutoFarmScanMapCell {
					Galaxy = reader.GetInt32(0),
					System = reader.GetInt32(1),
					IsEmpty = reader.GetInt64(2) != 0
				});
				if (observedAt.HasValue && (lastObserved == null || observedAt.Value > lastObserved.Value))
					lastObserved = observedAt.Value;
			}
			storage.CachedSystemCount = storage.ScanMap.Count;
			storage.LastSystemObservedAtUtc = lastObserved;
		}

		private static int CountEligibleTargets(string json) {
			try {
				return JArray.Parse(json).OfType<JObject>().Count(planet =>
					planet.Value<bool?>("Inactive") == true &&
					planet.Value<bool?>("Administrator") != true &&
					planet.Value<bool?>("Banned") != true &&
					planet.Value<bool?>("Vacation") != true);
			} catch {
				return -1;
			}
		}

		private static void ReadTargets(SqliteConnection connection, AutoFarmDashboardStorage storage, string instanceAlias, List<LogRecord> logs) {
			var blacklist = ReadBlacklist(instanceAlias);
			var logReasons = BuildTargetReasons(logs);
			var consumedReportIds = ReadConsumedReportIds(connection);
			using var command = connection.CreateCommand();
			var hasConsumedReportColumn = HasColumn(connection, "targets", "consumed_report_id");
			command.CommandText = @"
SELECT name, state, galaxy, system, position, celestial_type, report_json,
  " + (hasConsumedReportColumn ? "consumed_report_id" : "NULL") + @", updated_at_utc
FROM targets
WHERE report_json IS NOT NULL
ORDER BY updated_at_utc DESC;";

			using var reader = command.ExecuteReader();
			while (reader.Read()) {
				var report = TryParseReport(reader.GetString(6));
				if (report == null)
					continue;

				var galaxy = reader.GetInt32(2);
				var system = reader.GetInt32(3);
				var position = reader.GetInt32(4);
				var coordinate = FormatCoordinate(galaxy, system, position, reader.GetInt32(5));
				var state = GetStateName(reader.GetInt32(1));
				var reportId = report.Value<int?>("ID") ?? 0;
				var consumedReportId = reader.IsDBNull(7) ? (int?)null : reader.GetInt32(7);
				var reason = ResolveTargetReason(state, coordinate, reportId, consumedReportId, consumedReportIds, blacklist, logReasons);

				storage.Reports.Add(new AutoFarmReportRow {
					TargetName = reader.GetString(0),
					State = state,
					Coordinate = coordinate,
					ReportId = reportId,
					ReportDateUtc = ParseDate(report.Value<string>("Date")),
					UpdatedAtUtc = ParseDate(reader.GetString(8)),
					Metal = report.Value<long?>("Metal") ?? 0,
					Crystal = report.Value<long?>("Crystal") ?? 0,
					Deuterium = report.Value<long?>("Deuterium") ?? 0,
					ConsumedReportId = consumedReportId,
					Reason = reason.Label,
					ReasonDetail = reason.Detail
				});
			}
		}

		private static HashSet<int> ReadConsumedReportIds(SqliteConnection connection) {
			var result = new HashSet<int>();
			if (!HasTable(connection, "consumed_reports"))
				return result;

			using var command = connection.CreateCommand();
			command.CommandText = "SELECT report_id FROM consumed_reports WHERE report_id > 0;";
			using var reader = command.ExecuteReader();
			while (reader.Read())
				result.Add(reader.GetInt32(0));
			return result;
		}
	}
}
