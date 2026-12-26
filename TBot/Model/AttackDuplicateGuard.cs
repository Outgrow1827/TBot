using System;

namespace TBot.Model {
	/// <summary>Decides whether an attack seen again in the attack list must be skipped. A postponed fleetsave is never skipped: its scheduled check must run the decision again, or the fleet is lost.</summary>
	public static class AttackDuplicateGuard {
		public static bool ShouldSkip(bool seen, DateTime seenAtUtc, DateTime nowUtc, TimeSpan ttl, bool fleetSavePending) {
			if (fleetSavePending || !seen)
				return false;
			return (nowUtc - seenAtUtc) <= ttl;
		}
	}
}
