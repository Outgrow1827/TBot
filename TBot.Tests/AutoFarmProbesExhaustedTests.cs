using System;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// A target whose three espionage attempts showed no defenses waits for the single-probe attack; it must not fall back into the probe cycle.
	public class AutoFarmProbesExhaustedTests {
		private static FarmTarget Exhausted(EspionageReport report = null) =>
			new(new Planet { Name = "Opaque", Coordinate = new Coordinate(8, 216, 7) }, FarmState.ProbesExhausted, report);

		[Fact]
		public void ExhaustedStateKeepsItsStoredNumber() {
			Assert.Equal(9, (int) FarmState.ProbesExhausted);
			Assert.Equal(8, (int) FarmState.NotSuitable);
		}

		[Fact]
		public void SameReportAgainIsNotActionableForAnExhaustedTarget() {
			var report = new EspionageReport { ID = 42 };
			var target = Exhausted(report);

			Assert.True(AutoFarmAttackPolicy.IsRepeatedNonActionableReport(target, new EspionageReport { ID = 42 }));
		}

		[Fact]
		public void ExhaustedTargetIsNotReopenedByASystemRefresh() {
			var target = Exhausted();

			Assert.False(AutoFarmCooldownPolicy.ShouldReopenAfterSystemRefresh(target, DateTime.UtcNow, TimeSpan.FromMinutes(1440)));
		}
	}
}
