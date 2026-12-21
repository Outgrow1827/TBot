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
	// Probe building at an AutoFarm origin that has too few probes, taken out of RunScanPhase unchanged apart from the loop exits.
	public partial class AutoFarmWorker {
		private async Task<ProbeBuildOutcome> BuildMissingProbes(SpyOriginResult bestOrigin, Dictionary<int, long> celestialProbes, int neededProbes, int rangeIndex, int galaxy, int system) {
			if (_tbotInstance.UserData.isSleeping) {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping {bestOrigin.Origin.ToString()}: sleep mode active, not building probes.");
				return ProbeBuildOutcome.StopTargets;
			}

			var tempCelestial = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Constructions);
			if (tempCelestial.Constructions.BuildingID == (int) Buildables.Shipyard || tempCelestial.Constructions.BuildingID == (int) Buildables.NaniteFactory) {
				Buildables buildingInProgress = (Buildables) tempCelestial.Constructions.BuildingID;
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping {tempCelestial.ToString()}: {buildingInProgress.ToString()} is upgrading.");
				SaveScanCursor(rangeIndex, galaxy, system);
				return ProbeBuildOutcome.StopTargets;
			}

			tempCelestial = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Productions);
			if (tempCelestial.Productions.Any(p => p.ID == (int) Buildables.EspionageProbe)) {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Skipping {tempCelestial.ToString()}: Probes already building.");
				SaveScanCursor(rangeIndex, galaxy, system);
				return ProbeBuildOutcome.StopTargets;
			}

			var buildProbes = neededProbes - celestialProbes[bestOrigin.Origin.ID];
			var cost = _calculationService.CalcPrice(Buildables.EspionageProbe, (int) buildProbes);
			tempCelestial = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Resources);
			if (tempCelestial.Resources.IsEnoughFor(cost)) {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"{tempCelestial.ToString()}: Building {buildProbes}x{Buildables.EspionageProbe.ToString()}");

				try {
					await _ogameService.BuildShips(tempCelestial, Buildables.EspionageProbe, buildProbes);
					tempCelestial = await _tbotOgameBridge.UpdatePlanet(tempCelestial, UpdateTypes.Facilities);
					int interval = (int) (_calculationService.CalcProductionTime(Buildables.EspionageProbe, (int) buildProbes, _tbotInstance.UserData.serverData, tempCelestial.Facilities) * 1000 + RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Production succesfully started. Waiting {TimeSpan.FromMilliseconds(interval)} for build order to finish...");
					await Task.Delay(interval, _ct);
					// Refresh the cached probe count after the build finished, otherwise the
					// dispatch below still sees the pre-build number and skips the target.
					var rebuiltCelestial = await _tbotOgameBridge.UpdatePlanet(bestOrigin.Origin, UpdateTypes.Ships);
					celestialProbes[bestOrigin.Origin.ID] = rebuiltCelestial.Ships.EspionageProbe;
				} catch {
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoFarm, "Unable to start ship production.");
				}
			} else {
				_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, "Not enough resources to build probes.");
				_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
				var spyMissions = _calculationService.GetMissionsInProgress(bestOrigin.Origin.Coordinate, Missions.Spy, _tbotInstance.UserData.fleets);
				if (spyMissions.Any()) {
					var spyMissionToWait = spyMissions.OrderBy(c => c.BackIn).First();
					int interval = (int) ((1000 * spyMissionToWait.BackIn) + RandomizeHelper.CalcRandomInterval(IntervalType.LessThanASecond));
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Waiting {TimeSpan.FromMilliseconds(interval)} for spy mission to return...");
					await Task.Delay(interval);
				} else {
					_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"There are not enough probes or resources to build them. Skipping this AutoFarm Execution.");
					SaveScanCursor(rangeIndex, galaxy, system);
					return ProbeBuildOutcome.StopScan;
				}
			}
			return ProbeBuildOutcome.Continue;
		}
	}
}
