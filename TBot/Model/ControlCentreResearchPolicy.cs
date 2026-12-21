using System.Collections.Generic;
using System.Linq;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	// Chooses which Control Centre building a planet improves next.
	public static class ControlCentreResearchPolicy {
		// TargetLevels key and game id, in the order they compete for the planet's build queue.
		public static readonly (string Key, long Id)[] Order = {
			("Lithium", 4002), ("Ships", 4001), ("Metal", 4003), ("Crystal", 4004),
			("SpeciesPoints", 4005), ("Deuterium", 4006), ("CatalyticConverter", 4007),
		};

		// Returns the id to improve, or null. Only a building the game marks "on" is picked; targets of 0 or less are ignored.
		public static long? Next(IEnumerable<OrionTechnology> technologies, IReadOnlyDictionary<long, int> targets) {
			var byId = technologies.ToDictionary(t => t.ID);
			foreach (var (_, id) in Order) {
				if (targets.TryGetValue(id, out int target) && target > 0 && byId.TryGetValue(id, out var tech) && tech.Status == "on" && tech.Level < target)
					return id;
			}
			return null;
		}
	}
}
