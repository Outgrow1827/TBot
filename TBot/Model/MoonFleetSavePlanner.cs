using System;
using System.Linq;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	/// <summary>Splits the fleet of a moon under attack: the fewest cargo ships able to carry the resources stay for the fleetsave, every other ship jumps through the gate.</summary>
	public static class MoonFleetSavePlanner {
		private static readonly Buildables[] CarrierTypes = { Buildables.LargeCargo, Buildables.SmallCargo, Buildables.Recycler, Buildables.Pathfinder };

		/// <returns>The ships that stay. When the cargo ships cannot hold everything, all of them stay and the surplus resources are left behind.</returns>
		public static Ships SelectCarriers(Ships movable, long toCarry, Func<Buildables, long> capacityOf) {
			var carriers = new Ships();
			long remaining = toCarry;
			foreach (var type in CarrierTypes.OrderByDescending(capacityOf)) {
				long capacity = capacityOf(type);
				long stock = movable.GetAmount(type);
				if (remaining <= 0 || capacity <= 0 || stock <= 0)
					continue;
				long taken = Math.Min(stock, (remaining + capacity - 1) / capacity);
				carriers.SetAmount(type, taken);
				remaining -= taken * capacity;
			}
			return carriers;
		}

		public static Ships Spare(Ships movable, Ships carriers) {
			var spare = new Ships();
			foreach (Buildables type in Enum.GetValues(typeof(Buildables))) {
				long left = movable.GetAmount(type) - carriers.GetAmount(type);
				if (left > 0)
					spare.SetAmount(type, left);
			}
			return spare;
		}
	}
}
