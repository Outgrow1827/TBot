using System;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;

namespace TBot.Model {
	public class LoginPauseSettings {
		public bool Active { get; set; } = true;
		public int FailuresBeforePause { get; set; } = 2;
		// Pause after each failure beyond the threshold; the last value repeats.
		public int[] PauseMinutes { get; set; } = { 15, 30, 45, 60, 90, 120 };
	}

	/// <summary>Counts login failures in a row and pauses logins, so a blocked account or a pending captcha is not hammered. Kept in the instance database (data_<alias>.db) to survive restarts.</summary>
	public class LoginPauseTracker {
		public int Failures { get; set; }
		public DateTime? PausedUntilUtc { get; set; }
		public DateTime? LastNotifiedUtc { get; set; }

		private string _path;

		private static SqliteConnection Open(string databasePath) {
			Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
			var db = new SqliteConnection($"Data Source={databasePath}");
			db.Open();
			using var cmd = db.CreateCommand();
			cmd.CommandText = "CREATE TABLE IF NOT EXISTS login_pause (id INTEGER PRIMARY KEY, failures INTEGER NOT NULL, paused_until_utc TEXT, last_notified_utc TEXT);";
			cmd.ExecuteNonQuery();
			return db;
		}

		private static DateTime? ReadDate(SqliteDataReader reader, int column) =>
			reader.IsDBNull(column) ? null : DateTime.Parse(reader.GetString(column), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

		public static LoginPauseTracker Load(string databasePath) {
			var tracker = new LoginPauseTracker { _path = databasePath };
			try {
				using var db = Open(databasePath);
				using var cmd = db.CreateCommand();
				cmd.CommandText = "SELECT failures, paused_until_utc, last_notified_utc FROM login_pause WHERE id = 1;";
				using var reader = cmd.ExecuteReader();
				if (reader.Read()) {
					tracker.Failures = reader.GetInt32(0);
					tracker.PausedUntilUtc = ReadDate(reader, 1);
					tracker.LastNotifiedUtc = ReadDate(reader, 2);
				}
			} catch (Exception e) {
				Serilog.Log.Warning($"Login pause state could not be read, starting clean: {e.Message}");
			}
			return tracker;
		}

		public bool IsPaused(DateTime utcNow, out DateTime until) {
			until = PausedUntilUtc ?? DateTime.MinValue;
			return PausedUntilUtc.HasValue && utcNow < PausedUntilUtc.Value;
		}

		/// <summary>Counts a failure; from the configured number of failures on, pauses for the next step of PauseMinutes (15, 30, 45, 60, 90, then 120 minutes).</summary>
		public DateTime? RecordFailure(DateTime utcNow, LoginPauseSettings settings) {
			Failures++;
			DateTime? until = null;
			if (settings.Active && Failures >= Math.Max(1, settings.FailuresBeforePause)) {
				var steps = settings.PauseMinutes is { Length: > 0 } ? settings.PauseMinutes : new[] { 15 };
				var step = Math.Min(Failures - Math.Max(1, settings.FailuresBeforePause), steps.Length - 1);
				until = utcNow.AddMinutes(steps[step]);
				PausedUntilUtc = until;
			}
			Save();
			return until;
		}

		public void RecordSuccess() {
			if (Failures == 0 && PausedUntilUtc == null)
				return;
			Failures = 0;
			PausedUntilUtc = null;
			Save();
		}

		/// <summary>At most one notice per half hour.</summary>
		public bool ShouldNotify(DateTime utcNow) {
			if (LastNotifiedUtc.HasValue && utcNow - LastNotifiedUtc.Value < TimeSpan.FromMinutes(30))
				return false;
			LastNotifiedUtc = utcNow;
			Save();
			return true;
		}

		private void Save() {
			try {
				if (_path == null)
					return;
				using var db = Open(_path);
				using var cmd = db.CreateCommand();
				cmd.CommandText = "INSERT OR REPLACE INTO login_pause (id, failures, paused_until_utc, last_notified_utc) VALUES (1, $failures, $until, $notified);";
				cmd.Parameters.AddWithValue("$failures", Failures);
				cmd.Parameters.AddWithValue("$until", PausedUntilUtc.HasValue ? PausedUntilUtc.Value.ToString("o", CultureInfo.InvariantCulture) : DBNull.Value);
				cmd.Parameters.AddWithValue("$notified", LastNotifiedUtc.HasValue ? LastNotifiedUtc.Value.ToString("o", CultureInfo.InvariantCulture) : DBNull.Value);
				cmd.ExecuteNonQuery();
			} catch (Exception e) {
				Serilog.Log.Warning($"Login pause state could not be saved: {e.Message}");
			}
		}
	}
}
