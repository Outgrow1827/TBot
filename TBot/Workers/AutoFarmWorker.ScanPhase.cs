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
	// Scan phase of the AutoFarm cycle: galaxy scan and probe dispatch, taken out of Execute unchanged.
	public partial class AutoFarmWorker {
		// Milliseconds until the AutoFarm probes that are out are back, or null when the normal check interval applies (ScanOnly, every attack slot taken, or no probe out).
		private long? GetFillRetryIntervalMs() {
			if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly") && (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly)
				return null;
			var cargoType = GetConfiguredCargoType();
			var fleets = _tbotInstance.UserData.fleets ?? new List<Fleet>();
			int attacksOut = fleets.Count(f => f.Mission == Missions.Attack && AutoFarmSlotPlanner.IsOwnedFleet(f, cargoType));
			int attackSlots = Math.Max(0, CalcAutoFarmMaxSlots(cargoType) - attacksOut);
			int? seconds = AutoFarmScanPlanner.FillRetryDelaySeconds(attackSlots, _ownProbes.SecondsUntilAllReturned(fleets));
			return seconds.HasValue ? 1000L * seconds.Value + RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds) : null;
		}

		// The scan stops once the targets that reach MinimumResources, plus the probes still out for their reports, fill the attack slots the next attack round can use; it resumes at the next check interval.
		private bool HasEnoughTargetsForAttackSlots(Buildables cargoType, out int candidates, out int attackSlots) {
			var fleets = _tbotInstance.UserData.fleets ?? new List<Fleet>();
			int attacksOut = fleets.Count(f => f.Mission == Missions.Attack && AutoFarmSlotPlanner.IsOwnedFleet(f, cargoType));
			attackSlots = Math.Max(0, CalcAutoFarmMaxSlots(cargoType) - attacksOut);
			long minimumResources = GetPerTargetMinimumResources();
			var userClass = _tbotInstance.UserData.userInfo.Class;
			int pendingQualified = _tbotInstance.UserData.farmTargets
				.Count(t => t.State == FarmState.AttackPending && t.Report != null && IsWithinScanRange(t.Celestial.Coordinate) && t.Report.Loot(userClass).TotalResources >= minimumResources);
			int probesOut = _tbotInstance.UserData.farmTargets.Count(t => t.State == FarmState.ProbesSent && IsWithinScanRange(t.Celestial.Coordinate));
			candidates = pendingQualified + probesOut;
			return AutoFarmScanPlanner.AttackSlotsAreCovered(pendingQualified, probesOut, attackSlots);
		}

		private async Task<bool> RunScanPhase(List<Celestial> farmOrigins, Dictionary<int, long> celestialProbes, int slotsToLeaveFree, int freeSlots, ScanCycleState scan) {

			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, "Detecting farm targets...");
			bool stopAutoFarm = false;
			Buildables scanCargoType = GetConfiguredCargoType();

			var scanRanges = ((IEnumerable<dynamic>)_tbotInstance.InstanceSettings.AutoFarm.ScanRange).ToList();

			var orderedRanges = scanRanges
				.OrderBy(r => (int)r.Galaxy)
				.ThenBy(r => (int)r.StartSystem)
				.ToList();

			if (!orderedRanges.Any()) {
				_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, "No scan ranges match galaxies with planets. Skipping AutoFarm.");
				stopAutoFarm = true;
			}

			// Build a global list of all systems to visit across all ranges,
			// then sort by distance from AutoFarm.Origin (closest first).
			var farmOriginsForScan = GetFarmOrigins();
				var allSystems = BuildSystemVisitOrder(orderedRanges, farmOriginsForScan);

			// If resuming, find where we left off and start from there
			int resumeIndex = 0;
			if (_tbotInstance.UserData.autoFarmLastGalaxy != 0 || _tbotInstance.UserData.autoFarmLastSystem != 0) {
				resumeIndex = allSystems.FindIndex(t => t.Galaxy == _tbotInstance.UserData.autoFarmLastGalaxy && t.System == _tbotInstance.UserData.autoFarmLastSystem);
				if (resumeIndex < 0) resumeIndex = 0;
			}

			for (int sysIdx = resumeIndex; sysIdx < allSystems.Count; sysIdx++) {
				if (stopAutoFarm)
					break;
				if (HasEnoughTargetsForAttackSlots(scanCargoType, out _, out _))
					break;

				int galaxy = allSystems[sysIdx].Galaxy;
				int system = allSystems[sysIdx].System;
				int rangeIndex = allSystems[sysIdx].RangeIndex;

				bool excludeSystem = ShouldExcludeSystem(galaxy, system);
				if (excludeSystem)
					continue;

				List<Celestial> scannedTargets;
				try {
					scannedTargets = await GetScannedTargetsFromGalaxy(galaxy, system);
				} catch (Exception e) {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Skipping system {galaxy}:{system} after scan failure: {e.Message}");
					_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Scan failure details for {galaxy}:{system}: {e}");
					continue;
				}

				if (scannedTargets == null) {
					scan.SkippedEmptySystems++;
					continue;
				}

				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Found {scannedTargets.Count} targets on System {galaxy}:{system}");

				if (!scannedTargets.Any()) {
					continue;
				}

				if ((bool)_tbotInstance.InstanceSettings.AutoFarm.ExcludeMoons == false) {
					AddMoons(scannedTargets);
				}

				// Order targets by distance from AutoFarm.Origin (closest first)
				scannedTargets = scannedTargets
					.OrderBy(t => GetMinDistanceFromOrigins(t.Coordinate, farmOriginsForScan))
					.ToList();

				foreach (Celestial planet in scannedTargets) {
						if (stopAutoFarm)
							break;
						if (!await IsTargetInMinimumRank(planet, scannedTargets)) {
							continue;
						}


						if (HasEnoughTargetsForAttackSlots(scanCargoType, out _, out _)) {
							SaveScanCursor(rangeIndex, galaxy, system);
							stopAutoFarm = true;
							break;
						}

						if (ShouldExcludePlanet(planet))
							continue;

						var target = GetFarmTarget(planet);
						if (target == null)
							continue;

						if (target.State == FarmState.ProbesPending && await TryUseCachedEstimate(target))
							continue;

						List<Celestial> tempCelestials = farmOrigins;

						List<Celestial> closestCelestials = tempCelestials
							.OrderByDescending(planet => planet.Coordinate.Type == Celestials.Moon)
							.OrderBy(c => _calculationService.CalcDistance(c.Coordinate, target.Celestial.Coordinate, _tbotInstance.UserData.serverData)).ToList();

						if (!closestCelestials.Any()) {
							_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"No origin celestials available. Skipping target {target.Celestial.ToString()}");
							continue;
						}


						int neededProbes = GetNeededProbes(target);

						await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.LessThanFiveSeconds), _ct);

						_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
						_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
						var slotBudget = GetCurrentSlotBudget(GetConfiguredCargoType());
						if (slotBudget.AvailableSlots <= 0) {
							_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
								$"AutoFarm slot budget exhausted ({slotBudget.OwnedSlots}/{slotBudget.MaxSlots}); pausing further probes.");
							SaveScanCursor(rangeIndex, galaxy, system);
							stopAutoFarm = true;
							break;
						}

						var bestOrigin = await GetBestOrigin(closestCelestials,
							celestialProbes,
							target,
							neededProbes,
							slotsToLeaveFree,
							freeSlots);

						freeSlots = bestOrigin.FreeSlots;

						_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Best origin found: {bestOrigin.Origin.Name} ({bestOrigin.Origin.Coordinate.ToString()})");

						if (_calculationService.GetMissionsInProgress(bestOrigin.Origin.Coordinate, Missions.Spy, _tbotInstance.UserData.fleets).Any(f => _ownProbes.Owns(f.ID) && f.Destination.IsSame(target.Celestial.Coordinate))) {
							_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Probes already on route towards {target.ToString()}.");
							continue;
						}
						if (_calculationService.GetMissionsInProgress(bestOrigin.Origin.Coordinate, Missions.Attack, _tbotInstance.UserData.fleets).Any(f => f.Destination.IsSame(target.Celestial.Coordinate) && f.ReturnFlight == false)) {
							_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Attack already on route towards {target.ToString()}.");
							continue;
						}

						if (celestialProbes[bestOrigin.Origin.ID] < neededProbes) {
							var tempCelestial = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Ships);
							celestialProbes.Remove(bestOrigin.Origin.ID);
							celestialProbes.Add(bestOrigin.Origin.ID, tempCelestial.Ships.EspionageProbe);
						}

						if (celestialProbes[bestOrigin.Origin.ID] < neededProbes) {
							_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, $"Insufficient probes ({celestialProbes[bestOrigin.Origin.ID]}/{neededProbes}).");
							if (!AutoFarmCargoDiagnostics.BlocksDispatch(_tbotInstance) && SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "BuildProbes") && _tbotInstance.InstanceSettings.AutoFarm.BuildProbes == true) {
								var probeBuild = await BuildMissingProbes(bestOrigin, celestialProbes, neededProbes, rangeIndex, galaxy, system);
								if (probeBuild == ProbeBuildOutcome.StopTargets)
									break;
								if (probeBuild == ProbeBuildOutcome.StopScan) {
									stopAutoFarm = true;
									break;
								}
							}
						}

						if (celestialProbes[bestOrigin.Origin.ID] >= neededProbes) {

							Ships ships = new();
							ships.Add(Buildables.EspionageProbe, neededProbes);

							_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Spying {target.ToString()} from {bestOrigin.Origin.ToString()} with {neededProbes} probes.");

							_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
							_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
							slotBudget = GetCurrentSlotBudget(GetConfiguredCargoType());
						if (slotBudget.AvailableSlots <= 0) {
							_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
								$"AutoFarm slot budget exhausted ({slotBudget.OwnedSlots}/{slotBudget.MaxSlots}); no probe dispatched.");
							SaveScanCursor(rangeIndex, galaxy, system);
							stopAutoFarm = true;
							break;
						}

							bestOrigin.Origin = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Ships);
							var availableProbes = bestOrigin.Origin.Ships.EspionageProbe;

							if (availableProbes < neededProbes) {
								_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm,
									$"Insufficient probes on {bestOrigin.Origin.ToString()} ({availableProbes}/{neededProbes}). Skipping {target.ToString()}.");
								continue;
							}

							var fleetId = await _fleetScheduler.SendFleet(bestOrigin.Origin, ships, target.Celestial.Coordinate, Missions.Spy, Speeds.HundredPercent, null, _tbotInstance.UserData.userInfo.Class, false, true);
							_ownProbes.Register(fleetId);

							if (fleetId > (int) SendFleetCode.GenericError) {
								freeSlots--;
								celestialProbes[bestOrigin.Origin.ID] -= neededProbes;

								if (target.State == FarmState.ProbesRequired || target.State == FarmState.FailedProbesRequired)
									continue;

								_tbotInstance.UserData.farmTargets.Remove(target);
								target.State = FarmState.ProbesSent;
								target.LastProbeSentAt = await _tbotOgameBridge.GetDateTime();
								_tbotInstance.UserData.farmTargets.Add(target);

								continue;
							} else if (fleetId == (int) SendFleetCode.AfterSleepTime) {
								return true;
							} else if (fleetId == (int) SendFleetCode.NotEnoughSlots) {
								_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, "Another worker took the last available slot; pausing AutoFarm instead of retrying repeatedly.");
								SaveScanCursor(rangeIndex, galaxy, system);
								stopAutoFarm = true;
								break;
							} else {
								continue;
							}
						}
					}
				}

			if (!stopAutoFarm && orderedRanges.Any()) {
					FinishFullScan(scan);
				 }
			return false;
		}
	}
}
