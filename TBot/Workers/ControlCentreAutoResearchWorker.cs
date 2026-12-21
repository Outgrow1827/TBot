using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Tbot.Common.Settings;
using Tbot.Helpers;
using Tbot.Includes;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Model;
using TBot.Ogame.Infrastructure;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Workers {
	// Improves the Control Centre buildings (anomaly technologies) of every planet up to ControlCentreAutoResearch.TargetLevels.
	public class ControlCentreAutoResearchWorker : WorkerBase {
		private readonly IOgameService _ogameService;
		private readonly ICalculationService _calculationService;
		private readonly ITBotOgamedBridge _tbotOgameBridge;

		public ControlCentreAutoResearchWorker(ITBotMain parentInstance, IOgameService ogameService, ICalculationService calculationService, ITBotOgamedBridge tbotOgameBridge) :
			base(parentInstance) {
			_ogameService = ogameService;
			_calculationService = calculationService;
			_tbotOgameBridge = tbotOgameBridge;
		}

		private dynamic Settings => _tbotInstance.InstanceSettings.Brain.ControlCentreAutoResearch;

		// Missing or 0 keys mean "leave that building alone".
		private Dictionary<long, int> ReadTargets() {
			var targets = new Dictionary<long, int>();
			if (!SettingsService.IsSettingSet(Settings, "TargetLevels"))
				return targets;
			foreach (var (key, id) in ControlCentreResearchPolicy.Order) {
				if (SettingsService.IsSettingSet(Settings.TargetLevels, key))
					targets[id] = (int) Settings.TargetLevels[key];
			}
			return targets;
		}

		protected override async Task Execute() {
			try {
				DoLog(LogLevel.Information, "Starting ControlCentreAutoResearch...");
				if (!_tbotInstance.UserData.isSleeping) {
					var targets = ReadTargets();
					if (!targets.Values.Any(t => t > 0)) {
						DoLog(LogLevel.Information, "No target level is set, nothing to improve.");
					} else {
						await ImprovePlanets(targets);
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
				DoLog(LogLevel.Information, $"Next ControlCentreAutoResearch check at {now.AddMilliseconds(interval)}");
			}
		}

		private async Task ImprovePlanets(Dictionary<long, int> targets) {
			var planets = (await _tbotOgameBridge.UpdatePlanets(UpdateTypes.Fast)).Where(c => c.Coordinate.Type == Celestials.Planet).ToList();
			List<Celestial> excluded = SettingsService.IsSettingSet(Settings, "Exclude") ? _calculationService.ParseCelestialsList(Settings.Exclude, planets) : new List<Celestial>();
			foreach (var planet in planets.Where(p => !excluded.Any(e => e.ID == p.ID))) {
				var technologies = await _ogameService.GetOrionTechnologies(planet.ID) ?? new List<OrionTechnology>();
				var next = ControlCentreResearchPolicy.Next(technologies, targets);
				if (next == null)
					continue;
				var result = await _ogameService.OrionUpgradeTechnology(planet.ID, (int) next.Value);
				DoLog(result.Success ? LogLevel.Information : LogLevel.Warning, $"{planet.Coordinate} improve {next}: {result.Message}");
			}
		}

		public override bool IsWorkerEnabledBySettings() {
			try {
				return (bool) Settings.Active;
			} catch (Exception) {
				return false;
			}
		}

		public override string GetWorkerName() => "ControlCentreAutoResearch";
		public override Feature GetFeature() => Feature.ControlCentreAutoResearch;
		public override LogSender GetLogSender() => LogSender.ControlCentreAutoResearch;
	}
}
