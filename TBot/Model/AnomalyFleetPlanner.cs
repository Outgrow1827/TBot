using System;
using System.Collections.Generic;
using System.Linq;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	public class AnomalyFleetPlan {
		public bool Viable { get; set; }
		public Ships Fleet { get; set; } = new();
		public double ExpectedLossValue { get; set; }
		// Predicted loss as a percentage of the value of the fleet that is sent.
		public double LossPercentage { get; set; }
		public string Reason { get; set; }
	}

	// Picks which of the player's warships to send against an announced anomaly wave: the cheapest predicted loss that still
	// destroys the enemy. The simulator is approximate, so the enemy is inflated by a margin before every simulation.
	public static class AnomalyFleetPlanner {
		private static readonly Buildables[] CombatTypes = {
			Buildables.LightFighter, Buildables.HeavyFighter, Buildables.Cruiser, Buildables.Battleship, Buildables.Battlecruiser,
			Buildables.Bomber, Buildables.Destroyer, Buildables.Deathstar, Buildables.Reaper,
		};
		private static readonly Buildables[] WithPathfinder = CombatTypes.Append(Buildables.Pathfinder).ToArray();
		private const int Steps = 20;

		public static bool HasCombatShips(Ships available) => available != null && WithPathfinder.Any(t => available.GetAmount(t) > 0);

		public static long CountCombatShips(Ships available) => available == null ? 0 : WithPathfinder.Sum(t => available.GetAmount(t));

		// Same wave in both readings: the plan made on one must not be sent against a wave that changed in between.
		public static bool SameWave(OrionWave a, OrionWave b) =>
			a != null && b != null && a.Number == b.Number && a.Weapons == b.Weapons && a.Shielding == b.Shielding && a.Armour == b.Armour &&
			a.Ships.Count == b.Ships.Count && a.Ships.All(kv => b.Ships.TryGetValue(kv.Key, out long n) && n == kv.Value);

		public static Ships WaveToShips(OrionWave wave, double margin = 0) {
			var ships = new Ships();
			foreach (var kv in wave.Ships)
				if (kv.Value > 0)
					ships.SetAmount((Buildables) kv.Key, (long) Math.Ceiling(kv.Value * (1 + margin)));
			return ships;
		}

		public static AnomalyFleetPlan PlanCombat(Ships available, Researches own, OrionWave wave, double enemyMargin = 0.2, double maxLossPercentage = 100) {
			var plan = Plan(available, own, wave, enemyMargin, maxLossPercentage, CombatTypes);
			// Pathfinders are expedition and harvest ships: they join the fight only when the warships alone cannot win within the loss cap.
			if (!plan.Viable && available.GetAmount(Buildables.Pathfinder) > 0) {
				var withPathfinders = Plan(available, own, wave, enemyMargin, maxLossPercentage, WithPathfinder);
				if (withPathfinders.Viable)
					return withPathfinders;
			}
			return plan;
		}

		private static AnomalyFleetPlan Plan(Ships available, Researches own, OrionWave wave, double enemyMargin, double maxLossPercentage, Buildables[] types) {
			var enemy = WaveToShips(wave, enemyMargin);
			if (enemy.IsEmpty())
				return new AnomalyFleetPlan { Reason = "the wave has no known ships" };
			var enemyResearches = new Researches { WeaponsTechnology = wave.Weapons, ShieldingTechnology = wave.Shielding, ArmourTechnology = wave.Armour };

			AnomalyFleetPlan best = null;
			bool wonButTooCostly = false;
			foreach (var candidate in Candidates(available, types)) {
				var result = CombatSimulator.SimulateBattle(enemy, enemyResearches, candidate, new Defences(), own);
				if (!result.AttackerDestroyed || result.DefenderDestroyed)
					continue;
				double loss = types.Sum(t => result.DefenderShipsLost.GetAmount(t) * CombatSimulator.ApproxUnitValue(t));
				double fleetValue = types.Sum(t => candidate.GetAmount(t) * CombatSimulator.ApproxUnitValue(t));
				double lossPercentage = fleetValue > 0 ? loss / fleetValue * 100 : 100;
				if (lossPercentage > maxLossPercentage) {
					wonButTooCostly = true;
					continue;
				}
				if (best == null || loss < best.ExpectedLossValue || (loss == best.ExpectedLossValue && Count(candidate) < Count(best.Fleet)))
					best = new AnomalyFleetPlan { Viable = true, Fleet = candidate, ExpectedLossValue = loss, LossPercentage = lossPercentage };
			}
			return best ?? new AnomalyFleetPlan { Reason = wonButTooCostly ? $"every winning fleet loses more than {maxLossPercentage}% of its value" : "no combination of the available warships destroys the wave" };
		}

		// The whole warfleet and each single type, each at 5% steps.
		private static IEnumerable<Ships> Candidates(Ships available, Buildables[] types) {
			var seen = new HashSet<string>();
			var groups = new List<Buildables[]> { types };
			groups.AddRange(types.Select(t => new[] { t }));
			foreach (var group in groups) {
				for (int step = 1; step <= Steps; step++) {
					var ships = new Ships();
					foreach (var type in group) {
						long amount = available.GetAmount(type) * step / Steps;
						if (amount > 0)
							ships.SetAmount(type, amount);
					}
					if (ships.IsEmpty() || !seen.Add(ships.ToString()))
						continue;
					yield return ships;
				}
			}
		}

		private static long Count(Ships ships) => WithPathfinder.Sum(t => ships.GetAmount(t));
	}
}
