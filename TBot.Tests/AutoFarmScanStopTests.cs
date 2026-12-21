using TBot.Model;
using Xunit;

namespace TBot.Tests {
	// The scan has to stop by itself once the attack slots are covered, instead of probing until the slots run out.
	public class AutoFarmScanStopTests {
		[Fact]
		public void KeepsScanningWhileTheTargetsDoNotFillTheAttackSlots() {
			Assert.False(AutoFarmScanPlanner.AttackSlotsAreCovered(pendingQualified: 3, probesOut: 4, attackSlots: 10));
		}

		[Fact]
		public void StopsWhenPendingTargetsAndProbesOutFillTheAttackSlots() {
			Assert.True(AutoFarmScanPlanner.AttackSlotsAreCovered(pendingQualified: 3, probesOut: 7, attackSlots: 10));
			Assert.True(AutoFarmScanPlanner.AttackSlotsAreCovered(pendingQualified: 12, probesOut: 0, attackSlots: 10));
		}

		[Fact]
		public void ChecksAgainWhenTheProbesAreBackWhileTheSlotsAreNotFilled() {
			Assert.Equal(150, AutoFarmScanPlanner.FillRetryDelaySeconds(attackSlots: 7, ownProbeSeconds: 150));
		}

		[Fact]
		public void UsesTheNormalIntervalWhenEverySlotIsTakenOrNoProbeIsOut() {
			Assert.Null(AutoFarmScanPlanner.FillRetryDelaySeconds(attackSlots: 0, ownProbeSeconds: 150));
			Assert.Null(AutoFarmScanPlanner.FillRetryDelaySeconds(attackSlots: 7, ownProbeSeconds: null));
		}

		[Fact]
		public void StopsWhenNoAttackSlotIsLeft() {
			Assert.True(AutoFarmScanPlanner.AttackSlotsAreCovered(pendingQualified: 0, probesOut: 0, attackSlots: 0));
		}
	}
}
