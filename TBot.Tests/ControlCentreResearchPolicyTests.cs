using System.Collections.Generic;
using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	public class ControlCentreResearchPolicyTests {
		private static OrionTechnology Tech(long id, string status, long level) => new OrionTechnology { ID = id, Status = status, Level = level };

		[Fact]
		public void PicksTheFirstBuildingInOrderThatIsBelowItsTargetAndAvailable() {
			var techs = new[] { Tech(4001, "on", 0), Tech(4002, "on", 2), Tech(4003, "on", 0) };
			var targets = new Dictionary<long, int> { { 4001, 5 }, { 4002, 3 }, { 4003, 5 } };
			Assert.Equal(4002, ControlCentreResearchPolicy.Next(techs, targets)); // Lithium comes first
			targets[4002] = 2; // target reached
			Assert.Equal(4001, ControlCentreResearchPolicy.Next(techs, targets));
		}

		[Fact]
		public void IgnoresZeroTargetsAndBuildingsThatAreNotOn() {
			var techs = new[] { Tech(4001, "active", 1), Tech(4002, "disabled", 0), Tech(4003, "on", 0) };
			Assert.Null(ControlCentreResearchPolicy.Next(techs, new Dictionary<long, int> { { 4001, 5 }, { 4002, 5 } }));
			Assert.Null(ControlCentreResearchPolicy.Next(techs, new Dictionary<long, int> { { 4003, 0 } }));
			Assert.Equal(4003, ControlCentreResearchPolicy.Next(techs, new Dictionary<long, int> { { 4003, 1 } }));
			Assert.Null(ControlCentreResearchPolicy.Next(new List<OrionTechnology>(), new Dictionary<long, int> { { 4001, 5 } }));
		}
	}
}
