using Microsoft.Extensions.Logging;
using Serilog.Events;
using Tbot.Includes;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// Real case 2026-11-15: universe fleet speeds were peaceful 8, war 2; anomaly flights took about 3.4x the peaceful estimate.
	public class AnomalyFlightSpeedTests {
		private class NoOpLogger : ILoggerService<CalculationService> {
			public void WriteLog(LogLevel level, LogSender source, string message) { }
			public void ConfigureLogging(string logPath) { }
			public void AddTelegramLogger(string botToken, string chatId) { }
			public void RemoveTelegramLogger() { }
			public bool IsTelegramLoggerEnabled() => false;
			public void SetTelegramLoggerLogLevel(LogEventLevel logLevel) { }
			public LogEventLevel GetTelegramLoggerLevel() => LogEventLevel.Information;
		}

		private static readonly ServerData Server = new() { Galaxies = 9, Systems = 499, SpeedFleetPeaceful = 8, SpeedFleetWar = 2, SpeedFleetHolding = 8, GlobalDeuteriumSaveFactor = 1 };
		private static readonly Coordinate From = new(8, 200, 6);
		private static readonly Coordinate To = new(8, 62, 2, Celestials.DeepSpace);

		private static long Flight(Missions mission) {
			var calc = new CalculationService(new NoOpLogger(), ogameService: null);
			return calc.CalcFlightTime(From, To, new Ships { LargeCargo = 10 }, mission, Speeds.HundredPercent, new Researches { CombustionDrive = 10, ImpulseDrive = 8, HyperspaceDrive = 6 }, Server);
		}

		[Fact]
		public void AnomalyEncounterFliesAtWarSpeedLikeAnAttack() {
			Assert.Equal(Flight(Missions.Attack), Flight(Missions.AnomalyEncounter));
		}

		[Fact]
		public void AnomalyEncounterTakesLongerThanAPeacefulMission() {
			Assert.True(Flight(Missions.AnomalyEncounter) > 3 * Flight(Missions.Transport));
		}
	}
}
