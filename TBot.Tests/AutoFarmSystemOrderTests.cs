using System.Linq;
using TBot.Model;
using Xunit;

namespace TBot.Tests {
	// Systems of a galaxy other than the origin's all had the same flight distance, so the scan went 1, 2, 3 ... 499 instead of nearest first.
	public class AutoFarmSystemOrderTests {
		[Fact]
		public void OffsetGoesTheShortWayRoundWhenTheUniverseWraps() {
			Assert.Equal(0, AutoFarmScanPlanner.SystemOffset(200, 200, 499, true));
			Assert.Equal(3, AutoFarmScanPlanner.SystemOffset(2, 498, 499, true));
			Assert.Equal(496, AutoFarmScanPlanner.SystemOffset(2, 498, 499, false));
		}

		[Fact]
		public void SystemsAreOrderedFromTheNearestToTheFarthest() {
			var order = Enumerable.Range(1, 499).OrderBy(s => AutoFarmScanPlanner.SystemOffset(s, 200, 499, true)).Take(5).ToList();

			Assert.Equal(200, order[0]);
			Assert.Equal(new[] { 199, 201 }.OrderBy(x => x), order.Skip(1).Take(2).OrderBy(x => x));
			Assert.Equal(new[] { 198, 202 }.OrderBy(x => x), order.Skip(3).Take(2).OrderBy(x => x));
		}
	}
}
