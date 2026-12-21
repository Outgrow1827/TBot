using System.Collections.Generic;
using System.Linq;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	/// <summary>Decisions taken just before a fleetsave, from a fresh look at the attack list. When in doubt the fleetsave goes ahead: a lost fleet cannot be undone.</summary>
	public static class FleetSaveRecheck {
		/// <summary>Canceled = the attacker called the fleet back, so no fleetsave. ArriveIn is the fresh impact time when the attack is still listed (a postponed impact shows up here).</summary>
		public static (bool Canceled, int ArriveIn) Resolve(AttackerFleet original, IReadOnlyList<AttackerFleet> fresh, bool queryFailed, bool stillUnderAttack) {
			if (queryFailed || fresh == null)
				return (false, original.ArriveIn);
			var current = fresh.FirstOrDefault(a => a.ID == original.ID);
			if (current != null)
				return (false, current.ArriveIn);
			// Not listed but the game still reports an attack: the list may simply be incomplete, so keep the plan.
			return stillUnderAttack ? (false, original.ArriveIn) : (true, original.ArriveIn);
		}

		/// <summary>With the impact this close there is no time for another query: the fleet leaves at once.</summary>
		public const int RecheckMinimumImpactSeconds = 90;

		public static bool ShouldRecheck(int arriveInSeconds) => arriveInSeconds > RecheckMinimumImpactSeconds;

		/// <summary>Extra room added to the time until the next check before a fleetsave may wait: 2 to 4 minutes, drawn at random like a person's reaction time; the 2 minute floor is never lowered.</summary>
		public static int SafetyMarginSeconds(System.Random random) => random.Next(120, 241);

		/// <summary>How long before the impact the extra check of a delayed fleetsave runs: 2 to 4 minutes, drawn at random.</summary>
		public static int ScheduledCheckLeadSeconds(System.Random random) => random.Next(120, 241);

		/// <summary>The fleetsave may wait for the next check only if the impact is later than that check plus the safety margin.</summary>
		public static bool CanWaitForNextCheck(int arriveInSeconds, int nextCheckSeconds, int safetyMarginSeconds) =>
			arriveInSeconds > nextCheckSeconds + safetyMarginSeconds;
	}
}
