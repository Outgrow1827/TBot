using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	public class OrionModelsTests {
		// Same field names and shapes the ogamed /bot/orion/missions route writes.
		private const string MissionJson = @"{""SpaceObjectID"":33865217,""Name"":""Lifeform Rescue"",""Level"":195,""Stars"":2,""IsPvp"":false,""IsDelivery"":false,
			""Coordinate"":{""Galaxy"":8,""System"":191,""Position"":1,""Type"":4},""DespawnSeconds"":6915,""NextWaveSeconds"":3508,
			""WaveText"":""Wave: 1 / 2"",""LithiumCost"":248448,""CanCollect"":false,
			""Waves"":[{""Number"":1,""Ships"":{""204"":113,""205"":78,""206"":25,""207"":11},""Weapons"":12,""Shielding"":9,""Armour"":11}]}";

		[Fact]
		public void MissionFromOgamedJsonKeepsEveryField() {
			var mission = JsonConvert.DeserializeObject<OrionMission>(MissionJson);
			Assert.Equal(33865217, mission.SpaceObjectID);
			Assert.Equal(195, mission.Level);
			Assert.Equal(4, mission.Coordinate.Type);
			Assert.Equal(191, mission.Coordinate.System);
			Assert.Equal(248448, mission.LithiumCost);
			Assert.False(mission.CanCollect);
			var wave = Assert.Single(mission.Waves);
			Assert.Equal(113, wave.Ships[204]);
			Assert.Equal(11, wave.Ships[207]);
			Assert.Equal(12, wave.Weapons);
			Assert.Equal(9, wave.Shielding);
			Assert.Equal(11, wave.Armour);
		}

		[Fact]
		public void ScanResultAndActionResultDeserialize() {
			var scan = JsonConvert.DeserializeObject<OrionScanResult>(@"{""AnomalyMissionID"":691256,""Name"":""Delivery: Metal"",""IsPvp"":true,""IsDelivery"":true,""Coordinate"":{""Galaxy"":8,""System"":197,""Position"":2,""Type"":4},""DurationSeconds"":4380,""Waves"":1,""Distance"":2795,""LithiumCost"":73862}");
			Assert.Equal(691256, scan.AnomalyMissionID);
			Assert.True(scan.IsDelivery);
			Assert.Equal(4380, scan.DurationSeconds);
			var result = JsonConvert.DeserializeObject<OrionActionResult>(@"{""Success"":true,""Status"":""success"",""Message"":""Anomaly Mission Activated""}");
			Assert.True(result.Success);
			Assert.Equal("Anomaly Mission Activated", result.Message);
		}
	}
}
