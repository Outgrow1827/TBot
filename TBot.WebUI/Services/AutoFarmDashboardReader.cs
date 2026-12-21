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
	public sealed partial class AutoFarmDashboardReader {
		private static readonly Regex SlotBudget = new(@"AutoFarm will use (?<available>\d+) slots \((?<used>\d+)/(?<max>\d+) already used\)", RegexOptions.Compiled);
		private static readonly Regex ExhaustedBudget = new(@"AutoFarm slot budget exhausted \((?<used>\d+)/(?<max>\d+)\)", RegexOptions.Compiled);
		private static readonly Regex CoordinatePattern = new(@"\[(?<type>[A-Za-z]+):(?<galaxy>\d+):(?<system>\d+):(?<position>\d+)\]", RegexOptions.Compiled);
		private static readonly Regex RequiredCargo = new(@"require (?<amount>[\d ]+) (?<ship>[A-Za-z]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

		private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

		public async Task<AutoFarmDashboardStorage> Read(string instanceAlias) {
			var storage = new AutoFarmDashboardStorage();
			var settings = ReadSettings(instanceAlias);
			storage.ScanRanges.AddRange(settings.Ranges.Select(r => new AutoFarmScanRangeInfo {
				Galaxy = r.Galaxy,
				StartSystem = r.StartSystem,
				EndSystem = r.EndSystem
			}));
			var logs = ReadLogs();
			var autoFarmLogs = logs.Where(IsAutoFarmLog).ToList();

			storage.Logs.AddRange(ToLogRows(autoFarmLogs.TakeLast(120).Reverse()));
			storage.Errors.AddRange(ToLogRows(autoFarmLogs
				.Where(log => IsError(log) || log.Message.Contains("503", StringComparison.OrdinalIgnoreCase) || log.Message.Contains("302", StringComparison.OrdinalIgnoreCase))
				.TakeLast(40)
				.Reverse()));
		storage.Worker = BuildWorkerStatus(logs);
		storage.Slots = BuildSlotStatus(logs, settings.MaxSlots);
		storage.CombatResults.AddRange(ReadCombatResults(instanceAlias));
		storage.BestTargets.AddRange(ReadBestTargets(instanceAlias));

			// Slot usage comes from ogamed, not from AutoFarm's own log line (empty whenever AutoFarm is off or idle).
			var liveSlots = await ReadLiveSlots(settings.Host, settings.Port);
			if (liveSlots != null) {
				storage.Slots = new AutoFarmSlotStatus {
					MaxSlots = storage.Slots.MaxSlots ?? (int) liveSlots.Value.Total,
					UsedSlots = (int) liveSlots.Value.InUse,
					AvailableSlots = (int) (liveSlots.Value.Total - liveSlots.Value.InUse),
					ProbesInFlight = storage.Slots.ProbesInFlight,
					AttacksInFlight = storage.Slots.AttacksInFlight
				};
			}

			var databasePath = GetDatabasePath(instanceAlias);
			if (!File.Exists(databasePath)) {
				storage.Scan = BuildScanStatus(storage, settings, null, null);
				return storage;
			}

			try {
				using var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
					DataSource = databasePath,
					Pooling = false
				}.ToString());
				connection.Open();

				if (HasTable(connection, "systems")) {
					ReadSystems(connection, storage, settings);
					ReadScanMap(connection, storage);
				}
				if (HasTable(connection, "targets"))
					ReadTargets(connection, storage, instanceAlias, logs);
				ReadAttacks(connection, storage);
				// "attacks" is insert-only, so summing all its rows is the real lifetime total; "targets" is a replaceable snapshot.
				storage.ResultsTotal = ReadAttacksLifetimeTotal(connection);
				var cursor = HasTable(connection, "scan_cursor") ? ReadCursor(connection) : null;

				storage.DatabaseAvailable = true;
				storage.Scan = BuildScanStatus(storage, settings, cursor, storage.LastSystemObservedAtUtc);
			} catch {
				storage.DatabaseAvailable = false;
			}

			return storage;
		}

		private sealed record LogRecord(string Level, string Sender, DateTime DateTimeUtc, string Message);
		private sealed record BlacklistEntry(string Reason, DateTime ExpiresAtUtc);
		private sealed record AutoFarmScanCursorRow(int RangeIndex, int Galaxy, int System, DateTime? UpdatedAtUtc);
		private sealed record DashboardRange(int Galaxy, int StartSystem, int EndSystem);

		private sealed class DashboardSettings {
			public int MaxSlots { get; set; }
			public int SystemDataDays { get; set; } = 7;
			public int EmptySystemCooldownDays { get; set; } = 30;
			public List<DashboardRange> Ranges { get; } = new();
			public string? Host { get; set; }
			public string? Port { get; set; }
		}
	}

	public sealed class AutoFarmDashboardStorage {
		public bool DatabaseAvailable { get; set; }
		public int CachedSystemCount { get; set; }
		public DateTime? LastSystemObservedAtUtc { get; set; }
		public AutoFarmWorkerStatus Worker { get; set; } = new();
		public AutoFarmSlotStatus Slots { get; set; } = new();
		public AutoFarmScanStatus Scan { get; set; } = new();
		public List<AutoFarmSystemRow> Systems { get; } = new();
		public List<AutoFarmScanMapCell> ScanMap { get; } = new();
		public List<AutoFarmScanRangeInfo> ScanRanges { get; } = new();
		public List<AutoFarmReportRow> Reports { get; } = new();
		public List<AutoFarmAttackRow> Attacks { get; } = new();
		public List<AutoFarmLogRow> Logs { get; } = new();
		public List<AutoFarmLogRow> Errors { get; } = new();
		public List<AutoFarmCombatResultRow> CombatResults { get; } = new();
		public List<AutoFarmBestTargetRow> BestTargets { get; } = new();
		public AutoFarmResultsTotal ResultsTotal { get; set; } = new();
	}
}
