using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class AnomalyDeliveryPlannerTests {
		[Fact]
		public void CarriesTheRewardWithAMargin() {
			Assert.Equal((long) System.Math.Ceiling(930_043 * (1 + AnomalyDeliveryPlanner.Margin) / 40_000), AnomalyDeliveryPlanner.ShipsNeeded(930_043, 40_000));
			Assert.Equal(1, AnomalyDeliveryPlanner.ShipsNeeded(1, 40_000));
		}

		[Fact]
		public void SendsEverythingWhenTheFleetIsShort() {
			Assert.Equal(10, AnomalyDeliveryPlanner.ShipsToSend(930_043, 40_000, 10));
			Assert.Equal(AnomalyDeliveryPlanner.ShipsNeeded(930_043, 40_000), AnomalyDeliveryPlanner.ShipsToSend(930_043, 40_000, 500));
			Assert.Equal(0, AnomalyDeliveryPlanner.ShipsToSend(930_043, 40_000, 0));
		}

		[Fact]
		public void SendsNothingWhenTheRewardOrTheCapacityIsUnknown() {
			Assert.Equal(0, AnomalyDeliveryPlanner.ShipsToSend(0, 40_000, 50));
			Assert.Equal(0, AnomalyDeliveryPlanner.ShipsToSend(930_043, 0, 50));
		}

		[Fact]
		public void CoversTheIncomingFleetWithLargeThenSmallCargo() {
			// 1,616 small cargo = 8,080,000 of capacity, times the margin
			long need = (long) System.Math.Ceiling(8_080_000 * (1 + AnomalyDeliveryPlanner.Margin));
			var few = AnomalyDeliveryPlanner.Plan(8_080_000, 25_000, 100, 5_000, 100_000);
			Assert.Equal(100, few.Large);
			Assert.Equal((need - 100 * 25_000 + 4_999) / 5_000, few.Small);
			Assert.True(few.Enough);
			var many = AnomalyDeliveryPlanner.Plan(8_080_000, 25_000, 5_000, 5_000, 5_000);
			Assert.Equal((need + 24_999) / 25_000, many.Large);
			Assert.Equal(0, many.Small);
		}

		[Fact]
		public void IsNotEnoughWhenTheShipsAtHandCannotCoverIt() {
			Assert.False(AnomalyDeliveryPlanner.Plan(8_080_000, 25_000, 112, 5_000, 0).Enough);
			Assert.False(AnomalyDeliveryPlanner.Plan(0, 25_000, 500, 5_000, 500).Enough);
		}
	}
}
