using System;
using System.Collections.Generic;
using System.Linq;

namespace TBot.Model {
	public static class AutoFarmScanPlanner {
		// In the game a spy report shows fleet and defenses when probes - (espionage level difference)^2 reaches 3, so a level difference d needs d^2 + 3 probes.
		public static int ProbesForLevelDifference(int levelDifference) => levelDifference * levelDifference + 3;

		/// <summary>The largest espionage level difference these probes still see through.</summary>
		public static int CoveredLevelDifference(int probes) => probes < 3 ? 0 : (int) Math.Floor(Math.Sqrt(probes - 3));

		/// <summary>Probes for the given try of a target (1 = NumProbes). The second try covers three more levels and the third one more again, so 10 probes go to 28 and then 39; the next row in the table (12) would be too close to be worth a mission.</summary>
		public static int EscalatedProbes(int numProbes, int attempt) {
			if (attempt <= 1)
				return numProbes;
			int covered = CoveredLevelDifference(numProbes);
			int levels = covered + (attempt == 2 ? 3 : 4);
			return Math.Max(numProbes + 1, ProbesForLevelDifference(levels));
		}

		/// <summary>Seconds to wait before the next AutoFarm cycle while it is still filling the attack slots: until the probes that are out are back, so their reports can be read and attacked. Null means the normal CheckInterval applies: every attack slot is taken, or no probe is out and there is nothing to wait for.</summary>
		public static int? FillRetryDelaySeconds(int attackSlots, int? ownProbeSeconds) =>
			attackSlots <= 0 ? null : ownProbeSeconds;

		/// <summary>True when the targets that qualify plus the probes still out for their reports already fill the attack slots, so the scan can stop. With no attack slot left, probing more is pointless too.</summary>
		public static bool AttackSlotsAreCovered(int pendingQualified, int probesOut, int attackSlots) =>
			attackSlots <= 0 || pendingQualified + probesOut >= attackSlots;

		/// <summary>How many systems away from the origin's system a system is, going the short way round when the universe wraps. Within another galaxy the game's flight distance is the same for every system, so this is what puts the nearest systems first.</summary>
		public static int SystemOffset(int system, int originSystem, int systemsNumber, bool donutSystem) {
			int direct = Math.Abs(system - originSystem);
			return donutSystem && systemsNumber > 0 ? Math.Min(direct, systemsNumber - direct) : direct;
		}

		public static IReadOnlyList<int> EnumerateSystems(int startSystem, int endSystem, int resumeSystem) {
			if (endSystem < startSystem)
				return Array.Empty<int>();

			int count = endSystem - startSystem + 1;
			int normalizedResume = Math.Clamp(resumeSystem, startSystem, endSystem) - startSystem;
			return Enumerable.Range(0, count)
				.Select(offset => startSystem + ((normalizedResume + offset) % count))
				.ToArray();
		}
	}
}
