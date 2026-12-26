using System;

namespace TBot.Model {
	// Retry rule for a fleetsave that sent no fleet: at most three failed attempts in total, and only while the attack is still ahead by more than the retry wait.
	public static class FleetSaveRetryPolicy {
		public const int RetryDelaySeconds = 10;
		public const int MaxFailedAttempts = 3;

		public static bool ShouldRetry(int failedAttempts, int arriveInSeconds) =>
			failedAttempts < MaxFailedAttempts && arriveInSeconds > RetryDelaySeconds;
	}
}
