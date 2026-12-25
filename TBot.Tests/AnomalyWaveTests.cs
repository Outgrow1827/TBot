using System.Collections.Generic;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	public class AnomalyWaveTests {
		[Theory]
		[InlineData("Wave: 2 / 4", 2)]
		[InlineData("Wave: 1 / 1", 1)]
		[InlineData("Wave:3/6", 3)]
		[InlineData("Welle: 2 / 4", 2)]
		public void ReadsTheCurrentWaveFromThePanelHeader(string text, int expected) {
			Assert.Equal(expected, AnomalyScanPolicy.CurrentWaveNumber(text));
		}

		[Fact]
		public void JsonIntegersReadAsDoubleThroughDynamicSettings() {
			// Settings are dynamic and a JSON integer arrives as long: the cast must still work.
			dynamic section = new System.Dynamic.ExpandoObject();
			section.AcceptableFleetLossPercentage = 10L;
			double value = section.AcceptableFleetLossPercentage;
			Assert.Equal(10.0, value);
		}

		[Theory]
		[InlineData("")]
		[InlineData(null)]
		[InlineData("no waves here")]
		public void UnreadableHeaderGivesNoWave(string text) {
			Assert.Null(AnomalyScanPolicy.CurrentWaveNumber(text));
		}

		[Fact]
		public void FleetMustLandTheMarginBeforeTheWave() {
			Assert.True(AnomalyScanPolicy.ReachesBeforeWave(189, 200));
			Assert.False(AnomalyScanPolicy.ReachesBeforeWave(190, 200));
			Assert.False(AnomalyScanPolicy.ReachesBeforeWave(200, 200));
		}

		[Fact]
		public void NoWaveTimerMeansNoLimit() {
			Assert.True(AnomalyScanPolicy.ReachesBeforeWave(10_000, 0));
		}

		[Fact]
		public void PlanetsAndMoonsCountAsWarfleetLocations() {
			Assert.True(AnomalyScanPolicy.IsWarfleetLocation(Celestials.Planet));
			Assert.True(AnomalyScanPolicy.IsWarfleetLocation(Celestials.Moon));
			Assert.False(AnomalyScanPolicy.IsWarfleetLocation(Celestials.Debris));
			Assert.False(AnomalyScanPolicy.IsWarfleetLocation(Celestials.DeepSpace));
		}

		[Fact]
		public void SameWaveComparesComposition() {
			var a = new OrionWave { Number = 2, Ships = new Dictionary<long, long> { { 204, 10 }, { 206, 3 } }, Armour = 5 };
			var same = new OrionWave { Number = 2, Ships = new Dictionary<long, long> { { 206, 3 }, { 204, 10 } }, Armour = 5 };
			var changed = new OrionWave { Number = 2, Ships = new Dictionary<long, long> { { 204, 11 }, { 206, 3 } }, Armour = 5 };
			var otherNumber = new OrionWave { Number = 3, Ships = new Dictionary<long, long> { { 204, 10 }, { 206, 3 } }, Armour = 5 };

			Assert.True(AnomalyFleetPlanner.SameWave(a, same));
			Assert.False(AnomalyFleetPlanner.SameWave(a, changed));
			Assert.False(AnomalyFleetPlanner.SameWave(a, otherNumber));
			Assert.False(AnomalyFleetPlanner.SameWave(a, null));
		}
	}
}
