using System;

namespace TBot.Model {
	/// <summary>Decides when a worker skips its cycle because the user took over the game in the ogamed manual mode.</summary>
	public static class ManualModePause {
		/// <summary>Manual mode ends by itself after the idle timeout; workers come back after it plus a random spread, so they don't all return in the same second.</summary>
		public static TimeSpan RetryDelay(TimeSpan idleTimeout, Random random) =>
			idleTimeout + TimeSpan.FromSeconds(random.Next(0, 61));
	}
}
