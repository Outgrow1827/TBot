using System;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	/// <summary>When a stored espionage report stops being current (AutoFarm.KeepReportFor) and a target that was set aside may be probed again.</summary>
	public static class AutoFarmCooldownPolicy {
		// Both dates go to universal time first, so a report stamped in one zone and a clock read in another still compare as the same instant.
		// A zero cooldown means reports never expire; it must not make every new report look old.
		public static bool IsExpired(DateTime reportDate, DateTime now, TimeSpan keepFor) {
			if (keepFor <= TimeSpan.Zero)
				return false;
			return reportDate.ToUniversalTime().Add(keepFor) < now.ToUniversalTime();
		}

		public static bool IsWaiting(FarmTarget target, DateTime now, TimeSpan keepFor, out DateTime nextProbeAtUtc) {
			nextProbeAtUtc = DateTime.MinValue;
			if (target?.Report == null || target.State != FarmState.NotSuitable || keepFor <= TimeSpan.Zero)
				return false;
			nextProbeAtUtc = target.Report.Date.ToUniversalTime().Add(keepFor);
			return now.ToUniversalTime() < nextProbeAtUtc;
		}

		public static bool ShouldReopenAfterSystemRefresh(FarmTarget target, DateTime now, TimeSpan keepFor) =>
			target != null && NeedsNewProbe(target.State) && !IsWaiting(target, now, keepFor, out _);

		public static void Reopen(FarmTarget target) {
			target.State = FarmState.ProbesPending;
			target.LastProbeSentAt = null;
		}

		private static bool NeedsNewProbe(FarmState state) =>
			state is FarmState.Idle or FarmState.NotSuitable or FarmState.ProbesRequired or FarmState.FailedProbesRequired;
	}
}
