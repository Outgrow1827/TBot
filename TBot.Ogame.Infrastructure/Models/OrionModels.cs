using System.Collections.Generic;

namespace TBot.Ogame.Infrastructure.Models {
	// Anomaly (Orion) panel data as served by the ogamed /bot/orion routes. Coordinate.Type 4 is the anomaly itself.
	public class OrionCoordinate {
		public int Galaxy { get; set; }
		public int System { get; set; }
		public int Position { get; set; }
		public int Type { get; set; }
	}

	// Enemy fleet announced for one wave; Ships is keyed by ship ID, the three levels are the ones the enemy fights with.
	public class OrionWave {
		public int Number { get; set; }
		public Dictionary<long, long> Ships { get; set; } = new();
		public int Weapons { get; set; }
		public int Shielding { get; set; }
		public int Armour { get; set; }
	}

	public class OrionReward {
		public string Name { get; set; }
		public long Quantity { get; set; }
	}

	public class OrionMission {
		public long SpaceObjectID { get; set; }
		public string Name { get; set; }
		public int Level { get; set; }
		public int Stars { get; set; }
		public bool IsPvp { get; set; }
		public bool IsDelivery { get; set; }
		public OrionCoordinate Coordinate { get; set; } = new();
		public long DespawnSeconds { get; set; }
		public long NextWaveSeconds { get; set; }
		public string WaveText { get; set; }
		public long LithiumCost { get; set; }
		public bool CanCollect { get; set; }
		public List<OrionWave> Waves { get; set; } = new();
		public List<OrionReward> Rewards { get; set; } = new();
	}

	public class OrionScanResult {
		public long AnomalyMissionID { get; set; }
		public string Name { get; set; }
		public int Level { get; set; }
		public int Stars { get; set; }
		public bool IsPvp { get; set; }
		public bool IsDelivery { get; set; }
		public OrionCoordinate Coordinate { get; set; } = new();
		public long DurationSeconds { get; set; }
		public long Waves { get; set; }
		public long Distance { get; set; }
		public List<string> RewardTypes { get; set; } = new();
		public long LithiumCost { get; set; }
	}

	public class OrionScannerInfo {
		public long MaxLevel { get; set; }
		public long MaxResults { get; set; }
		public long DiscoveryUsed { get; set; }
		public long DiscoveryCapacity { get; set; }
		public long CenterGalaxy { get; set; }
		public long CenterSystem { get; set; }
	}

	public class OrionTechnology {
		public long ID { get; set; }
		public string Name { get; set; }
		// The game's flag: "on" can be improved now, "active" is being improved, "disabled" is not available.
		public string Status { get; set; }
		public long Level { get; set; }
	}

	public class OrionLithium {
		public double Current { get; set; }
		public double PerHour { get; set; }
		public double NextDepletionSeconds { get; set; }
	}

	public class OrionActionResult {
		public bool Success { get; set; }
		public string Status { get; set; }
		public string Message { get; set; }
	}
}
