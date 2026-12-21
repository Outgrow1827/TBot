namespace TBot.Ogame.Infrastructure.Models {
	// One position of a system as the game offers it for a Search for Lifeforms mission.
	public class DiscoveryPosition {
		public Coordinate Coordinate { get; set; }
		public bool Available { get; set; }
		// Seconds until the position can be searched again; 0 when it is available or the game gave no readable time.
		public long CooldownSeconds { get; set; }
	}
}
