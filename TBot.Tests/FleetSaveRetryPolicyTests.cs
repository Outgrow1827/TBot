using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class FleetSaveRetryPolicyTests {
		[Fact]
		public void FirstFailureWithTimeLeftRetries() {
			Assert.True(FleetSaveRetryPolicy.ShouldRetry(1, 60));
		}

		[Fact]
		public void SecondFailureWithTimeLeftRetries() {
			Assert.True(FleetSaveRetryPolicy.ShouldRetry(2, 60));
		}

		[Fact]
		public void ThirdFailureGivesUp() {
			Assert.False(FleetSaveRetryPolicy.ShouldRetry(3, 60));
		}

		[Fact]
		public void NoRetryWhenTheWaitWouldPassTheImpact() {
			Assert.False(FleetSaveRetryPolicy.ShouldRetry(1, FleetSaveRetryPolicy.RetryDelaySeconds));
			Assert.True(FleetSaveRetryPolicy.ShouldRetry(1, FleetSaveRetryPolicy.RetryDelaySeconds + 1));
		}
	}
}
