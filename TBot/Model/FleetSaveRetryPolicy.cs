using System;

namespace TBot.Model {
	// Retry rule for a fleetsave that sent no fleet. The limit is the time left before impact, not a number of attempts:
	// the retry waits a tenth of the remaining time (10 to 120 seconds) and stops when the impact is too close to act.
	public static class FleetSaveRetryPolicy {
		public const int MinimumRetrySeconds = 10;
		public const int MaximumRetrySeconds = 120;

		public static bool ShouldRetry(int arriveInSeconds) => arriveInSeconds > MinimumRetrySeconds;

		public static int RetryIntervalSeconds(int arriveInSeconds) =>
			Math.Clamp(arriveInSeconds / 10, MinimumRetrySeconds, MaximumRetrySeconds);
	}
}
