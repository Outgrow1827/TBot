using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// A planet with a moon made every scan of its system fail: the moon from the galaxy view has no coordinate.
	public class AutoFarmMoonCoordinateTests {
		[Fact]
		public void MoonWithoutACoordinateUsesItsPlanetsPosition() {
			var planet = new Planet { Coordinate = new Coordinate(8, 223, 11, Celestials.Planet), Moon = new Moon() };

			var coordinate = AutoFarmSystemPolicy.MoonCoordinate(planet);

			Assert.Equal(new Coordinate(8, 223, 11, Celestials.Moon).ToString(), coordinate.ToString());
			Assert.Equal(Celestials.Planet, planet.Coordinate.Type);
		}

		[Fact]
		public void MoonKeepsItsOwnCoordinateWhenItHasOne() {
			var own = new Coordinate(8, 223, 11, Celestials.Moon);
			var planet = new Planet { Coordinate = new Coordinate(8, 223, 11, Celestials.Planet), Moon = new Moon { Coordinate = own } };

			Assert.Same(own, AutoFarmSystemPolicy.MoonCoordinate(planet));
		}
	}
}
