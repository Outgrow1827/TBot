using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Workers {
	// Farm target cache: attack records and average loot.
	public partial class FarmTargetCache {
		public async Task RecordAttack(Coordinate coord, string playerName, long metal, long crystal, long deuterium, DateTime attackedAt) {
			try {
				using var cmd = _db.CreateCommand();
				cmd.CommandText = @"
					INSERT INTO attack_history (coordinate_key, galaxy, system, position, player_name, metal, crystal, deuterium, attacked_at)
					VALUES ($key, $galaxy, $system, $position, $playerName, $metal, $crystal, $deuterium, $attackedAt);
				";
				cmd.Parameters.AddWithValue("$key", GetKey(coord));
				cmd.Parameters.AddWithValue("$galaxy", coord.Galaxy);
				cmd.Parameters.AddWithValue("$system", coord.System);
				cmd.Parameters.AddWithValue("$position", coord.Position);
				cmd.Parameters.AddWithValue("$playerName", string.IsNullOrEmpty(playerName) ? (object) DBNull.Value : playerName);
				cmd.Parameters.AddWithValue("$metal", metal);
				cmd.Parameters.AddWithValue("$crystal", crystal);
				cmd.Parameters.AddWithValue("$deuterium", deuterium);
				cmd.Parameters.AddWithValue("$attackedAt", attackedAt.ToString("O"));
				await cmd.ExecuteNonQueryAsync();
			} catch {
				// Best-effort - a failed history write must never abort the attack flow that triggered it.
			}
		}

		/// <summary>Average real total loot (metal+crystal+deuterium) collected from this coordinate across its recorded raids, or null if never recorded.</summary>
		public double? GetAverageLoot(Coordinate coord) {
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT AVG(metal + crystal + deuterium) FROM attack_history WHERE coordinate_key = $key";
			cmd.Parameters.AddWithValue("$key", GetKey(coord));
			var result = cmd.ExecuteScalar();
			return result == null || result == DBNull.Value ? null : Convert.ToDouble(result);
		}

		/// <summary>Average real total loot across every recorded raid on this player, or null if none.</summary>
		public double? GetAveragePlayerLoot(string playerName) {
			if (string.IsNullOrEmpty(playerName)) return null;
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT AVG(metal + crystal + deuterium) FROM attack_history WHERE player_name = $name";
			cmd.Parameters.AddWithValue("$name", playerName);
			var result = cmd.ExecuteScalar();
			return result == null || result == DBNull.Value ? null : Convert.ToDouble(result);
		}

		public int GetPlayerAttackCount(string playerName) {
			if (string.IsNullOrEmpty(playerName)) return 0;
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT COUNT(*) FROM attack_history WHERE player_name = $name";
			cmd.Parameters.AddWithValue("$name", playerName);
			return Convert.ToInt32(cmd.ExecuteScalar());
		}

		/// <summary>Number of recorded raids against this coordinate.</summary>
		public int GetAttackCount(Coordinate coord) {
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT COUNT(*) FROM attack_history WHERE coordinate_key = $key";
			cmd.Parameters.AddWithValue("$key", GetKey(coord));
			return Convert.ToInt32(cmd.ExecuteScalar());
		}
	}
}
