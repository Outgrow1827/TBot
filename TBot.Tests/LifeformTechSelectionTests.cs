using Microsoft.Extensions.Logging;
using Serilog.Events;
using Tbot.Includes;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// GetNextLFTechToBuild returned None on its first iteration (None: 0 <= 0), and the techs the player never picked were not skipped.
	public class LifeformTechSelectionTests {
		private class NoOpLogger : ILoggerService<CalculationService> {
			public void WriteLog(LogLevel level, LogSender source, string message) { }
			public void ConfigureLogging(string logPath) { }
			public void AddTelegramLogger(string botToken, string chatId) { }
			public void RemoveTelegramLogger() { }
			public bool IsTelegramLoggerEnabled() => false;
			public void SetTelegramLoggerLogLevel(LogEventLevel logLevel) { }
			public LogEventLevel GetTelegramLoggerLevel() => LogEventLevel.Information;
		}

		private static LFTechs AllowEverything() => new() {
			IntergalacticEnvoys = 99, VolcanicBatteries = 99, HighPerformanceExtractors = 99, AcousticScanning = 99
		};

		[Fact]
		public void PicksATechThePlayerSelectedEvenAtLevelZero() {
			var service = new CalculationService(new NoOpLogger(), ogameService: null);
			var planet = new Planet { LFTechs = new LFTechs { VolcanicBatteries = 0 } };

			Assert.Equal(LFTechno.VolcanicBatteries, service.GetNextLFTechToBuild(planet, AllowEverything()));
		}

		[Fact]
		public void SkipsTechsThePlayerNeverSelected() {
			var service = new CalculationService(new NoOpLogger(), ogameService: null);
			var planet = new Planet { LFTechs = new LFTechs { AcousticScanning = 3 } };

			Assert.Equal(LFTechno.AcousticScanning, service.GetNextLFTechToBuild(planet, AllowEverything()));
		}

		[Fact]
		public void ReturnsNoneWhenNothingWasSelectedOrAllReachedTheLimit() {
			var service = new CalculationService(new NoOpLogger(), ogameService: null);

			Assert.Equal(LFTechno.None, service.GetNextLFTechToBuild(new Planet { LFTechs = new LFTechs() }, AllowEverything()));
			Assert.Equal(LFTechno.None, service.GetNextLFTechToBuild(new Planet { LFTechs = new LFTechs { VolcanicBatteries = 99 } }, AllowEverything()));
		}
	}
}
