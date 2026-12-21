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
	// Cached-estimate part of AutoFarmWorker: extrapolates a target's resources from the cache so a probe can be skipped.
	public partial class AutoFarmWorker {
		// Moons are cached and farmed by default; FastFarmIncludeMoons=false leaves them out of the FastFarm cache.
		private bool GetFastFarmIncludeMoons() =>
			!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "FastFarmIncludeMoons")
				|| (bool) _tbotInstance.InstanceSettings.AutoFarm.FastFarmIncludeMoons;

		// Extrapolates a cached target's resources from the last report using its mines, so a probe can be skipped.
		private Resources EstimateCurrentResources(FarmTargetCacheEntry entry, DateTime now) {
			if (entry.Buildings == null || entry.LastReportDate == null || entry.LastKnownResources == null)
				return entry.LastKnownResources ?? new Resources();

			var elapsedHours = (now - entry.LastReportDate.Value).TotalHours;
			if (elapsedHours <= 0)
				return entry.LastKnownResources;

			var planetStub = new Planet {
				Coordinate = entry.Coordinate,
				Buildings = entry.Buildings,
				Temperature = entry.Temperature ?? new Temperature { Min = 20, Max = 40 }
			};
			// The target's own class, not ours: a Collector produces 25% more.
			var hourly = _calculationService.CalcPlanetHourlyProduction(
				planetStub,
				(int) _tbotInstance.UserData.serverData.Speed,
				researches: _tbotInstance.UserData.researches,
				playerClass: entry.PlayerClass ?? CharacterClass.NoClass);

			return entry.LastKnownResources.Sum(new Resources(
				metal: (long) (hourly.Metal * elapsedHours),
				crystal: (long) (hourly.Crystal * elapsedHours),
				deuterium: (long) (hourly.Deuterium * elapsedHours)));
		}

		private EspionageReport BuildEstimatedReport(FarmTargetCacheEntry entry, Resources estimatedResources) =>
			new EspionageReport {
				Coordinate = entry.Coordinate,
				Date = entry.LastReportDate ?? DateTime.UtcNow,
				IsInactive = entry.IsInactive,
				IsEstimate = true,
				Metal = estimatedResources.Metal,
				Crystal = estimatedResources.Crystal,
				Deuterium = estimatedResources.Deuterium,
				HasFleetInformation = true,
				HasDefensesInformation = true,
				HasBuildingsInformation = true
			};

		private bool MeetsMinimumLoot(Resources loot) {
			long minimum = GetPerTargetMinimumResources();
			return (string) _tbotInstance.InstanceSettings.AutoFarm.PreferedResource switch {
				"Metal" => loot.Metal > minimum,
				"Crystal" => loot.Crystal > minimum,
				"Deuterium" => loot.Deuterium > minimum,
				_ => loot.TotalResources > minimum
			};
		}

		// A fresh cache entry with confirmed no defenses is extrapolated to the current resources and the probe is skipped. True when the target needs no probe this cycle.
		private async Task<bool> TryUseCachedEstimate(FarmTarget target) {
			bool scanOnly = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoFarm, "ScanOnly") && (bool) _tbotInstance.InstanceSettings.AutoFarm.ScanOnly;
			var entry = _farmTargetCache?.Get(target.Celestial.Coordinate);
			if (scanOnly || entry?.LastReportDate == null)
				return false;

			var now = await _tbotOgameBridge.GetDateTime();
			var reportAge = now - entry.LastReportDate.Value;

			if (entry.HasDefenses == true) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Skipping {target} due to known defenses.");
				return true;
			}

			// Defenses never confirmed by a report (low espionage level): a full-fleet attack on that guess is a blind attack, so the target is probed instead.
			if (entry.HasDefenses != false)
				return false;

			// The attack phase aborts on reports older than MaxReportAgeMinutesForAttack, so an older estimate would loop between estimate and abort without ever probing.
			int maxReportAgeMinutes = SettingsService.GetSetting(_tbotInstance.InstanceSettings.AutoFarm, "MaxReportAgeMinutesForAttack", 120);
			if (reportAge.TotalMinutes > maxReportAgeMinutes)
				return false;

			var syntheticReport = BuildEstimatedReport(entry, EstimateCurrentResources(entry, now));
			var loot = syntheticReport.Loot(_tbotInstance.UserData.userInfo.Class);
			if (!MeetsMinimumLoot(loot)) {
				_tbotInstance.log(LogLevel.Debug, LogSender.AutoFarm, $"Cached estimate for {target} is below the threshold, probing instead.");
				return false;
			}

			_tbotInstance.log(LogLevel.Information, LogSender.AutoFarm, $"Using extrapolated data for {target}, skipping the probe. Estimated loot: {loot}");
			target.Report = syntheticReport;
			target.State = FarmState.AttackPending;
			return true;
		}

		// After an attack the stored resources are no longer valid; clearing them keeps the cache from re-attacking the same target on old data.
		private async Task ClearCachedResources(Coordinate coordinate) {
			var entry = _farmTargetCache?.Get(coordinate);
			if (entry == null)
				return;
			entry.LastKnownResources = null;
			await _farmTargetCache.Upsert(entry);
		}
	}
}
