using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TBot.Ogame.Infrastructure.Enums;

namespace TBot.Model {
	// Decides whether AutoAnomaly may spend Lithium on a new scan. The game still refuses a scan it cannot pay for.
	public static class AnomalyScanPolicy {
		// Each Missions switch controls its own kind: a delivery anomaly follows Delivery only, whatever its PvP flag says.
		// Every other anomaly has combat waves: it needs Combat on and the switch of its type (PvE or PvP).
		public static bool Accepts(bool isPvp, bool isDelivery, bool pve, bool pvp, bool delivery, bool combat = true) =>
			isDelivery ? delivery : (combat && (isPvp ? pvp : pve));

		// True when a fleet that arrives at this time of day lands inside the sleep window (the window may cross midnight).
		public static bool ArrivesDuringSleep(System.DateTime arrival, System.TimeSpan goToSleep, System.TimeSpan wakeUp) {
			var time = arrival.TimeOfDay;
			if (goToSleep == wakeUp)
				return false;
			return goToSleep < wakeUp ? time >= goToSleep && time < wakeUp : time >= goToSleep || time < wakeUp;
		}

		public static readonly string[] RewardTypes = { "Metal", "Crystal", "Deuterium", "RandomShips", "LifeformExperience", "Artefacts" };

		// An anomaly counts when at least one reward it offers is accepted; one that lists no reward is not filtered.
		// With every type false the filter is off, so a config of all false does not stop the worker.
		public static bool AcceptsRewards(IReadOnlyCollection<string> offered, Func<string, bool> isAccepted) =>
			!RewardTypes.Any(isAccepted) || offered == null || offered.Count == 0 || offered.Any(isAccepted);

		// A scanned anomaly counts only when it is in the galaxy the scan is meant for (0 = any galaxy).
		public static bool InGalaxy(int resultGalaxy, int wantedGalaxy) => wantedGalaxy <= 0 || resultGalaxy == wantedGalaxy;

		// A scanned anomaly is worth activating only when the time left before its first wave is at least minHours (0 = no limit).
		public static bool MeetsMinDuration(long durationSeconds, double minHours) => minHours <= 0 || durationSeconds >= minHours * 3600;

		// Activation order: PvP combat, PvP delivery, PvE combat, PvE delivery (the type stamp first, then the nature).
		public static int KindRank(bool isPvp, bool isDelivery) => (isPvp ? 0 : 2) + (isDelivery ? 1 : 0);

		// True when every anomaly slot of the scanner is taken, so the game would refuse any further activation or scan.
		public static bool DiscoveryFull(long discoveryUsed, long discoveryCapacity) => discoveryCapacity > 0 && discoveryUsed >= discoveryCapacity;

		// Without a viable combat fleet only a delivery anomaly can be activated, so only it may stop a new scan.
		public static bool CanActivate(bool isDelivery, bool combatFleetViable) => isDelivery || combatFleetViable;

		// With two or more slots one stays free for Delivery, so a combat mission stuck without a fleet cannot hold them all.
		// An unknown capacity (0) sets no limit.
		public static long CombatSlotsFree(long discoveryCapacity, long activeCombatMissions) {
			if (discoveryCapacity <= 0)
				return long.MaxValue;
			long allowed = discoveryCapacity >= 2 ? discoveryCapacity - 1 : discoveryCapacity;
			return Math.Max(0, allowed - activeCombatMissions);
		}

		// The mirror rule: while combat is possible, Delivery leaves one slot free so PvP and PvE can always be activated.
		public static long DeliverySlotsFree(long discoveryCapacity, long activeDeliveries, bool combatViable) {
			if (discoveryCapacity <= 0)
				return long.MaxValue;
			long allowed = combatViable && discoveryCapacity >= 2 ? discoveryCapacity - 1 : discoveryCapacity;
			return Math.Max(0, allowed - activeDeliveries);
		}

		// Check interval in minutes (RandomizeHelper.CalcRandomInterval(int, int) multiplies by 60000). A missing key used to read as 0
		// (NullExceptionPreventer converts to 0), which made the worker run every 0 ms. Missing or invalid values fall back to 1..2 minutes.
		public static (int Min, int Max) CheckIntervalMinutes(long? min, long? max) {
			int lo = (int) Math.Max(1, min ?? 1);
			int hi = (int) Math.Max(lo, max ?? lo + 1);
			return (lo, hi);
		}

		// The panel's wave header reads "current / total" with a localised label (e.g. "Wave: 2 / 4", "Welle: 2 / 4").
		// Returns the current wave, or null when it does not parse.
		public static int? CurrentWaveNumber(string waveText) {
			var m = System.Text.RegularExpressions.Regex.Match(waveText ?? "", @"(\d+)\s*/\s*(\d+)");
			return m.Success && int.TryParse(m.Groups[1].Value, out int current) ? current : null;
		}

		// A fleet must land this many seconds before the next wave: the margin absorbs the time between the check and the send.
		public const long WaveMarginSeconds = 10;

		// True when a fleet with this flight time still lands before the wave. nextWaveSeconds <= 0 means no wave timer is known.
		public static bool ReachesBeforeWave(long flightSeconds, long nextWaveSeconds) =>
			nextWaveSeconds <= 0 || flightSeconds + WaveMarginSeconds < nextWaveSeconds;

		// Planets and moons both carry warships and can launch a combat fleet; debris and deep space cannot.
		public static bool IsWarfleetLocation(Celestials type) => type == Celestials.Planet || type == Celestials.Moon;

		// A combat anomaly is skipped when an earlier one of the same type and an equal or lower level had a wave no fleet could beat,
		// unless the warfleet has grown since then. Activating it would only spend Lithium on a fight that cannot be won.
		public static bool SkipUnbeatable(long level, long unbeatableLevel, long combatShips, long combatShipsThen) =>
			unbeatableLevel > 0 && level >= unbeatableLevel && combatShips <= combatShipsThen;

		// The veto table is keyed by type and by the galaxy of the anomaly itself, not of Scan.Planet: without Scan.Planet the
		// scan accepts every galaxy, so one galaxy's verdict must not block another's.
		public static void RecordUnbeatable(IDictionary<(bool IsPvp, int Galaxy), (long Level, long Ships)> table, bool isPvp, int galaxy, long level, long combatShips) {
			var key = (isPvp, galaxy);
			// The ship count belongs to the lowest level: a harder anomaly's verdict must not replace the evidence of an easier one.
			if (!table.TryGetValue(key, out var known) || level < known.Level)
				table[key] = (level, combatShips);
		}

		public static bool IsVetoed(IDictionary<(bool IsPvp, int Galaxy), (long Level, long Ships)> table, bool isPvp, int galaxy, long level, long combatShips) =>
			table.TryGetValue((isPvp, galaxy), out var known) && SkipUnbeatable(level, known.Level, combatShips, known.Ships);

		// Returns null when a scan may run, otherwise the reason it must not.
		public static string WhyNotScan(double lithium, double minLithiumToStart, bool acceptableAnomalyWaiting, long discoveryUsed, long discoveryCapacity) {
			if (DiscoveryFull(discoveryUsed, discoveryCapacity))
				return string.Format(CultureInfo.InvariantCulture, "all {0} anomaly slots are in use", discoveryCapacity);
			if (acceptableAnomalyWaiting)
				return "an acceptable scanned anomaly is already waiting to be activated";
			if (lithium < minLithiumToStart)
				return string.Format(CultureInfo.InvariantCulture, "Lithium {0:N0} is below the {1:N0} needed to start", Math.Floor(lithium), minLithiumToStart);
			return null;
		}
	}
}
