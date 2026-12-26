using System;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Tbot.Common.Settings;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	// Optional AutoFarm cargo trace. Everything is off unless AutoFarm.CargoDiagnostics.Active is true.
	// BlockFleetDispatch (off by default) stops AutoFarm fleets and cargo/probe builds while tracing.
	public static class AutoFarmCargoDiagnostics {
		public static bool Enabled(ITBotMain host) => SettingFlag.Read(Flag(host, "Active"), false).Value;

		public static bool BlocksDispatch(ITBotMain host) => Enabled(host) && SettingFlag.Read(Flag(host, "BlockFleetDispatch"), false).Value;

		public static void Write(ITBotMain host, string stage, Celestial origin, object values) {
			if (!Enabled(host))
				return;
			host.log(LogLevel.Information, LogSender.AutoFarm, "CargoDiagnostic " + JsonConvert.SerializeObject(new {
				Utc = DateTime.UtcNow,
				Stage = stage,
				OriginId = origin?.ID,
				OriginType = origin?.Coordinate?.Type.ToString(),
				Values = values
			}));
		}

		private static object Flag(ITBotMain host, string name) {
			try {
				dynamic diagnostics = host.InstanceSettings.AutoFarm?.CargoDiagnostics;
				return diagnostics == null ? null : (object) diagnostics[name];
			} catch (Exception) {
				return null;
			}
		}
	}
}
