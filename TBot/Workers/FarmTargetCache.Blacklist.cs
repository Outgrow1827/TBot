using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Workers {
	// Farm target cache: coordinate and player blacklists.
	public partial class FarmTargetCache {
		public bool IsBlacklisted(Coordinate coord, out DateTime blacklistedUntil) {
			blacklistedUntil = default;
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT blacklisted_until FROM farm_blacklist WHERE coordinate_key = $key";
			cmd.Parameters.AddWithValue("$key", GetKey(coord));
			var result = cmd.ExecuteScalar();
			if (result == null) return false;
			blacklistedUntil = DateTime.Parse((string) result, null, System.Globalization.DateTimeStyles.RoundtripKind);
			// An expired entry is dropped here, so no caller can forget to check the time.
			if (blacklistedUntil.ToUniversalTime() <= DateTime.UtcNow) {
				RemoveFromBlacklist(coord);
				return false;
			}
			return true;
		}

		public void RemoveFromBlacklist(Coordinate coord) {
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "DELETE FROM farm_blacklist WHERE coordinate_key = $key";
			cmd.Parameters.AddWithValue("$key", GetKey(coord));
			cmd.ExecuteNonQuery();
		}

		public void Blacklist(Coordinate coord, DateTime until) {
			using var cmd = _db.CreateCommand();
			cmd.CommandText = @"
				INSERT INTO farm_blacklist (coordinate_key, blacklisted_until)
				VALUES ($key, $until)
				ON CONFLICT(coordinate_key) DO UPDATE SET blacklisted_until = excluded.blacklisted_until;
			";
			cmd.Parameters.AddWithValue("$key", GetKey(coord));
			cmd.Parameters.AddWithValue("$until", until.ToString("O"));
			cmd.ExecuteNonQuery();
		}


		// Player blacklist: the player_id is stored and checked first when the caller has it, so a renamed player stays listed; callers without an id still use the name-only path.

		public bool IsPlayerBlacklisted(string playerName, out DateTime blacklistedUntil, int playerId = 0) {
			blacklistedUntil = default;
			if (playerId > 0) {
				using var idCmd = _db.CreateCommand();
				idCmd.CommandText = "SELECT blacklisted_until FROM player_blacklist WHERE player_id = $id";
				idCmd.Parameters.AddWithValue("$id", playerId);
				var idResult = idCmd.ExecuteScalar();
				if (idResult != null) {
					blacklistedUntil = DateTime.Parse((string) idResult, null, System.Globalization.DateTimeStyles.RoundtripKind);
					return StillBlacklisted(blacklistedUntil, playerName, playerId);
				}
			}
			if (string.IsNullOrEmpty(playerName)) return false;
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT blacklisted_until FROM player_blacklist WHERE player_name = $name";
			cmd.Parameters.AddWithValue("$name", playerName);
			var result = cmd.ExecuteScalar();
			if (result == null) return false;
			blacklistedUntil = DateTime.Parse((string) result, null, System.Globalization.DateTimeStyles.RoundtripKind);
			return StillBlacklisted(blacklistedUntil, playerName, playerId);
		}

		// An expired entry is dropped, so no caller can forget to check the time.
		private bool StillBlacklisted(DateTime until, string playerName, int playerId) {
			if (until.ToUniversalTime() > DateTime.UtcNow)
				return true;
			RemoveFromPlayerBlacklist(playerName, playerId);
			return false;
		}

		/// <summary>Active (not expired) coordinate blacklist rows, as key and expiry in UTC.</summary>
		public List<(string Key, DateTime Until)> GetAllBlacklistedCoordinates() {
			var rows = new List<(string, DateTime)>();
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT coordinate_key, blacklisted_until FROM farm_blacklist";
			using var reader = cmd.ExecuteReader();
			while (reader.Read()) {
				var until = DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
				if (until > DateTime.UtcNow)
					rows.Add((reader.GetString(0), until));
			}
			return rows;
		}

		/// <summary>Active (not expired) player blacklist rows, as name and expiry in UTC.</summary>
		public List<(string Name, DateTime Until)> GetAllBlacklistedPlayers() {
			var rows = new List<(string, DateTime)>();
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT player_name, blacklisted_until FROM player_blacklist";
			using var reader = cmd.ExecuteReader();
			while (reader.Read()) {
				var until = DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
				if (until > DateTime.UtcNow)
					rows.Add((reader.GetString(0), until));
			}
			return rows;
		}
		public void RemoveFromPlayerBlacklist(string playerName, int playerId = 0) {
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "DELETE FROM player_blacklist WHERE player_name = $name OR (player_id IS NOT NULL AND player_id = $id)";
			cmd.Parameters.AddWithValue("$name", playerName ?? "");
			cmd.Parameters.AddWithValue("$id", playerId);
			cmd.ExecuteNonQuery();
		}

		public void BlacklistPlayer(string playerName, DateTime until, int playerId = 0) {
			if (string.IsNullOrEmpty(playerName)) return;
			using var cmd = _db.CreateCommand();
			cmd.CommandText = @"
				INSERT INTO player_blacklist (player_name, blacklisted_until, player_id)
				VALUES ($name, $until, $id)
				ON CONFLICT(player_name) DO UPDATE SET blacklisted_until = excluded.blacklisted_until, player_id = excluded.player_id;
			";
			cmd.Parameters.AddWithValue("$name", playerName);
			cmd.Parameters.AddWithValue("$until", until.ToString("O"));
			cmd.Parameters.AddWithValue("$id", playerId > 0 ? (object) playerId : DBNull.Value);
			cmd.ExecuteNonQuery();
		}


		// --- Player activity tracking (keyed by PlayerId so an inactive who resettles/reactivates
		// on a different planet is recognized immediately; avoids wasting fleets/probes on active players) ---
	}
}
