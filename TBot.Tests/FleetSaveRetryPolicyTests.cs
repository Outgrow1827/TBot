using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class FleetSaveRetryPolicyTests {
		[Fact]
		public void RetriesWhileTimeIsLeftNoMatterHowManyFailures() {
			Assert.True(FleetSaveRetryPolicy.ShouldRetry(7200));
		}

		[Fact]
		public void NoRetryWhenTheImpactIsTooClose() {
			Assert.False(FleetSaveRetryPolicy.ShouldRetry(FleetSaveRetryPolicy.MinimumRetrySeconds));
			Assert.True(FleetSaveRetryPolicy.ShouldRetry(FleetSaveRetryPolicy.MinimumRetrySeconds + 1));
		}

		[Theory]
		[InlineData(5, 10)]
		[InlineData(60, 10)]
		[InlineData(600, 60)]
		[InlineData(7200, 120)]
		public void IntervalScalesWithTimeLeftAndIsClamped(int arriveIn, int expected) {
			Assert.Equal(expected, FleetSaveRetryPolicy.RetryIntervalSeconds(arriveIn));
		}
	}
}
