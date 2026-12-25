using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Tbot.Common.Settings;
using Tbot.Helpers;
using TBot.Common.Logging;
using TBot.Ogame.Infrastructure;
using TBot.Ogame.Infrastructure.Enums;
using Tbot.Services;

namespace Tbot.Workers {
	public class LithiumConversionWorker : WorkerBase {
		private readonly ITBotOgamedBridge _tbotOgameBridge;
		private readonly IOgameService _ogameService;

		public LithiumConversionWorker(ITBotMain parentInstance, ITBotOgamedBridge tbotOgameBridge, IOgameService ogameService) :
			base(parentInstance) {
			_tbotOgameBridge = tbotOgameBridge;
			_ogameService = ogameService;
		}

		private dynamic Settings => _tbotInstance.InstanceSettings.Brain.LithiumConversion;

		protected override async Task Execute() {
			try {
				DoLog(LogLevel.Information, "Starting LithiumConversion...");
				if (!SettingsService.IsSettingSet(Settings, "Active") || !(bool) Settings.Active) {
					DoLog(LogLevel.Information, "LithiumConversion is disabled.");
					return;
				}
				if (!SettingsService.IsSettingSet(Settings, "Planet")) {
					DoLog(LogLevel.Warning, "LithiumConversion is active but has no Planet entries.");
					return;
				}
				var planets = Settings.Planet;
				var known = await _tbotOgameBridge.UpdatePlanets(UpdateTypes.Ships);
				foreach (var p in planets) {
					string resource = SettingsService.IsSettingSet(p, "Resource") ? (string) p.Resource : "deuterium";
					int workload = SettingsService.IsSettingSet(p, "Workload") ? (int) p.Workload : 100;
					string spaceObjectId = $"{p.Galaxy}:{p.System}:{p.Position}";
					int galaxy = Convert.ToInt32(p.Galaxy), system = Convert.ToInt32(p.System), position = Convert.ToInt32(p.Position);
					// The conversion runs on the planet it is sent to, so its ID is resolved here instead of using the panel's selection.
					var planet = known.FirstOrDefault(c => c?.Coordinate != null && c.Coordinate.Type == Celestials.Planet &&
						c.Coordinate.Galaxy == galaxy && c.Coordinate.System == system && c.Coordinate.Position == position);
					if (planet == null) {
						DoLog(LogLevel.Warning, $"LithiumConversion planet {spaceObjectId} matches none of your planets: skipped.");
						continue;
					}
					DoLog(LogLevel.Information,
						$"LithiumConversion planet {spaceObjectId} -> resource={resource}, workload={workload}");
					try {
						var started = await _ogameService.OrionStartLithiumConversion(planet.ID, resource, workload);
						DoLog(LogLevel.Information,
							$"LithiumConversion start for {spaceObjectId}: {(started.Success ? "OK" : "failed: " + started.Message)}");
					} catch (Exception ex) {
						DoLog(LogLevel.Error, $"LithiumConversion start error for {spaceObjectId}: {ex.Message}");
					}
				}
			} catch (Exception e) {
				DoLog(LogLevel.Error, $"An error occured: {e.Message}");
				DoLog(LogLevel.Debug, e.StackTrace);
			} finally {
				long interval = RandomizeHelper.CalcRandomInterval(
					SettingsService.IsSettingSet(Settings, "CheckIntervalMin") ? (int) Settings.CheckIntervalMin : 30,
					SettingsService.IsSettingSet(Settings, "CheckIntervalMax") ? (int) Settings.CheckIntervalMax : 60);
				ChangeWorkerPeriod(interval);
				var now = await _tbotOgameBridge.GetDateTime();
				DoLog(LogLevel.Information, $"Next LithiumConversion check at {now.AddMilliseconds(interval)}");
			}
		}

		public override bool IsWorkerEnabledBySettings() {
			try {
				return (bool) _tbotInstance.InstanceSettings.Brain.LithiumConversion.Active;
			} catch (Exception) {
				return false;
			}
		}

		public override string GetWorkerName() => "LithiumConversion";
		public override Feature GetFeature() => Feature.LithiumConversion;
		public override LogSender GetLogSender() => LogSender.LithiumConversion;
	}
}
