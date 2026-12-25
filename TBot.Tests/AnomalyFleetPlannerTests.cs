using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	public class AnomalyFleetPlannerTests {
		private static OrionWave SmallWave() => new() { Number = 1, Ships = { [204] = 100 }, Weapons = 0, Shielding = 0, Armour = 0 };

		[Fact]
		public void WaveToShipsAppliesMarginAndRoundsUp() {
			var ships = AnomalyFleetPlanner.WaveToShips(SmallWave(), 0.2);
			Assert.Equal(120, ships.LightFighter);
		}

		[Fact]
		public void ChoosesCheapestFleetThatStillWins() {
			var available = new Ships { LightFighter = 5000, Cruiser = 2000, Battleship = 500 };
			var plan = AnomalyFleetPlanner.PlanCombat(available, new Researches(), SmallWave());
			Assert.True(plan.Viable);
			Assert.True(plan.Fleet.LightFighter <= 5000 && plan.Fleet.Cruiser <= 2000 && plan.Fleet.Battleship <= 500);
			// Sending everything cannot be cheaper than the plan it was compared against.
			var everything = AnomalyFleetPlanner.PlanCombat(new Ships { Battleship = 500 }, new Researches(), SmallWave());
			Assert.True(plan.ExpectedLossValue <= everything.ExpectedLossValue + 1);
		}

		[Fact]
		public void NotViableWhenFleetCannotWin() {
			var wave = new OrionWave { Number = 1, Ships = { [207] = 10000 }, Weapons = 20, Shielding = 20, Armour = 20 };
			var plan = AnomalyFleetPlanner.PlanCombat(new Ships { LightFighter = 10 }, new Researches(), wave);
			Assert.False(plan.Viable);
			Assert.False(string.IsNullOrEmpty(plan.Reason));
		}

		[Fact]
		public void LossCapRejectsPlansOverTheLimit() {
			var available = new Ships { Cruiser = 450 };
			var wave = new OrionWave { Number = 1, Ships = { [204] = 1000 } };
			var open = AnomalyFleetPlanner.PlanCombat(available, new Researches(), wave);
			Assert.True(open.Viable, open.Reason);
			// The simulator predicts no loss for this fight, so a 0% cap still accepts it...
			Assert.True(AnomalyFleetPlanner.PlanCombat(available, new Researches(), wave, 0.2, 0).Viable);
			// ...and an impossible cap rejects every winning fleet and says why.
			var capped = AnomalyFleetPlanner.PlanCombat(available, new Researches(), wave, 0.2, -1);
			Assert.False(capped.Viable);
			Assert.Contains("loses more than", capped.Reason);
		}

		[Fact]
		public void PathfindersJoinOnlyWhenTheWarshipsCannotWin() {
			var wave = new OrionWave { Number = 1, Ships = { [204] = 200 } };
			var needed = AnomalyFleetPlanner.PlanCombat(new Ships { LightFighter = 10, Pathfinder = 3000 }, new Researches(), wave);
			Assert.True(needed.Viable, needed.Reason);
			Assert.True(needed.Fleet.Pathfinder > 0);
			// Warships that win alone leave the Pathfinders at home.
			var enough = AnomalyFleetPlanner.PlanCombat(new Ships { LightFighter = 5000, Pathfinder = 100 }, new Researches(), SmallWave());
			Assert.True(enough.Viable, enough.Reason);
			Assert.Equal(0, enough.Fleet.Pathfinder);
		}

		[Fact]
		public void NotViableWithEmptyWave() {
			var plan = AnomalyFleetPlanner.PlanCombat(new Ships { Cruiser = 100 }, new Researches(), new OrionWave());
			Assert.False(plan.Viable);
		}

		[Fact]
		public void CombatFleetNeedsWarships() {
			Assert.True(AnomalyFleetPlanner.HasCombatShips(new Ships { Cruiser = 1 }));
			Assert.False(AnomalyFleetPlanner.HasCombatShips(new Ships { LargeCargo = 500 }));
			Assert.False(AnomalyFleetPlanner.HasCombatShips(null));
		}

		[Fact]
		public void APathfinderOnlyFleetCountsAsCombat() {
			var ships = new Ships { Pathfinder = 3 };
			Assert.True(AnomalyFleetPlanner.HasCombatShips(ships));
			Assert.Equal(3, AnomalyFleetPlanner.CountCombatShips(ships));
		}
	}
}
