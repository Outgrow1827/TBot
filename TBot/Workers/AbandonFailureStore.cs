using System;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Workers {
	/// <summary>Planets whose abandon was refused by the game. One attempt only: a marked planet is never offered for abandon again.</summary>
	public class AbandonFailureStore : IDisposable {
		private readonly SqliteConnection _db;

		private AbandonFailureStore(SqliteConnection db) {
			_db = db;
		}

		// Shares the per-instance data_{alias}.db file with the other caches, using its own table.
		public static async Task<AbandonFailureStore> Load(string instanceSettingsPath, string instanceAlias) {
			var db = new SqliteConnection($"Data Source={ResourceStatsStore.GetDatabaseFilePath(instanceSettingsPath, instanceAlias)}");
			await db.OpenAsync();
			using var cmd = db.CreateCommand();
			cmd.CommandText = @"
				CREATE TABLE IF NOT EXISTS abandon_failures (
					celestial_id INTEGER PRIMARY KEY,
					coordinate TEXT NOT NULL,
					failed_at_utc TEXT NOT NULL,
					message TEXT
				);";
			await cmd.ExecuteNonQueryAsync();
			return new AbandonFailureStore(db);
		}

		public async Task<bool> IsMarked(int celestialId) {
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "SELECT 1 FROM abandon_failures WHERE celestial_id = $id;";
			cmd.Parameters.AddWithValue("$id", celestialId);
			return await cmd.ExecuteScalarAsync() != null;
		}

		public async Task Mark(Celestial celestial, string message) {
			using var cmd = _db.CreateCommand();
			cmd.CommandText = "INSERT OR IGNORE INTO abandon_failures (celestial_id, coordinate, failed_at_utc, message) VALUES ($id, $coordinate, $at, $message);";
			cmd.Parameters.AddWithValue("$id", celestial.ID);
			cmd.Parameters.AddWithValue("$coordinate", celestial.Coordinate.ToString());
			cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o"));
			cmd.Parameters.AddWithValue("$message", message ?? "");
			await cmd.ExecuteNonQueryAsync();
		}

		public void Dispose() => _db.Dispose();
	}
}
