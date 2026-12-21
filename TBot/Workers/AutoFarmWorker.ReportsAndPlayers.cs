using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TBot.Common.Logging;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using Tbot.Services;
using System.Threading;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	// Reports, blacklists and players database part of AutoFarmWorker; moved out without changing the logic.
	public partial class AutoFarmWorker {
		// Reports that show planetary defenses stay in the inbox for manual attacks; the checks that skip already-handled reports keep them from being processed again.
		private async Task DeleteReportUnlessDefended(EspionageReport report) {
			if (report.HasDefensiveStructures()) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Keeping espionage report {report.ID} for {report.Coordinate}: planetary defenses detected.");
				return;
			}
			try {
				await _ogameService.DeleteReport(report.ID);
			} catch (Exception e) {
				_stateStore.RecordUndeletableReport(report);
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Unable to delete espionage report {report.ID}; it is remembered so it is not processed again: {e.Message}");
			}
		}

		// A player who keeps yielding less real loot than MinimumResourcesToNotBlacklist over 3 or more raids is blacklisted on every planet, not just the one coordinate hit.
		private void BlacklistPoorFarmingPlayer(int playerId, string playerName) {
			if (string.IsNullOrEmpty(playerName) || !SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist")
				|| !SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "Active") || !(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active)
				return;
			try {
				long minimum = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "MinimumResourcesToNotBlacklist", (long) 500000);
				int attackCount = _farmTargetCache.GetPlayerAttackCount(playerName);
				double? averageLoot = _farmTargetCache.GetAveragePlayerLoot(playerName);
				if (attackCount < 3 || !averageLoot.HasValue || averageLoot.Value >= minimum)
					return;
				int resetHours = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 168);
				_farmTargetCache.BlacklistPlayer(playerName, DateTime.UtcNow.AddHours(resetHours), playerId);
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
					$"Blacklisting player {playerName} for {resetHours}h: average real loot ({averageLoot.Value:F0}) is below the threshold across {attackCount} raids.");
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Unable to evaluate the poor-farm blacklist for {playerName}: {e.Message}");
			}
		}

		// Same rule as the player version, for a single coordinate: 3 or more raids with a real average loot below MinimumResourcesToNotBlacklist blacklists it for ResetAfterHours.
		private void BlacklistPoorFarmingCoordinate(Coordinate coordinate) {
			if (!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist")
				|| !SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "Active") || !(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active)
				return;
			try {
				long minimum = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "MinimumResourcesToNotBlacklist", (long) 500000);
				int attackCount = _farmTargetCache.GetAttackCount(coordinate);
				double? averageLoot = _farmTargetCache.GetAverageLoot(coordinate);
				if (attackCount < 3 || !averageLoot.HasValue || averageLoot.Value >= minimum)
					return;
				int resetHours = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 168);
				_farmTargetCache.Blacklist(coordinate, DateTime.UtcNow.AddHours(resetHours));
				_blacklist.AddTarget(coordinate, BlacklistReason.LowResources, resetHours);
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
					$"Blacklisting {coordinate} for {resetHours}h: average real loot ({averageLoot.Value:F0}) is below the threshold across {attackCount} raids.");
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Unable to evaluate the poor-farm blacklist for {coordinate}: {e.Message}");
			}
		}

		private async Task LogResolvedCombatReports(bool suppressLogging = false) {
			if (_pendingCombatReports.Count == 0)
				return;

			foreach (var fleetId in _pendingCombatReports.Keys.ToList()) {
				CombatReportSummary report;
				try {
					report = await _ogameService.GetCombatReportSummaryForFleet(fleetId);
				} catch {
					continue;
				}

				if (report == null || report.ID <= 0)
					continue;

				var target = _pendingCombatReports[fleetId];

				bool probeLost = report.LostEspionageProbe();

				if (probeLost) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
						$"Combat report for {target}: EspionageProbe lost - blacklisting target.");
					if (_farmTargetCache != null) {
						int resetHours = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 168);
						_farmTargetCache.Blacklist(target, DateTime.UtcNow.AddHours(resetHours));
					}
					var farmTarget = _tbotInstance.UserData.farmTargets.FirstOrDefault(t => t.Celestial.Coordinate.Equals(target));
					if (farmTarget != null) {
						farmTarget.State = FarmState.NotSuitable;
					}
					_pendingCombatReports.Remove(fleetId);
					continue;
				}

				var attackedTarget = _tbotInstance.UserData.farmTargets.FirstOrDefault(t => t.Celestial.Coordinate.Equals(target));
				var (attackedId, attackedName) = attackedTarget != null ? GetPlayerOf(attackedTarget.Celestial) : (0, null);
				if (attackedId > 0 || !string.IsNullOrEmpty(attackedName)) {
					var playersDb = await GetPlayersDatabase();
					playersDb.RecordConfirmedLoot(attackedId, attackedName, report.Loot);
					await playersDb.Save();
				}
				// Only a raid that really brought loot counts as a successful target, and with the real amount from the combat report.
				if (report.Loot > 0) {
					_successfulTargets.RecordAttack(target, new Resources(report.Metal, report.Crystal, report.Deuterium));
					_successfulTargets.ForceSave();
				}
				// The attack history holds only the real loot from the combat report, never the espionage estimate.
				if (_farmTargetCache != null) {
					await _farmTargetCache.RecordAttack(target, attackedName, report.Metal, report.Crystal, report.Deuterium, DateTime.UtcNow);
					BlacklistPoorFarmingPlayer(attackedId, attackedName);
					BlacklistPoorFarmingCoordinate(target);
				}

				if (!suppressLogging)
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
						$"Combat report for attack on {target}: looted {report.Loot} " +
						$"({report.Metal}M/{report.Crystal}C/{report.Deuterium}D), debris field {report.DebrisField}.");
				_farmResultsStore.Add(new FeatureResultEntry {
					Id = report.ID,
					Coordinate = target.ToString(),
					Summary = $"Looted {report.Loot} ({report.Metal}M/{report.Crystal}C/{report.Deuterium}D), debris field {report.DebrisField}.",
					Resources = report.Loot > 0 ? $"{report.Metal}M/{report.Crystal}C/{report.Deuterium}D" : "",
					Ships = "",
					TimestampUtc = report.CreatedAt,
					Metal = report.Metal,
					Crystal = report.Crystal,
					Deuterium = report.Deuterium
				});
				_pendingCombatReports.Remove(fleetId);
			}
		}

		// Anti-Bashing records, shared with Defender: players we farmed and players who retaliated (never targeted again).
		private PlayersDatabase _playersDatabase;

		private async Task<PlayersDatabase> GetPlayersDatabase() =>
			_playersDatabase ??= await PlayersDatabase.Load(_tbotInstance.InstanceSettingsPath, _tbotInstance.InstanceAlias);

		private async Task RecordFarmedPlayer(FarmTarget target) {
			var (id, name) = GetPlayerOf(target.Celestial);
			if (_playersDatabase == null || (id <= 0 && string.IsNullOrEmpty(name)))
				return;
			_playersDatabase.RecordFarmed(id, name, target.Celestial.Coordinate.ToRawString());
			await _playersDatabase.Save();
		}

		// Coordination between accounts that farm the same universe (off unless AutoFarm.SharedState.Folder is set). Every account points to the same folder; the file name carries the universe, so coordinates never mix.
		private string GetSharedFarmStatePath() {
			if (!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "SharedState")
				|| !SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.SharedState, "Folder"))
				return null;
			string folder = (string) _tbotInstance.InstanceSettings.AutoFarm.SharedState.Folder;
			var server = _tbotInstance.UserData.serverInfo;
			if (string.IsNullOrWhiteSpace(folder) || server == null)
				return null;
			System.IO.Directory.CreateDirectory(folder);
			return System.IO.Path.Combine(folder, $"shared_farm_{server.Language}_{server.Number}.json");
		}

		private string SharedBotName() => _tbotInstance.UserData.userInfo?.PlayerName ?? _tbotInstance.InstanceAlias;

		private static (int Id, string Name) GetPlayerOf(Celestial celestial) =>
			celestial is Planet p ? (p.Player?.ID ?? 0, p.Player?.Name) : (0, null);

		// FarmTargetCache (SQLite) is the single source of truth for FastFarm and ScanOnly data; inactive status is locked once marked and comes from universe view, not /api/players.xml.
		private FarmTargetCache _farmTargetCache;

		// Universe View Inactivity Checker - replaces PlayerStatusCache (/api/players.xml).
		// Authoritative inactivity detection via galaxy scans (universe view).
		private UniverseViewInactivityChecker _universeViewChecker;

		// Shares the debris sightings from AutoFarm's galaxy scans into AutoHarvest's scan history instead of discarding them.
		private TBotDataCache _harvestCache;
		private readonly OwnProbeTracker _ownProbes = new();

		// Created once and reused across cycles: an in-memory snapshot of /api/highscore.xml with no per-cycle open/dispose.
		private HighscorePlayerRankCache _highscoreRankCache;

		// Legacy cache, no longer used for inactivity detection (the universe view checker replaced it).
		private PlayerStatusCache _playerStatusCache;

		// Tracks the single expendable probe-as-attack per target, used when espionage couldn't reveal the defenses; static so it survives worker re-instantiation.
		private record DefenseProbeInfo(int FleetId, DateTime SentAt, DateTime? ArrivalTime, bool SeenReturning);
		private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DefenseProbeInfo> _defenseProbeFleets = new();
		// Keyed by instance alias plus the raw coordinate, not Coordinate.ToString(), which returns "[P:hidden]" for every coordinate when privacy mode is on.
		private string DefenseProbeKey(Coordinate c) => $"{_tbotInstance.InstanceAlias}:{c.Galaxy}:{c.System}:{c.Position}:{c.Type}";

		public AutoFarmWorker(ITBotMain parentInstance,
			IOgameService ogameService,
			IFleetScheduler fleetScheduler,
			ICalculationService calculationService,
			ITBotOgamedBridge tbotOgameBridge) :
			base(parentInstance) {
			_ogameService = ogameService;
			_fleetScheduler = fleetScheduler;
			_calculationService = calculationService;
			_tbotOgameBridge = tbotOgameBridge;
			string blacklistPath = $"autofarm_blacklist_{_tbotInstance.InstanceAlias}.json";
			_blacklist = AutoFarmBlacklist.Shared(blacklistPath);
			_farmResultsStore = new FeatureResultsStore($"farm_results_{_tbotInstance.InstanceAlias}.json");
			string successfulPath = $"autofarm_successful_{_tbotInstance.InstanceAlias}.json";
			_successfulTargets = AutoFarmSuccessfulTargets.Shared(successfulPath);
			_stateStore = new AutoFarmStateStore($"autofarm_{_tbotInstance.InstanceAlias}.db");
		}
	}
}
