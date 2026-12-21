using System.Linq;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// With no AutoDiscovery origin configured, any planet may send; moons never do.
	public class AutoDiscoveryOriginPolicyTests {
		private static Planet Planet(int system, Resources resources) =>
			new() { Coordinate = new Coordinate(1, system, 1, Celestials.Planet), Resources = resources };

		[Fact]
		public void RotationStartsOneOriginLaterEachRunAndWraps() {
			var origins = new[] { "a", "b", "c" };
			Assert.Equal(new[] { "a", "b", "c" }, AutoDiscoveryOriginPolicy.Rotate(origins, 0));
			Assert.Equal(new[] { "b", "c", "a" }, AutoDiscoveryOriginPolicy.Rotate(origins, 1));
			Assert.Equal(new[] { "b", "c", "a" }, AutoDiscoveryOriginPolicy.Rotate(origins, 4));
			Assert.Empty(AutoDiscoveryOriginPolicy.Rotate(new string[0], 3));
		}

		[Fact]
		public void TheOriginWithTheNearestOpenDestinationGoesFirstAndTiesKeepTheirOrder() {
			var steps = new System.Collections.Generic.Dictionary<string, int> { ["a"] = 4, ["b"] = 0, ["c"] = 4, ["d"] = 0 };
			Assert.Equal(new[] { "b", "d", "a", "c" }, AutoDiscoveryOriginPolicy.OrderByNearest(new[] { "a", "b", "c", "d" }, o => steps[o]));
		}

		[Fact]
		public void FleetsAreSplitEvenlyAndTheRestPassesToTheNextOrigins() {
			Assert.Equal(2, AutoDiscoveryOriginPolicy.Share(7, 4));
			Assert.Equal(2, AutoDiscoveryOriginPolicy.Share(5, 3));
			Assert.Equal(3, AutoDiscoveryOriginPolicy.Share(3, 1));
			Assert.Equal(0, AutoDiscoveryOriginPolicy.Share(0, 2));
			Assert.Equal(0, AutoDiscoveryOriginPolicy.Share(2, 0));
		}

		[Fact]
		public void RichestPlanetFirstBySumOfTheThreeResources() {
			var poor = Planet(1, new Resources(metal: 100, crystal: 100, deuterium: 100));
			var rich = Planet(2, new Resources(metal: 1000, crystal: 500, deuterium: 10));
			var middle = Planet(3, new Resources(metal: 10, crystal: 10, deuterium: 900));

			var ranked = AutoDiscoveryOriginPolicy.RichestPlanetsFirst(new Celestial[] { poor, rich, middle });

			Assert.Equal(new Celestial[] { rich, middle, poor }, ranked);
		}

		[Fact]
		public void FoodAndEnergyAreNotCounted() {
			var food = Planet(1, new Resources(metal: 10, food: 999999, energy: 999999));
			var metal = Planet(2, new Resources(metal: 11));

			Assert.Same(metal, AutoDiscoveryOriginPolicy.RichestPlanetsFirst(new Celestial[] { food, metal }).First());
		}

		[Fact]
		public void MoonsAreLeftOut() {
			var planet = Planet(1, new Resources(metal: 1));
			var moon = new Planet { Coordinate = new Coordinate(1, 2, 1, Celestials.Moon), Resources = new Resources(metal: 9999999) };

			var ranked = AutoDiscoveryOriginPolicy.RichestPlanetsFirst(new Celestial[] { moon, planet });

			Assert.Single(ranked);
			Assert.Same(planet, ranked[0]);
		}

		[Fact]
		public void MissingResourceSnapshotCountsAsZero() {
			var unknown = Planet(1, null);
			var known = Planet(2, new Resources(metal: 5));

			Assert.Same(known, AutoDiscoveryOriginPolicy.RichestPlanetsFirst(new Celestial[] { unknown, known }).First());
		}

		[Fact]
		public void NoCelestialsGivesAnEmptyList() {
			Assert.Empty(AutoDiscoveryOriginPolicy.RichestPlanetsFirst(null));
		}
	}
}
