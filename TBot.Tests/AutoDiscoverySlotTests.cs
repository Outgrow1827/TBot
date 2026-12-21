using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using Serilog.Events;
using Tbot.Includes;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// AutoDiscovery used only the slots left after the other features' maximums were reserved, even when those slots were empty.
	public class AutoDiscoverySlotTests {
		private class NoOpLogger : ILoggerService<CalculationService> {
			public void WriteLog(LogLevel level, LogSender source, string message) { }
			public void ConfigureLogging(string logPath) { }
			public void AddTelegramLogger(string botToken, string chatId) { }
			public void RemoveTelegramLogger() { }
			public bool IsTelegramLoggerEnabled() => false;
			public void SetTelegramLoggerLogLevel(LogEventLevel logLevel) { }
			public LogEventLevel GetTelegramLoggerLevel() => LogEventLevel.Information;
		}

		// The Singularity case of 09/11: 17 slots, Brain 5 + Expeditions 6 + Colonize 1 reserved, 3 anomaly fleets out.
		private static List<RankSlotsPriority> Ranks(int discoveryMax, int discoveryUsed) => new() {
			new RankSlotsPriority(Feature.BrainAutoMine, 1, true, 5, 0),
			new RankSlotsPriority(Feature.Colonize, 2, true, 1, 0),
			new RankSlotsPriority(Feature.Expeditions, 3, true, 6, 0),
			new RankSlotsPriority(Feature.AutoDiscovery, 6, true, discoveryMax, discoveryUsed)
		};

		private static int Run(Feature feature, Slots slots, int discoveryMax = 15, int discoveryUsed = 0, int leaveFree = 1) {
			var service = new CalculationService(new NoOpLogger(), ogameService: null);
			return service.CalcSlotsPriority(feature, Ranks(discoveryMax, discoveryUsed), slots, new List<Fleet>(), leaveFree);
		}

		[Fact]
		public void DiscoveryTakesEveryFreeSlotAboveTheOneLeftFree() {
			var slots = new Slots { Total = 17, InUse = 3 }; // 14 free, 1 left free
			Assert.Equal(13, Run(Feature.AutoDiscovery, slots));
		}

		[Fact]
		public void DiscoveryStillStopsAtItsOwnMaximum() {
			var slots = new Slots { Total = 17, InUse = 3 };
			Assert.Equal(4, Run(Feature.AutoDiscovery, slots, discoveryMax: 5, discoveryUsed: 1));
		}

		[Fact]
		public void DiscoveryGetsNothingWhenOnlyTheSlotToLeaveFreeIsLeft() {
			var slots = new Slots { Total = 17, InUse = 16 };
			Assert.Equal(0, Run(Feature.AutoDiscovery, slots));
		}

		[Fact]
		public void OtherFeaturesKeepTheirReservationRules() {
			var slots = new Slots { Total = 17, InUse = 3 };
			// Expeditions (rank 3) still counts the maximum of the features ahead of it: 17 - 1 - (5 + 1) - 0 = 10, capped at its own 6.
			Assert.Equal(6, Run(Feature.Expeditions, slots));
		}
	}
}
