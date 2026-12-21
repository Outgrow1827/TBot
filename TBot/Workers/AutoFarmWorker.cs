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
	public partial class AutoFarmWorker : WorkerBase {
		private readonly IOgameService _ogameService;
		private readonly IFleetScheduler _fleetScheduler;
		private readonly ICalculationService _calculationService;
		private readonly ITBotOgamedBridge _tbotOgameBridge;
		private readonly AutoFarmBlacklist _blacklist;
		private readonly AutoFarmSuccessfulTargets _successfulTargets;
		private readonly AutoFarmStateStore _stateStore;
		private bool _stateLoaded;

		// Dispatched attacks waiting for a combat report, keyed by destination coordinate; each pending fleet ID is resolved with a targeted per-fleet lookup.
		private readonly Dictionary<int, Coordinate> _pendingCombatReports = new();

		// WebUI-facing counterpart of the resolved-combat-report log line, using the same store pattern as the expedition/discovery results.
		private FeatureResultsStore _farmResultsStore;

		// Reverted 2026-09-02 per explicit user request: Active:false now stops this worker
		// completely again (no background attack-dispatching/log noise), same as every other worker.
		// Combat-report resolution moved to OnDisabledTick so already-dispatched attacks still get
		// their loot recorded in the results store while Active is off.
		public override bool IsWorkerEnabledBySettings() => (bool) _tbotInstance.InstanceSettings.AutoFarm.Active;
			private ManualActivityTracker _manualActivity;
			private ManualActivityTracker ManualActivity => _manualActivity ??= new ManualActivityTracker(_tbotInstance);
			private SharedTargetReservation _sharedTargetReservation;
			private SharedTargetReservation SharedTargetReservation => _sharedTargetReservation ??= new SharedTargetReservation(_tbotInstance, _calculationService, GetSharedFarmStatePath, SharedBotName);

		// Values the scan phase hands back to Execute (an async method cannot take ref parameters).
		private sealed class ScanCycleState {
			public bool FinishedFullScan;
			public int SkippedEmptySystems;
		}

		// What Execute does after one attack dispatch: go on with the next target, leave the attack loop, or stop the worker.
		private enum AttackDispatchResult {
			Next,
			StopLoop,
			StopWorker
		}

		// What the scan phase does after trying to build the missing probes: go on, leave this system's target loop, or stop the scan.
		private enum ProbeBuildOutcome {
			Continue,
			StopTargets,
			StopScan
		}

		public override string GetWorkerName() {
			return "AutoFarm";
		}
		public override Feature GetFeature() {
			return Feature.AutoFarm;
		}

		public override LogSender GetLogSender() {
			return LogSender.AutoFarm;
		}

		protected override async Task OnDisabledTick() {
			// Even when disabled, keep resolving combat reports for previously dispatched attacks
			// so loot gets recorded in the results store.
			await LogResolvedCombatReports(suppressLogging: true);
		}

		protected override async Task Execute() {
			bool stop = false;
			bool stopAfterFullScan = false;
			bool waitedForProbes = false;
			var scan = new ScanCycleState();

			await LogResolvedCombatReports();

			try {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, "Running autofarm...");
				LoadPersistedTargets();
				// A fresh connection per cycle, so none is held open for the worker's whole lifetime.
				_farmTargetCache?.Dispose();
				_farmTargetCache = await FarmTargetCache.Load(_tbotInstance.InstanceSettingsPath, _tbotInstance.InstanceAlias);
				await GetPlayersDatabase();
				// Initialize Universe View Inactivity Checker (replaces PlayerStatusCache /api/players.xml)
				// This is the authoritative inactivity detection for BOTH AutoFarm and FastFarm.
				_universeViewChecker = new UniverseViewInactivityChecker(_ogameService, _farmTargetCache, _tbotInstance);
				// Retention for cache entries seen only in galaxy scans (no espionage report), unlike KeepReportFor, which is the espionage report staleness limit.
				int reportRetentionDays = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm, "FastFarmReportRetentionDays", 7);
				_farmTargetCache.ReportRetentionDays = Math.Max(1, reportRetentionDays);
				// Configure shared MinimumResources for both FastFarm and AutoFarm (persisted in FarmTargetCache)
				long minimumResources = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm, "MinimumResources", 1000000L);
				_farmTargetCache.MinimumResources = Math.Max(0, minimumResources);
				await _farmTargetCache.SaveSettings();
				_harvestCache?.Dispose();
				_harvestCache = await TBotDataCache.Load(_tbotInstance.InstanceSettingsPath, _tbotInstance.InstanceAlias);
				stopAfterFullScan = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "StopAfterFullScan")
					&& (bool)_tbotInstance.InstanceSettings.AutoFarm.StopAfterFullScan;
				if ((bool) _tbotInstance.InstanceSettings.AutoFarm.Active) {				
					_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
					
					int freeSlots = _tbotInstance.UserData.slots.Free;
					int slotsToLeaveFree = (int) _tbotInstance.InstanceSettings.General.SlotsToLeaveFree;
					if (freeSlots <= slotsToLeaveFree) {
						_tbotInstance.log(LogLevel.Warning, LogSender.FleetScheduler, "Unable to start auto farm, no slots available");
						// Reading the reports needs no slot, so the targets are ready to be attacked as soon as one frees up.
						try {
							await AutoFarmProcessReports();
							PersistTargets();
						} catch (Exception e) {
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Reading the reports without a free slot failed: {e.Message}");
						}
						return;
					}

					try {
						_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
						ManualActivity.DetectManualActivityFleets(_tbotInstance.UserData.fleets);
						await PruneOldReports(_tbotInstance.UserData.fleets);
						PersistTargets();

						await ProcessDefenseProbingResults();
						// Defense-probe checks are technically an Attack mission too (1 expendable
						// probe) - skip them under ScanOnly so nothing gets sent to any target at all.
						bool scanOnlyMode = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly")
							&& (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly;
						if (!scanOnlyMode)
							freeSlots = await SendDefenseProbeAttacks(freeSlots, slotsToLeaveFree);

						// Reports of probes sent in earlier cycles are read first, so the attack round runs before any new probe goes out.
						try {
							if (await RunAttackRound(slotsToLeaveFree) == AttackDispatchResult.StopWorker) {
								stop = true;
								return;
							}
						} catch (Exception e) {
							_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"AutoFarm attack round exception: {e.Message}");
							_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Stacktrace: {e.StackTrace}");
						}
						_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
						freeSlots = _tbotInstance.UserData.slots.Free;

var farmOrigins = GetFarmOrigins();
					var celestialProbes = GetCachedCelestialProbes(farmOrigins);
					_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();

					// Process probe retries for targets that didn't return a report in time
					await ProcessProbeRetries(farmOrigins, celestialProbes, slotsToLeaveFree, freeSlots);

					// Leftover targets from the last cycle are spied again before the scan; their new reports are processed with the rest.
					if (!scanOnlyMode)
						freeSlots = await RespyPendingTargets(farmOrigins, celestialProbes, slotsToLeaveFree, freeSlots, leftoversOnly: true);

						if (await RunScanPhase(farmOrigins, celestialProbes, slotsToLeaveFree, freeSlots, scan)) {
							stop = true;
							return;
						}

					} catch (Exception e) {
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Exception: {e.Message}");
						_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Stacktrace: {e.StackTrace}");
						_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"AutoFarm cycle step failed, the rest of this cycle is skipped: {e.Message}");
					}

					if (scan.SkippedEmptySystems > 0)
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Skipped {scan.SkippedEmptySystems} systems still in the empty-system cooldown.");
					PersistTargets();

					_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
					// One line per cycle, so the effect of the blacklist can be read from the log.
					var blockedByReason = string.Join(", ", _blacklist.GetAllBlacklisted().GroupBy(t => t.Reason).Select(g => $"{g.Key} {g.Count()}"));
					var targetsByState = string.Join(", ", _tbotInstance.UserData.farmTargets.GroupBy(t => t.State).Select(g => $"{g.Key} {g.Count()}"));
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"AutoFarm summary: {_tbotInstance.UserData.farmTargets.Count} known targets ({(targetsByState == "" ? "none" : targetsByState)}); blocked coordinates: {(blockedByReason == "" ? "none" : blockedByReason)}.");

					// The probes are awaited only in the last cycle (StopAfterFullScan); otherwise their reports are read at the start of the next cycle.
					if (stopAfterFullScan && scan.FinishedFullScan) {
						waitedForProbes = true;
						// Only AutoFarm's own probes count: the account-wide list also holds the user's and the Defender's, and waiting for those once stalled a cycle for 15 hours.
						int? ownProbeSeconds = _ownProbes.SecondsUntilAllReturned(_tbotInstance.UserData.fleets);
						if (ownProbeSeconds.HasValue) {
							int interval = (int) ((1000L * ownProbeSeconds.Value) + RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));
							_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Waiting {TimeSpan.FromMilliseconds(interval)} for all probes to return...");
							await Task.Delay(interval, _ct);
						}

						if (await RunAttackRound(slotsToLeaveFree) == AttackDispatchResult.StopWorker) {
							stop = true;
							return;
						}
					}
				}
			} catch (Exception e) {
				_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"AutoFarm Exception: {e.Message}");
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Stacktrace: {e.StackTrace}");
			} finally {
				PersistTargets();
				if (stopAfterFullScan && scan.FinishedFullScan) {
					stop = true;
				}

				if (_farmTargetCache != null) {
					await _farmTargetCache.Save();
				}

				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Attacked targets: {_tbotInstance.UserData.farmTargets.Where(t => t.State == FarmState.AttackSent).Count()}");
				// Without the wait, targets whose probes are still out are kept for the next cycle's report read; without ProbeRetry nothing would ever clean them up.
				if (waitedForProbes || _tbotInstance.InstanceSettings.AutoFarm.ProbeRetry == null)
					_tbotInstance.UserData.farmTargets.RemoveAll(t => t.State == FarmState.ProbesSent);
				// Undispatched AttackPending targets stay for the next cycle, but their report will be old by then and the defenses may have changed, so they are spied again before any attack.
				// Targets that came from a cached estimate (FastFarmMode) have no report to age: they stay AttackPending and are attacked at the start of the next cycle.
				int leftoverPending = _tbotInstance.UserData.farmTargets.Count(t => t.State == FarmState.AttackPending && !(t.Report?.IsEstimate ?? false));
				if (leftoverPending > 0) {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"{leftoverPending} undispatched pending attack(s) kept for the next cycle; they will be spied again first.");
					foreach (var leftover in _tbotInstance.UserData.farmTargets.Where(t => t.State == FarmState.AttackPending && !(t.Report?.IsEstimate ?? false)).ToList()) {
						// The old report is spent, so it cannot be picked up again from the inbox as if it were fresh.
						leftover.ConsumedReportId = leftover.Report?.ID > 0 ? leftover.Report.ID : leftover.ConsumedReportId;
						leftover.Report = null;
						leftover.State = FarmState.ProbesPending;
						leftover.RespyBeforeAttack = true;
					}
				}
				PersistTargets();
				if (!_tbotInstance.UserData.isSleeping) {
					if (stop) {
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Stopping feature.");
						await EndExecution();
					} else {
						var time = await _tbotOgameBridge.GetDateTime();
						_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
						long interval = RandomizeHelper.CalcRandomInterval(
							(int) _tbotInstance.InstanceSettings.AutoFarm.CheckIntervalMin,
							(int) _tbotInstance.InstanceSettings.AutoFarm.CheckIntervalMax);
						if (interval <= 0)
							interval = RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);
						// CheckIntervalMin/Max is the rest after the attack slots are filled; while probes are still out, the next cycle comes when they are back.
						long? fillRetry = GetFillRetryIntervalMs();
						if (fillRetry.HasValue && fillRetry.Value < interval)
							interval = fillRetry.Value;
						var newTime = time.AddMilliseconds(interval);
						ChangeWorkerPeriod(interval);
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
							$"Next autofarm check at {newTime.ToString()} (rechecking with any remaining fleet slots).");
						await _tbotOgameBridge.CheckCelestials();
					}
				}
			}
		}

		private async Task AutoFarmProcessReports() {
			// ScanOnly gates AttackPending here, covering live-scan and FastFarmMode targets alike; such a target is catalogued but never queued for an attack.
			bool scanOnly = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly")
				&& (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly;
			List<EspionageReportSummary> summaryReports;
			try {
				summaryReports = await _ogameService.GetEspionageReports() ?? new List<EspionageReportSummary>();
			} catch (Exception e) {
				// Report cleanup is best effort. A temporary OGame/API failure must not
				// prevent the attack phase from processing targets already marked pending.
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
					$"Unable to retrieve espionage reports; keeping existing attack-pending targets: {e.Message}");
				return;
			}

			foreach (var summary in summaryReports) {
				if (summary == null || summary.Type == EspionageReportType.Action)
					continue;
				ManualActivity.DetectManualActivityReport(summary);

				try {
					var report = await _ogameService.GetEspionageReport(summary.ID);
					if (report?.Coordinate == null) {
						_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm,
							$"Ignoring malformed espionage report {summary.ID}: no coordinate was returned.");
						continue;
					}
					if (_stateStore.HasConsumedReport(report.ID)) {
						_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
							$"Ignoring consumed espionage report {report.ID} for {report.Coordinate}.");
						await DeleteReportUnlessDefended(report);
						continue;
					}
					if (AutoFarmCooldownPolicy.IsExpired(report.Date, await _tbotOgameBridge.GetDateTime(), GetReportCooldown())) {
						await DeleteReportUnlessDefended(report);
						continue;
					}

					if (!IsWithinScanRange(report.Coordinate)) {
						continue;
					}

					if (_tbotInstance.UserData.farmTargets.Any(t => t.HasCoords(report.Coordinate))) {
						FarmTarget target;
						var matchingTarget = _tbotInstance.UserData.farmTargets.Where(t => t.HasCoords(report.Coordinate));
						if (matchingTarget.Count() == 0) {
							if (!report.IsInactive)
								continue;
							var galaxyInfo = await _ogameService.GetGalaxyInfo(report.Coordinate.Galaxy, report.Coordinate.System);
							var planet = galaxyInfo.Planets.FirstOrDefault(p => p != null && p.Inactive && !p.Administrator && !p.Banned && !p.Vacation && p.HasCoords(report.Coordinate));
							if (planet != null) {
								target = GetFarmTarget(planet);
								if (target == null)
									continue;
							} else {
								continue;
							}
						} else {
							target = matchingTarget.First();
						}

						if (!AutoFarmAttackPolicy.CanProcessReport(target, report)) {
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
								$"Ignoring already consumed or still active espionage report {report.ID} for {report.Coordinate}.");
							await DeleteReportUnlessDefended(report);
							continue;
						}

						if (AutoFarmAttackPolicy.IsRepeatedNonActionableReport(target, report)) {
							// The report is actually deleted here; without it, classified reports piled up in the in-game inbox forever.
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
								$"Report {report.ID} for {report.Coordinate} already classified as {target.State} in a previous cycle (nothing new to act on) - deleting duplicate copy.");
							await DeleteReportUnlessDefended(report);
							continue;
						}

						var newFarmTarget = target;

						if (target.Report != null && DateTime.Compare(report.Date, target.Report.Date) < 0) {
							await DeleteReportUnlessDefended(report);
							continue;
						}

						Buildables cargoShip;
						Enum.TryParse<Buildables>((string) _tbotInstance.InstanceSettings.AutoFarm.CargoType, true, out cargoShip);
						bool isUsingProbes = cargoShip == Buildables.EspionageProbe && _tbotInstance.UserData.serverData.ProbeCargo == 1 ? true : false;
						newFarmTarget.Report = report;
						// Reset probe retry tracking since we got a report
						newFarmTarget.ProbeRetryCount = 0;
						newFarmTarget.LastProbeSentAt = null;
						await CacheUpsertFromReport(report);
						// Anti-Bashing: the target may already be in the list from before the player retaliated.
						var (reportPlayerId, reportPlayerName) = GetPlayerOf(target.Celestial);
						if (_playersDatabase != null && _playersDatabase.IsBlacklisted(reportPlayerId, string.IsNullOrEmpty(reportPlayerName) ? report.Username : reportPlayerName)) {
							newFarmTarget.State = FarmState.NotSuitable;
							_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} not suitable - player {report.Username} retaliated against us before (Anti-Bashing).");
							await DeleteReportUnlessDefended(report);
							continue;
						}
						// Use shared MinimumResources from FarmTargetCache (persisted, applies to both FastFarm and AutoFarm)
						long minimumResources = GetPerTargetMinimumResources();
						var loot = report.Loot(_tbotInstance.UserData.userInfo.Class);
						if (_tbotInstance.InstanceSettings.AutoFarm.PreferedResource == "Metal" && loot.Metal > minimumResources
							|| _tbotInstance.InstanceSettings.AutoFarm.PreferedResource == "Crystal" && loot.Crystal > minimumResources
							|| _tbotInstance.InstanceSettings.AutoFarm.PreferedResource == "Deuterium" && loot.Deuterium > minimumResources
							|| (_tbotInstance.InstanceSettings.AutoFarm.PreferedResource == "" && loot.TotalResources > minimumResources)) {
							if (!report.HasFleetInformation || !report.HasDefensesInformation) {
								if (target.State == FarmState.ProbesRequired)
									newFarmTarget.State = FarmState.FailedProbesRequired;
								else if (target.State == FarmState.FailedProbesRequired)
									newFarmTarget.State = IsDefenseProbeEnabled() ? FarmState.ProbesExhausted : FarmState.NotSuitable;
								else if (target.State == FarmState.ProbesExhausted)
									newFarmTarget.State = FarmState.ProbesExhausted;
								else
									newFarmTarget.State = FarmState.ProbesRequired;

								_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Need more probes on {report.Coordinate}. Loot: {report.Loot(_tbotInstance.UserData.userInfo.Class)}");
							} else if (report.IsDefenceless(isUsingProbes)) {
								newFarmTarget.State = scanOnly ? FarmState.Idle : FarmState.AttackPending;
								_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"{(scanOnly ? "Suitable target catalogued (ScanOnly)" : "Attack pending")} on {report.Coordinate}. Loot: {report.Loot(_tbotInstance.UserData.userInfo.Class)}");
							} else if (GetAcceptableFleetLossPercentage() > 0) {
								// Feasibility of fighting through the garrison can only be checked once an origin is picked, so it is re-evaluated right before sending.
								newFarmTarget.State = scanOnly ? FarmState.Idle : FarmState.AttackPending;
								_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"{(scanOnly ? "Suitable target catalogued (ScanOnly)" : "Attack pending")} on {report.Coordinate} (defended - will simulate battle before sending). Loot: {report.Loot(_tbotInstance.UserData.userInfo.Class)}");
							} else {
								newFarmTarget.State = FarmState.NotSuitable;
								_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} not suitable - defences present.");
							bool blacklistActive = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist") &&
								SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "Active") &&
								(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active;
							if (blacklistActive) {
								int hoursUntilReset = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 48);
								_blacklist.AddTarget(report.Coordinate, BlacklistReason.HasDefense, hoursUntilReset);
								_farmTargetCache?.Blacklist(report.Coordinate, DateTime.UtcNow.AddHours(hoursUntilReset));
								if (!string.IsNullOrEmpty(report.Username)) {
									_blacklist.AddPlayer(report.Username, BlacklistReason.HasDefense, hoursUntilReset);
									_farmTargetCache?.BlacklistPlayer(report.Username, DateTime.UtcNow.AddHours(hoursUntilReset));
								}
								_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} blacklisted for {hoursUntilReset}h (defenses present).");
							}
							}
						} else {
							newFarmTarget.State = FarmState.NotSuitable;
							_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} not suitable - insufficient loot ({report.Loot(_tbotInstance.UserData.userInfo.Class)})");
							bool blacklistActiveLowRes = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist") &&
								SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "Active") &&
								(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active;
							if (blacklistActiveLowRes) {
								long minResources = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "MinimumResourcesToNotBlacklist", (long)500000);
								if (report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources < minResources) {
									int hoursUntilReset = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 48);
									_blacklist.AddTarget(report.Coordinate, BlacklistReason.LowResources, hoursUntilReset);
									_farmTargetCache?.Blacklist(report.Coordinate, DateTime.UtcNow.AddHours(hoursUntilReset));
									if (!string.IsNullOrEmpty(report.Username)) {
										_blacklist.AddPlayer(report.Username, BlacklistReason.LowResources, hoursUntilReset);
										_farmTargetCache?.BlacklistPlayer(report.Username, DateTime.UtcNow.AddHours(hoursUntilReset));
									}
									_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} blacklisted for {hoursUntilReset}h (low resources: {report.Loot(_tbotInstance.UserData.userInfo.Class)}).");
								}
							}
						}

						// NotSuitable is terminal, so the report is deleted now; ProbesRequired/FailedProbesRequired are kept because they still expect a follow-up probe.
						if (newFarmTarget.State == FarmState.NotSuitable && report.ID > 0) {
							try {
								await DeleteReportUnlessDefended(report);
							} catch (Exception e) {
								_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Unable to delete non-suitable espionage report {report.ID}: {e.Message}");
							}
						}

						_tbotInstance.UserData.farmTargets.Remove(target);
						_tbotInstance.UserData.farmTargets.Add(newFarmTarget);
					} else {
					bool processAllReports = (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ProcessAllReports") &&
						(bool) _tbotInstance.InstanceSettings.AutoFarm.ProcessAllReports) ||
						(SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist") &&
						SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ProcessAllReports") &&
						(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.ProcessAllReports);
					// Manual espionage of an active player is captured too, but forced to Idle below, so it never becomes an attack.
					if (processAllReports) {
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Processing report for {report.Coordinate} not scanned by TBot (ProcessAllReports enabled)...");
						var galaxyInfo = await _ogameService.GetGalaxyInfo(report.Coordinate.Galaxy, report.Coordinate.System);
						var planet = galaxyInfo.Planets.FirstOrDefault(p => p != null && !p.Administrator && !p.Banned && !p.Vacation && p.HasCoords(report.Coordinate));
						bool isActivePlayer = planet != null && !planet.Inactive;
						if (planet != null) {
							var target = GetFarmTarget(planet);
							if (target != null) {
								if (!AutoFarmAttackPolicy.CanProcessReport(target, report)) {
									_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
										$"Ignoring already consumed or still active espionage report {report.ID} for {report.Coordinate}.");
									await DeleteReportUnlessDefended(report);
									continue;
								}

								if (AutoFarmAttackPolicy.IsRepeatedNonActionableReport(target, report)) {
									// Same as the branch above: the ProcessAllReports path never called DeleteReport, so reports piled up in-game.
									_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm,
										$"Report {report.ID} for {report.Coordinate} already classified as {target.State} in a previous cycle (nothing new to act on) - deleting duplicate copy.");
									await DeleteReportUnlessDefended(report);
									continue;
								}

								var newFarmTarget = target;
								Buildables cargoShip;
								Enum.TryParse<Buildables>((string) _tbotInstance.InstanceSettings.AutoFarm.CargoType, true, out cargoShip);
								bool isUsingProbes = cargoShip == Buildables.EspionageProbe && _tbotInstance.UserData.serverData.ProbeCargo == 1 ? true : false;
								newFarmTarget.Report = report;
								// Reset probe retry tracking since we got a report
								newFarmTarget.ProbeRetryCount = 0;
								newFarmTarget.LastProbeSentAt = null;
								await CacheUpsertFromReport(report);
								// Use shared MinimumResources from FarmTargetCache (persisted, applies to both FastFarm and AutoFarm)
								long minimumResources = GetPerTargetMinimumResources();
								if (report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources > minimumResources) {
									if (report.HasFleetInformation && report.HasDefensesInformation) {
										if (report.IsDefenceless(isUsingProbes)) {
											newFarmTarget.State = (scanOnly || isActivePlayer) ? FarmState.Idle : FarmState.AttackPending;
											_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"{(isActivePlayer ? "Suitable target catalogued (active player, never attacked)" : scanOnly ? "Suitable target catalogued (ScanOnly)" : "Attack pending")} on {report.Coordinate}. Loot: {report.Loot(_tbotInstance.UserData.userInfo.Class)}");
										} else if (GetAcceptableFleetLossPercentage() > 0) {
											newFarmTarget.State = (scanOnly || isActivePlayer) ? FarmState.Idle : FarmState.AttackPending;
											_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"{(isActivePlayer ? "Suitable target catalogued (active player, never attacked)" : scanOnly ? "Suitable target catalogued (ScanOnly)" : "Attack pending")} on {report.Coordinate} (defended - will simulate battle before sending). Loot: {report.Loot(_tbotInstance.UserData.userInfo.Class)}");
										} else {
											newFarmTarget.State = FarmState.NotSuitable;
											bool blacklistActiveDefense2 = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist") &&
												(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active;
											if (blacklistActiveDefense2) {
												int hoursUntilReset = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 48);
												_blacklist.AddTarget(report.Coordinate, BlacklistReason.HasDefense, hoursUntilReset);
												_farmTargetCache?.Blacklist(report.Coordinate, DateTime.UtcNow.AddHours(hoursUntilReset));
												if (!string.IsNullOrEmpty(report.Username)) {
													_blacklist.AddPlayer(report.Username, BlacklistReason.HasDefense, hoursUntilReset);
													_farmTargetCache?.BlacklistPlayer(report.Username, DateTime.UtcNow.AddHours(hoursUntilReset));
												}
												_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} blacklisted for {hoursUntilReset}h (defenses present).");
											}
										}
									}
								} else {
									newFarmTarget.State = FarmState.NotSuitable;
									bool blacklistActiveLowRes2 = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "Blacklist") &&
										(bool) _tbotInstance.InstanceSettings.AutoFarm.Blacklist.Active;
									if (blacklistActiveLowRes2) {
										long minResources = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "MinimumResourcesToNotBlacklist", (long)500000);
										if (report.Loot(_tbotInstance.UserData.userInfo.Class).TotalResources < minResources) {
											int hoursUntilReset = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm.Blacklist, "ResetAfterHours", 48);
											_blacklist.AddTarget(report.Coordinate, BlacklistReason.LowResources, hoursUntilReset);
											_farmTargetCache?.Blacklist(report.Coordinate, DateTime.UtcNow.AddHours(hoursUntilReset));
											if (!string.IsNullOrEmpty(report.Username)) {
												_blacklist.AddPlayer(report.Username, BlacklistReason.LowResources, hoursUntilReset);
												_farmTargetCache?.BlacklistPlayer(report.Username, DateTime.UtcNow.AddHours(hoursUntilReset));
											}
											_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} blacklisted for {hoursUntilReset}h (low resources: {report.Loot(_tbotInstance.UserData.userInfo.Class)}).");
										}
									}
								}

								// NotSuitable is terminal here too, so the report is deleted.
								if (newFarmTarget.State == FarmState.NotSuitable && report.ID > 0) {
									try {
										await DeleteReportUnlessDefended(report);
									} catch (Exception e) {
										_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Unable to delete non-suitable espionage report {report.ID}: {e.Message}");
									}
								}

								_tbotInstance.UserData.farmTargets.Remove(target);
								_tbotInstance.UserData.farmTargets.Add(newFarmTarget);
							}
						}
					} else {
						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Target {report.Coordinate} not scanned by TBot, ignoring...");
					}
					}
				} catch (Exception e) {
					_tbotInstance.log(LogLevel.Error, LogSender.AutoFarm, $"AutoFarmProcessReports Exception: {e.Message}");
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Stacktrace: {e.StackTrace}");
					continue;
				}
			}
			// No bulk report deletion on purpose: every finished report is deleted individually, and a bulk call would also wipe reports still in use and the player's manual espionage.
		}
	}
}
