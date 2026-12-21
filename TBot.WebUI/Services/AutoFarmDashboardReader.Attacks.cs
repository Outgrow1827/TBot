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
	// Dashboard reader: attack history, lifetime totals and the scan cursor.
	public partial class AutoFarmDashboardReader {
		private static void ReadAttacks(SqliteConnection connection, AutoFarmDashboardStorage storage) {
			if (!HasTable(connection, "attacks"))
				return;

			var hasOrigin = HasColumn(connection, "attacks", "origin_galaxy") &&
				HasColumn(connection, "attacks", "origin_system") &&
				HasColumn(connection, "attacks", "origin_position") &&
				HasColumn(connection, "attacks", "origin_celestial_type");
			var hasMission = HasColumn(connection, "attacks", "mission");
			using var command = connection.CreateCommand();
			command.CommandText = @"
SELECT report_id, galaxy, system, position, celestial_type, target_name,
  dispatched_at_utc, metal, crystal, deuterium, "
				+ (hasOrigin ? "origin_galaxy, origin_system, origin_position, origin_celestial_type" : "NULL, NULL, NULL, NULL")
				+ ", "
				+ (hasMission ? "mission" : "'Attack'")
				+ @"
FROM attacks
ORDER BY dispatched_at_utc DESC, report_id DESC
LIMIT 100;";

			using var reader = command.ExecuteReader();
			while (reader.Read()) {
				var origin = reader.IsDBNull(10) || reader.IsDBNull(11) || reader.IsDBNull(12) || reader.IsDBNull(13)
					? "Unknown origin"
					: FormatCoordinate(reader.GetInt32(10), reader.GetInt32(11), reader.GetInt32(12), reader.GetInt32(13));

				storage.Attacks.Add(new AutoFarmAttackRow {
					ReportId = reader.GetInt32(0),
					Coordinate = FormatCoordinate(reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4)),
					TargetName = reader.GetString(5),
					DispatchedAtUtc = ParseDate(reader.GetString(6)) ?? DateTime.MinValue,
					Metal = reader.GetInt64(7),
					Crystal = reader.GetInt64(8),
					Deuterium = reader.GetInt64(9),
					Origin = origin,
					Mission = reader.IsDBNull(14) ? "Attack" : reader.GetString(14)
				});
			}
		}

		// Real lifetime total, unlike ReadAttacks above (LIMIT 100, for the detailed table) - "attacks"
		// is insert-only (never pruned/deleted), so summing every row here is a genuinely eternal total.
		private static AutoFarmResultsTotal ReadAttacksLifetimeTotal(SqliteConnection connection) {
			if (!HasTable(connection, "attacks"))
				return new AutoFarmResultsTotal();

			using var command = connection.CreateCommand();
			command.CommandText = "SELECT SUM(metal), SUM(crystal), SUM(deuterium) FROM attacks;";
			using var reader = command.ExecuteReader();
			if (!reader.Read() || reader.IsDBNull(0))
				return new AutoFarmResultsTotal();

			return new AutoFarmResultsTotal {
				Metal = reader.GetInt64(0),
				Crystal = reader.IsDBNull(1) ? 0 : reader.GetInt64(1),
				Deuterium = reader.IsDBNull(2) ? 0 : reader.GetInt64(2)
			};
		}

		private static AutoFarmScanCursorRow? ReadCursor(SqliteConnection connection) {
			using var command = connection.CreateCommand();
			command.CommandText = @"
SELECT range_index, galaxy, system, updated_at_utc
FROM scan_cursor
WHERE id = 1;";
			using var reader = command.ExecuteReader();
			if (!reader.Read())
				return null;

			return new AutoFarmScanCursorRow(
				reader.GetInt32(0),
				reader.GetInt32(1),
				reader.GetInt32(2),
				ParseDate(reader.GetString(3)));
		}
	}
}
