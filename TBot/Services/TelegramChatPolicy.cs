using System;

namespace Tbot.Services {
	public static class TelegramChatPolicy {
		// The channel setting is a numeric chat id or an @username.
		public static bool IsAuthorizedChat(string channel, long chatId, string username) {
			if (string.IsNullOrWhiteSpace(channel))
				return false;
			if (long.TryParse(channel.Trim(), out var configuredId))
				return configuredId == chatId;
			return !string.IsNullOrEmpty(username) && string.Equals(channel.Trim().TrimStart('@'), username, StringComparison.OrdinalIgnoreCase);
		}
	}
}
