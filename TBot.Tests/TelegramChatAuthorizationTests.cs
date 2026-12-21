using Xunit;
using Tbot.Services;

namespace TBot.Tests {
	// Commands from any chat used to be executed; only the configured chat may give them.
	public class TelegramChatAuthorizationTests {
		[Fact]
		public void NumericChannelAcceptsOnlyThatChatId() {
			Assert.True(TelegramChatPolicy.IsAuthorizedChat("12345", 12345, null));
			Assert.False(TelegramChatPolicy.IsAuthorizedChat("12345", 99999, null));
		}

		[Fact]
		public void UsernameChannelMatchesWithoutTheAtSignAndIgnoringCase() {
			Assert.True(TelegramChatPolicy.IsAuthorizedChat("@MyChannel", 1, "mychannel"));
			Assert.False(TelegramChatPolicy.IsAuthorizedChat("@MyChannel", 1, "other"));
			Assert.False(TelegramChatPolicy.IsAuthorizedChat("@MyChannel", 1, null));
		}

		[Fact]
		public void EmptyChannelAcceptsNobody() {
			Assert.False(TelegramChatPolicy.IsAuthorizedChat("", 1, "x"));
			Assert.False(TelegramChatPolicy.IsAuthorizedChat(null, 1, "x"));
		}
	}
}
