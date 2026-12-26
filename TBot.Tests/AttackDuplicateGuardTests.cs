using System;
using TBot.Model;
using Xunit;

namespace TBot.Tests {
	public class AttackDuplicateGuardTests {
		private static readonly DateTime Now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
		private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

		[Fact]
		public void ARecentlyHandledAttackIsSkipped() {
			Assert.True(AttackDuplicateGuard.ShouldSkip(true, Now.AddMinutes(-1), Now, Ttl, false));
		}

		[Fact]
		public void AnExpiredEntryIsNotSkipped() {
			Assert.False(AttackDuplicateGuard.ShouldSkip(true, Now.AddMinutes(-10), Now, Ttl, false));
		}

		[Fact]
		public void AnUnseenAttackIsNotSkipped() {
			Assert.False(AttackDuplicateGuard.ShouldSkip(false, default, Now, Ttl, false));
		}

		// The scheduled pre-impact check re-enters HandleAttack for a postponed save: it must run the decision again.
		[Fact]
		public void APostponedFleetSaveIsNeverSkipped() {
			Assert.False(AttackDuplicateGuard.ShouldSkip(true, Now.AddSeconds(-30), Now, Ttl, true));
		}
	}
}
