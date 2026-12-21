using System.Collections.Generic;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// MinimumPlayerRank read Player.Rank without checking the player, so one planet without player data failed its whole system.
	public class AutoFarmPlayerRankTests {
		private static Planet PlanetAt(int position, Player player) =>
			new Planet { Coordinate = new Coordinate(5, 59, position, Celestials.Planet), Player = player };

		[Fact]
		public void PlanetWithAPlayerGivesItsRank() {
			var planet = PlanetAt(7, new Player { Rank = 1234 });

			Assert.True(AutoFarmSystemPolicy.TryGetPlayerRank(planet, new List<Celestial> { planet }, out int rank));
			Assert.Equal(1234, rank);
		}

		[Fact]
		public void PlanetWithoutAPlayerDoesNotThrowAndReportsUnknown() {
			var planet = PlanetAt(7, null);

			Assert.False(AutoFarmSystemPolicy.TryGetPlayerRank(planet, new List<Celestial> { planet }, out _));
		}

		[Fact]
		public void MoonTakesTheRankOfItsPlanetInTheScan() {
			var planet = PlanetAt(7, new Player { Rank = 42 });
			var moon = new Moon { Coordinate = new Coordinate(5, 59, 7, Celestials.Moon) };

			Assert.True(AutoFarmSystemPolicy.TryGetPlayerRank(moon, new List<Celestial> { planet, moon }, out int rank));
			Assert.Equal(42, rank);
		}

		[Fact]
		public void MoonWhosePlanetIsMissingFromTheScanReportsUnknown() {
			var moon = new Moon { Coordinate = new Coordinate(5, 59, 7, Celestials.Moon) };

			Assert.False(AutoFarmSystemPolicy.TryGetPlayerRank(moon, new List<Celestial> { moon }, out _));
		}
	}
}
