using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class AnomalyScanPolicyTests {
		[Fact]
		public void ScansWhenLithiumReachesTheMinimumAndNothingWaits() {
			Assert.Null(AnomalyScanPolicy.WhyNotScan(1_000_000, 1_000_000, false, 0, 2));
			Assert.Null(AnomalyScanPolicy.WhyNotScan(6_193_123.6, 0, false, 1, 2));
		}

		[Fact]
		public void AFleetArrivingInsideTheSleepWindowIsHeldBack() {
			var sleep = new System.TimeSpan(22, 45, 0);
			var wake = new System.TimeSpan(7, 0, 0);
			var day = new System.DateTime(2026, 11, 10);
			Assert.True(AnomalyScanPolicy.ArrivesDuringSleep(day.AddHours(23), sleep, wake)); // before midnight
			Assert.True(AnomalyScanPolicy.ArrivesDuringSleep(day.AddHours(3), sleep, wake)); // after midnight, next day
			Assert.False(AnomalyScanPolicy.ArrivesDuringSleep(day.AddHours(7), sleep, wake)); // wake-up moment
			Assert.False(AnomalyScanPolicy.ArrivesDuringSleep(day.AddHours(12), sleep, wake));
			Assert.True(AnomalyScanPolicy.ArrivesDuringSleep(day.AddHours(1), new System.TimeSpan(0, 30, 0), new System.TimeSpan(6, 0, 0))); // window inside one day
			Assert.False(AnomalyScanPolicy.ArrivesDuringSleep(day.AddHours(1), sleep, sleep)); // same time: no window
		}

		[Fact]
		public void IgnoresAnomaliesOutsideTheScanGalaxy() {
			Assert.True(AnomalyScanPolicy.InGalaxy(8, 8));
			Assert.False(AnomalyScanPolicy.InGalaxy(2, 8));
			Assert.True(AnomalyScanPolicy.InGalaxy(2, 0)); // no Scan.Planet: any galaxy
		}

		[Fact]
		public void SkipsAnomaliesShorterThanTheMinimumHours() {
			Assert.True(AnomalyScanPolicy.MeetsMinDuration(5_035, 0));
			Assert.False(AnomalyScanPolicy.MeetsMinDuration(5_035, 2)); // 1h24m < 2h
			Assert.True(AnomalyScanPolicy.MeetsMinDuration(8_686, 2));
			Assert.True(AnomalyScanPolicy.MeetsMinDuration(7_200, 2));
		}

		[Fact]
		public void RewardsFilterNeedsOneAcceptedReward() {
			bool OnlyResources(string r) => r is "Metal" or "Crystal" or "Deuterium" or "RandomShips";
			Assert.True(AnomalyScanPolicy.AcceptsRewards(new[] { "LifeformExperience", "Deuterium" }, OnlyResources));
			Assert.True(AnomalyScanPolicy.AcceptsRewards(new[] { "RandomShips" }, OnlyResources));
			Assert.False(AnomalyScanPolicy.AcceptsRewards(new[] { "LifeformExperience", "Artefacts" }, OnlyResources));
			Assert.True(AnomalyScanPolicy.AcceptsRewards(new string[0], OnlyResources));
			Assert.True(AnomalyScanPolicy.AcceptsRewards(null, OnlyResources));
			Assert.True(AnomalyScanPolicy.AcceptsRewards(new[] { "Artefacts" }, _ => false));
			Assert.True(AnomalyScanPolicy.AcceptsRewards(new[] { "Artefacts" }, _ => true));
		}

		[Fact]
		public void RanksByTypeStampThenNature() {
			Assert.True(AnomalyScanPolicy.KindRank(true, false) < AnomalyScanPolicy.KindRank(true, true));
			Assert.True(AnomalyScanPolicy.KindRank(true, true) < AnomalyScanPolicy.KindRank(false, false));
			Assert.True(AnomalyScanPolicy.KindRank(false, false) < AnomalyScanPolicy.KindRank(false, true));
		}

		[Fact]
		public void DiscoveryIsFullOnlyWhenEverySlotIsTaken() {
			Assert.True(AnomalyScanPolicy.DiscoveryFull(3, 3));
			Assert.False(AnomalyScanPolicy.DiscoveryFull(2, 3));
			Assert.False(AnomalyScanPolicy.DiscoveryFull(0, 0));
		}

		[Fact]
		public void DoesNotScanBelowTheMinimum() {
			var why = AnomalyScanPolicy.WhyNotScan(999_999.9, 1_000_000, false, 0, 2);
			Assert.Contains("below", why);
			Assert.Contains("999,999", why);
		}

		[Fact]
		public void CombatSwitchGatesEveryAnomalyWithCombatWaves() {
			// Combat off: PvE and PvP anomalies are refused even with their own switch on; delivery ignores Combat.
			Assert.False(AnomalyScanPolicy.Accepts(false, false, true, true, true, false));
			Assert.False(AnomalyScanPolicy.Accepts(true, false, true, true, true, false));
			Assert.True(AnomalyScanPolicy.Accepts(false, true, true, true, true, false));
			// Combat on (also the default): the switch of the type decides.
			Assert.True(AnomalyScanPolicy.Accepts(true, false, false, true, false, true));
			Assert.False(AnomalyScanPolicy.Accepts(true, false, true, false, false, true));
			Assert.True(AnomalyScanPolicy.Accepts(false, false, true, false, false));
		}

		[Fact]
		public void EachMissionSwitchControlsItsOwnKind() {
			// Only Delivery on: delivery anomalies pass (also the ones the game flags as PvP), the others do not.
			Assert.True(AnomalyScanPolicy.Accepts(false, true, false, false, true));
			Assert.True(AnomalyScanPolicy.Accepts(true, true, false, false, true));
			Assert.False(AnomalyScanPolicy.Accepts(true, false, false, false, true));
			Assert.False(AnomalyScanPolicy.Accepts(false, false, false, false, true));
			// Only PvE on, only PvP on, everything off.
			Assert.True(AnomalyScanPolicy.Accepts(false, false, true, false, false));
			Assert.False(AnomalyScanPolicy.Accepts(false, true, true, true, false));
			Assert.True(AnomalyScanPolicy.Accepts(true, false, false, true, false));
			Assert.False(AnomalyScanPolicy.Accepts(true, true, false, false, false));
		}

		[Fact]
		public void DoesNotScanWhenEveryAnomalySlotIsUsed() {
			Assert.Contains("slots", AnomalyScanPolicy.WhyNotScan(50_000_000, 0, false, 2, 2));
			Assert.Null(AnomalyScanPolicy.WhyNotScan(50_000_000, 0, false, 2, 0)); // unknown capacity never blocks
		}

		[Fact]
		public void DoesNotScanWhileAnAcceptableAnomalyWaits() {
			Assert.Contains("waiting", AnomalyScanPolicy.WhyNotScan(50_000_000, 0, true, 0, 2));
		}

		[Fact]
		public void WithoutACombatFleetOnlyDeliveryCanBeActivated() {
			Assert.True(AnomalyScanPolicy.CanActivate(true, false));
			Assert.False(AnomalyScanPolicy.CanActivate(false, false));
			Assert.True(AnomalyScanPolicy.CanActivate(false, true));
			Assert.True(AnomalyScanPolicy.CanActivate(true, true));
		}

		[Fact]
		public void CombatLeavesOneSlotFreeForDelivery() {
			Assert.Equal(2, AnomalyScanPolicy.CombatSlotsFree(3, 0));
			Assert.Equal(1, AnomalyScanPolicy.CombatSlotsFree(3, 1));
			Assert.Equal(0, AnomalyScanPolicy.CombatSlotsFree(3, 2));
			Assert.Equal(0, AnomalyScanPolicy.CombatSlotsFree(3, 5)); // never negative
			Assert.Equal(1, AnomalyScanPolicy.CombatSlotsFree(2, 0));
		}

		[Fact]
		public void DeliveryLeavesOneSlotFreeForCombatWhileCombatIsPossible() {
			Assert.Equal(2, AnomalyScanPolicy.DeliverySlotsFree(3, 0, true));
			Assert.Equal(0, AnomalyScanPolicy.DeliverySlotsFree(3, 2, true));
			Assert.Equal(1, AnomalyScanPolicy.DeliverySlotsFree(3, 2, false)); // no combat fleet: Delivery may use every slot
			Assert.Equal(0, AnomalyScanPolicy.DeliverySlotsFree(3, 5, true)); // never negative
			Assert.Equal(1, AnomalyScanPolicy.DeliverySlotsFree(1, 0, true)); // a single slot is not reserved
			Assert.Equal(long.MaxValue, AnomalyScanPolicy.DeliverySlotsFree(0, 4, true));
		}

		[Fact]
		public void SkipsCombatAnomaliesThatAreNotWeakerThanOneNoFleetCouldBeat() {
			Assert.True(AnomalyScanPolicy.SkipUnbeatable(338, 338, 100, 100));
			Assert.True(AnomalyScanPolicy.SkipUnbeatable(400, 338, 100, 100));
			Assert.False(AnomalyScanPolicy.SkipUnbeatable(304, 338, 100, 100)); // weaker: try it
			Assert.False(AnomalyScanPolicy.SkipUnbeatable(338, 338, 101, 100)); // the warfleet grew
			Assert.False(AnomalyScanPolicy.SkipUnbeatable(338, 0, 100, 100)); // nothing failed yet
		}

		[Fact]
		public void ASingleSlotIsNotReservedAndAnUnknownCapacityHasNoLimit() {
			Assert.Equal(1, AnomalyScanPolicy.CombatSlotsFree(1, 0));
			Assert.Equal(0, AnomalyScanPolicy.CombatSlotsFree(1, 1));
			Assert.Equal(long.MaxValue, AnomalyScanPolicy.CombatSlotsFree(0, 4));
		}
	}
}
