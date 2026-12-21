using TBot.Model;
using Xunit;

namespace TBot.Tests {
	// Retries multiplied NumProbes by 3 and by 9; the game rule says a level difference d needs d x d + 3 probes, so 10 probes skip the useless 12 and go to 28, then 39.
	public class AutoFarmProbeEscalationTests {
		[Theory]
		[InlineData(2, 7)]
		[InlineData(3, 12)]
		[InlineData(5, 28)]
		[InlineData(6, 39)]
		[InlineData(7, 52)]
		public void LevelDifferenceNeedsItsSquarePlusThreeProbes(int levels, int probes) =>
			Assert.Equal(probes, AutoFarmScanPlanner.ProbesForLevelDifference(levels));

		[Theory]
		[InlineData(10, 2)]
		[InlineData(28, 5)]
		[InlineData(39, 6)]
		[InlineData(52, 7)]
		[InlineData(2, 0)]
		public void ProbesCoverTheLargestLevelDifferenceTheySeeThrough(int probes, int levels) =>
			Assert.Equal(levels, AutoFarmScanPlanner.CoveredLevelDifference(probes));

		[Fact]
		public void TenProbesGoTo28ThenTo39() {
			Assert.Equal(10, AutoFarmScanPlanner.EscalatedProbes(10, 1));
			Assert.Equal(28, AutoFarmScanPlanner.EscalatedProbes(10, 2));
			Assert.Equal(39, AutoFarmScanPlanner.EscalatedProbes(10, 3));
		}

		[Fact]
		public void TheDefaultFiftyTwoGoesTo103ThenTo124() {
			Assert.Equal(103, AutoFarmScanPlanner.EscalatedProbes(52, 2));
			Assert.Equal(124, AutoFarmScanPlanner.EscalatedProbes(52, 3));
		}

		[Fact]
		public void ARetryAlwaysSendsMoreThanTheFirstTry() {
			Assert.True(AutoFarmScanPlanner.EscalatedProbes(1, 2) > 1);
			Assert.True(AutoFarmScanPlanner.EscalatedProbes(3, 3) > 3);
		}
	}
}
