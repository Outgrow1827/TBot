using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	public class ShipsMovableTests {
		[Fact]
		public void GetMovableShipsLeavesTheOriginalFleetUntouched() {
			var ships = new Ships { LargeCargo = 5, SolarSatellite = 3, Crawler = 2 };

			var movable = ships.GetMovableShips();

			Assert.Equal(0, movable.SolarSatellite);
			Assert.Equal(0, movable.Crawler);
			Assert.Equal(5, movable.LargeCargo);
			Assert.Equal(3, ships.SolarSatellite);
			Assert.Equal(2, ships.Crawler);
		}
	}
}
