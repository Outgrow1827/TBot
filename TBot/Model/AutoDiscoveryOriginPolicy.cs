using System.Collections.Generic;
using System.Linq;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	/// <summary>Which celestials AutoDiscovery sends from when no origin is configured.</summary>
	public static class AutoDiscoveryOriginPolicy {
		// Planets only, richest first by metal + crystal + deuterium; a missing resource snapshot counts as zero.
		public static List<Celestial> RichestPlanetsFirst(IEnumerable<Celestial> celestials) =>
			(celestials ?? Enumerable.Empty<Celestial>())
				.Where(c => c?.Coordinate != null && c.Coordinate.Type == Celestials.Planet)
				.OrderByDescending(c => c.Resources?.TotalResources ?? 0)
				.ToList();

		// The same list starting at another origin each run, so every origin gets its turn first.
		public static List<T> Rotate<T>(IReadOnlyList<T> items, int start) {
			var result = new List<T>();
			if (items == null || items.Count == 0)
				return result;
			int first = ((start % items.Count) + items.Count) % items.Count;
			for (int i = 0; i < items.Count; i++)
				result.Add(items[(first + i) % items.Count]);
			return result;
		}

		// Origins with the nearest open destination first; origins at the same distance keep their order.
		public static List<T> OrderByNearest<T>(IReadOnlyList<T> items, System.Func<T, int> distance) =>
			(items ?? new List<T>()).OrderBy(distance).ToList();

		// Fleets one origin may send: an even split of what is left; an origin that sends less leaves the rest to the next ones.
		public static int Share(int fleetsLeft, int originsLeft) =>
			fleetsLeft <= 0 || originsLeft <= 0 ? 0 : (fleetsLeft + originsLeft - 1) / originsLeft;
	}
}
