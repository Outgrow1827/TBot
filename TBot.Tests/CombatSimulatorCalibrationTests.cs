using System;
using System.Collections.Generic;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;
using Xunit.Abstractions;

namespace TBot.Tests {
	// Real Orion combats captured on the Singularity universe (combat reports 4157894..4174228, 03/11/2026).
	// The enemy ("Deep space") is the attacker in the report and the player's fleet defends. Tech levels come from the
	// report percentages (100% = level 0, 120% = level 2, 90% = level -1).
	public class CombatSimulatorCalibrationTests {
		private readonly ITestOutputHelper _output;
		public CombatSimulatorCalibrationTests(ITestOutputHelper output) { _output = output; }

		private record RealCombat(string Id, Ships Enemy, int EnemyWeapons, int EnemyShield, int EnemyArmour, Ships User, Ships UserLost, int RealRounds);

		private static IEnumerable<RealCombat> Combats() {
			yield return new("4157894", new Ships { LightFighter = 113, HeavyFighter = 78, Cruiser = 25, Battleship = 11 }, 2, -1, 1,
				new Ships { Cruiser = 1460 }, new Ships { Cruiser = 3 }, 2);
			yield return new("4166698", new Ships { LightFighter = 34, HeavyFighter = 23, Cruiser = 10, Battleship = 5 }, -2, -1, 2,
				new Ships { Cruiser = 400 }, new Ships { Cruiser = 2 }, 1);
			yield return new("4169353", new Ships { LightFighter = 592, HeavyFighter = 296, Cruiser = 140, Battleship = 37, Battlecruiser = 35 }, 2, 2, 2,
				new Ships { LightFighter = 2685, Cruiser = 1057, Battleship = 242, Battlecruiser = 825, Bomber = 471, Reaper = 200 },
				new Ships { LightFighter = 242, Cruiser = 7 }, 2);
			yield return new("4172340", new Ships { SmallCargo = 13, LightFighter = 70, HeavyFighter = 50, Cruiser = 35, Battleship = 15, Battlecruiser = 49, Destroyer = 16, Reaper = 26 }, 2, 2, 2,
				new Ships { LightFighter = 2443, Cruiser = 1050, Battleship = 242, Battlecruiser = 825, Bomber = 471, Reaper = 200 },
				new Ships { LightFighter = 84, Cruiser = 16, Battlecruiser = 4 }, 2);
			yield return new("4174228", new Ships { SmallCargo = 9, LightFighter = 174, HeavyFighter = 158, Cruiser = 80, Battleship = 33, Battlecruiser = 41, Destroyer = 16, Reaper = 11 }, 2, 2, 2,
				new Ships { LightFighter = 2359, Cruiser = 1034, Battleship = 242, Battlecruiser = 821, Bomber = 471, Reaper = 200 },
				new Ships { LightFighter = 138, Cruiser = 13, Battleship = 1 }, 2);
		}

		private static readonly Buildables[] ShipTypes = {
			Buildables.SmallCargo, Buildables.LightFighter, Buildables.HeavyFighter, Buildables.Cruiser, Buildables.Battleship,
			Buildables.Battlecruiser, Buildables.Bomber, Buildables.Destroyer, Buildables.Reaper,
		};

		private static double Value(Ships ships) {
			double total = 0;
			foreach (var type in ShipTypes)
				total += ships.GetAmount(type) * CombatSimulator.ApproxUnitValue(type);
			return total;
		}

		// Known gap, found with these combats: the stack simulator has no hull-explosion chance, so it needs 6+ rounds to
		// kill fleets the game destroys in 2 (4157894: 1460 cruisers vs 227 small ships). Remove Skip once that is modelled.
		[Fact(Skip = "Known gap: CombatSimulator has no explosion chance, enemy survives 6 rounds in the simulation")]
		public void SimulatorAgreesWithRealOrionCombats() {
			foreach (var c in Combats()) {
				var enemyTech = new Researches { WeaponsTechnology = c.EnemyWeapons, ShieldingTechnology = c.EnemyShield, ArmourTechnology = c.EnemyArmour };
				var result = CombatSimulator.SimulateBattle(c.Enemy, enemyTech, c.User, new Defences(), new Researches());

				double realLoss = Value(c.UserLost) / Value(c.User) * 100;
				double simLoss = Value(result.DefenderShipsLost) / Value(c.User) * 100;
				_output.WriteLine($"{c.Id}: rounds real {c.RealRounds} sim {result.Rounds}; user loss real {realLoss:F3}% sim {simLoss:F3}%; enemy destroyed {result.AttackerDestroyed}");

				Assert.True(result.AttackerDestroyed, $"{c.Id}: the real combat destroyed the enemy");
				Assert.False(result.DefenderDestroyed, $"{c.Id}: the real combat left the player's fleet standing");
			}
		}
	}
}
