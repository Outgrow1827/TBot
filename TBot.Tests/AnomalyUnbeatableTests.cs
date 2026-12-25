using System.Collections.Generic;
using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class AnomalyUnbeatableTests {
		private static Dictionary<(bool IsPvp, int Galaxy), (long Level, long Ships)> NewTable() => new();

		[Fact]
		public void AVerdictInOneGalaxyDoesNotBlockAnotherGalaxy() {
			var table = NewTable();
			AnomalyScanPolicy.RecordUnbeatable(table, false, 1, 10, 5);

			Assert.True(AnomalyScanPolicy.IsVetoed(table, false, 1, 10, 5));
			Assert.False(AnomalyScanPolicy.IsVetoed(table, false, 4, 10, 5));
		}

		[Fact]
		public void WithoutScanPlanetEachGalaxyKeepsItsOwnVerdict() {
			// Scan.Planet unset: the scan accepts every galaxy, so results from galaxies 1 and 7 arrive together.
			var table = NewTable();
			AnomalyScanPolicy.RecordUnbeatable(table, false, 7, 12, 5);

			Assert.True(AnomalyScanPolicy.IsVetoed(table, false, 7, 12, 5));
			Assert.False(AnomalyScanPolicy.IsVetoed(table, false, 1, 12, 5));
		}

		[Fact]
		public void TypesStayIndependent() {
			var table = NewTable();
			AnomalyScanPolicy.RecordUnbeatable(table, true, 3, 8, 5);

			Assert.False(AnomalyScanPolicy.IsVetoed(table, false, 3, 8, 5));
		}

		[Fact]
		public void KeepsTheLowestUnbeatableLevelOfTheGalaxy() {
			var table = NewTable();
			AnomalyScanPolicy.RecordUnbeatable(table, false, 2, 15, 5);
			AnomalyScanPolicy.RecordUnbeatable(table, false, 2, 9, 5);
			AnomalyScanPolicy.RecordUnbeatable(table, false, 2, 12, 5);

			Assert.Equal(9, table[(false, 2)].Level);
			Assert.True(AnomalyScanPolicy.IsVetoed(table, false, 2, 9, 5));
		}

		[Fact]
		public void AHarderVerdictDoesNotReplaceTheCountOfAnEasierOne() {
			var table = NewTable();
			AnomalyScanPolicy.RecordUnbeatable(table, false, 2, 9, 100);
			AnomalyScanPolicy.RecordUnbeatable(table, false, 2, 15, 500);

			Assert.Equal((9L, 100L), table[(false, 2)]);
		}

		[Fact]
		public void AWarfleetThatGrewLiftsTheVeto() {
			var table = NewTable();
			AnomalyScanPolicy.RecordUnbeatable(table, false, 2, 9, 5);

			Assert.False(AnomalyScanPolicy.IsVetoed(table, false, 2, 9, 6));
		}
	}
}
