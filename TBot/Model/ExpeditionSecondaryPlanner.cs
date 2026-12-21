using System;

namespace TBot.Model {
	/// <summary>How many ships of the secondary type join one expedition fleet.</summary>
	public static class ExpeditionSecondaryPlanner {
		/// <param name="stock">Ships of the secondary type at the origin.</param>
		/// <param name="alreadyInFleet">Ships of that type the fleet already carries (an escort may use the same type).</param>
		/// <param name="pending">Expeditions still to leave this origin, so the stock is shared between them.</param>
		/// <param name="primaryCount">Primary ships in this fleet; the ratio is relative to it.</param>
		/// <returns>The amount to add, or null when it is below MinSecondaryToSend, which means the fleet is not sent.</returns>
		public static long? Plan(long stock, long alreadyInFleet, int pending, long primaryCount, decimal ratio, long minimum) {
			if (ratio < 0 || minimum < 0)
				throw new ArgumentException("SecondaryToPrimaryRatio and MinSecondaryToSend must not be negative.");
			pending = Math.Max(1, pending);
			var available = Math.Max(0, stock - Math.Max(0, alreadyInFleet));
			var share = (available + pending - 1) / pending;
			primaryCount = Math.Max(0, primaryCount);
			// Compared before multiplying, so an enormous configured ratio saturates instead of overflowing.
			var ratioLimit = primaryCount == 0 ? 0L
				: ratio >= (decimal) long.MaxValue / primaryCount ? long.MaxValue
				: (long) decimal.Floor(primaryCount * ratio);
			var toSend = Math.Min(share, ratioLimit);
			return toSend < minimum ? null : toSend;
		}
	}
}
