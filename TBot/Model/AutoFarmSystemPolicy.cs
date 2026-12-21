using System.Collections.Generic;
using System.Linq;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	/// <summary>
	/// Defines which galaxy-view results are useful to AutoFarm and which
	/// systems can safely receive the long empty-system cooldown.
	/// </summary>
	public static class AutoFarmSystemPolicy {
		public static bool IsEligibleTarget(Planet planet) {
			return planet != null
				&& planet.Inactive
				&& !planet.Administrator
				&& !planet.Banned
				&& !planet.Vacation;
		}

		/// <summary>A moon read from the galaxy view has no coordinate of its own; it sits at its planet's position.</summary>
		public static Coordinate MoonCoordinate(Planet planet) =>
			planet.Moon?.Coordinate ?? new Coordinate(planet.Coordinate.Galaxy, planet.Coordinate.System, planet.Coordinate.Position, Celestials.Moon);

		/// <summary>The owner's rank from the galaxy view: the planet itself, or for a moon its planet in the same scan. False when the scan has no player data for it.</summary>
		public static bool TryGetPlayerRank(Celestial planet, IEnumerable<Celestial> scannedTargets, out int rank) {
			rank = 0;
			if (planet == null)
				return false;
			Planet owner = planet.Coordinate.Type == Celestials.Planet
				? planet as Planet
				: (scannedTargets ?? Enumerable.Empty<Celestial>()).OfType<Planet>()
					.FirstOrDefault(t => t.HasCoords(new Coordinate(planet.Coordinate.Galaxy, planet.Coordinate.System, planet.Coordinate.Position, Celestials.Planet)));
			if (owner?.Player == null)
				return false;
			rank = owner.Player.Rank;
			return true;
		}

		public static bool IsVacationInactive(Planet planet) {
			return planet != null && planet.Inactive && planet.Vacation;
		}

		public static bool IsEmptySystem(IEnumerable<Planet> planets) {
			var knownPlanets = (planets ?? Enumerable.Empty<Planet>())
				.Where(planet => planet != null)
				.ToList();

			// "Empty" means nothing was seen or only vacation-inactive planets; a real or ineligible inactive player means a visited system and the normal cooldown.
			return knownPlanets.Count == 0 || knownPlanets.All(IsVacationInactive);
		}

		public static List<Celestial> GetEligibleTargets(IEnumerable<Planet> planets) {
			return (planets ?? Enumerable.Empty<Planet>())
				.Where(IsEligibleTarget)
				.Cast<Celestial>()
				.ToList();
		}
	}
}
