using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Workers {
	// Farm target cache: player activity flags.
	public partial class FarmTargetCache {
		public bool IsPlayerActive(int playerId, out DateTime lastChecked, out int? activityDays) {
			lastChecked = default;
			activityDays = null;
			if (playerId <= 0) return false;
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT is_active, last_checked, activity_days FROM player_activity WHERE player_id = $id";
			cmd.Parameters.AddWithValue("$id", playerId);
			using var reader = cmd.ExecuteReader();
			if (!reader.Read()) return false;
			lastChecked = DateTime.Parse((string) reader["last_checked"], null, System.Globalization.DateTimeStyles.RoundtripKind);
			activityDays = reader["activity_days"] == DBNull.Value ? null : Convert.ToInt32(reader["activity_days"]);
			return Convert.ToInt32(reader["is_active"]) == 1;
		}

		public void SetPlayerActivity(int playerId, string playerName, bool isActive, int? activityDays) {
			if (playerId <= 0 || string.IsNullOrEmpty(playerName)) return;
			using var cmd = _db.CreateCommand();
			cmd.CommandText = @"
				INSERT INTO player_activity (player_id, player_name, is_active, last_checked, activity_days)
				VALUES ($id, $name, $active, $checked, $days)
				ON CONFLICT(player_id) DO UPDATE SET
					player_name = excluded.player_name,
					is_active = excluded.is_active,
					last_checked = excluded.last_checked,
					activity_days = excluded.activity_days;
			";
			cmd.Parameters.AddWithValue("$id", playerId);
			cmd.Parameters.AddWithValue("$name", playerName);
			cmd.Parameters.AddWithValue("$active", isActive ? 1 : 0);
			cmd.Parameters.AddWithValue("$checked", DateTime.UtcNow.ToString("O"));
			cmd.Parameters.AddWithValue("$days", activityDays.HasValue ? (object) activityDays.Value : DBNull.Value);
			cmd.ExecuteNonQuery();
		}

		public List<int> GetActivePlayerIds() {
			var ids = new List<int>();
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT player_id FROM player_activity WHERE is_active = 1";
			using var reader = cmd.ExecuteReader();
			while (reader.Read()) {
				ids.Add(Convert.ToInt32(reader["player_id"]));
			}
			return ids;
		}

		// --- Attack history (#8: real loot collected per coordinate, used both to feed the weighted
		// score (#6) and to decide poor-farm blacklisting by real results instead of just estimates) ---
	}
}
