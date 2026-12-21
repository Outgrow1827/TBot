using System;

namespace TBot.Model {
	// Sizes the cargo fleet of a delivery anomaly: it has to carry the amount the mission asks for, plus a small margin
	// because the game shows that amount as an approximation.
	public static class AnomalyDeliveryPlanner {
		// Extra capacity on top of what is needed; 0.5 sends 1.5x. A real 6-wave Delivery (2026-11-16) was covered by 2.7x the last wave.
		public const double Margin = 0.5;

		// Ships needed to carry the reward; 0 when the reward or the capacity of one ship is unknown.
		public static long ShipsNeeded(long reward, long capacityPerShip) {
			if (reward <= 0 || capacityPerShip <= 0)
				return 0;
			return (long) Math.Ceiling(reward * (1 + Margin) / capacityPerShip);
		}

		// What to send: the ships needed, or every ship available when there are fewer.
		public static long ShipsToSend(long reward, long capacityPerShip, long available) {
			return Math.Min(ShipsNeeded(reward, capacityPerShip), Math.Max(0, available));
		}

		// Large cargo ships first, then small ones, until the capacity needed (plus the margin) is covered.
		// Enough is false when the ships at hand cannot cover it.
		public static (long Large, long Small, bool Enough) Plan(long requiredCapacity, long largeCapacity, long largeAvailable, long smallCapacity, long smallAvailable) {
			if (requiredCapacity <= 0 || largeCapacity <= 0)
				return (0, 0, false);
			long need = (long) Math.Ceiling(requiredCapacity * (1 + Margin));
			long large = Math.Min(Math.Max(0, largeAvailable), (long) Math.Ceiling((double) need / largeCapacity));
			long left = need - large * largeCapacity;
			long small = left > 0 && smallCapacity > 0 ? Math.Min(Math.Max(0, smallAvailable), (long) Math.Ceiling((double) left / smallCapacity)) : 0;
			return (large, small, large * largeCapacity + small * smallCapacity >= need);
		}
	}
}
