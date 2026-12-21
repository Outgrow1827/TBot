using System.Collections.Concurrent;

namespace TBot.Model {
	/// <summary>A silence request made from Telegram, per instance. The Defender's alarm loop reads it together with the click in the game window.</summary>
	public static class TelegramAlarmSilence {
		private static readonly ConcurrentDictionary<string, bool> _requests = new();

		public static void Request(string instanceAlias) => _requests[instanceAlias] = true;

		/// <summary>True once per request.</summary>
		public static bool Consume(string instanceAlias) => _requests.TryRemove(instanceAlias, out _);
	}
}