using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class AnomalyIntervalTests {
		[Fact]
		public void MissingKeysFallBackToOneToTwoMinutes() {
			Assert.Equal((1, 2), AnomalyScanPolicy.CheckIntervalMinutes(null, null));
		}

		[Fact]
		public void ZeroNeverBecomesAZeroPeriod() {
			Assert.Equal((1, 1), AnomalyScanPolicy.CheckIntervalMinutes(0, 0));
		}

		[Fact]
		public void MaximumBelowMinimumIsRaisedToMinimum() {
			Assert.Equal((5, 5), AnomalyScanPolicy.CheckIntervalMinutes(5, 3));
		}

		[Fact]
		public void OnlyMinimumGivesMaximumOneAbove() {
			Assert.Equal((3, 4), AnomalyScanPolicy.CheckIntervalMinutes(3, null));
		}
	}
}
