using Newtonsoft.Json.Linq;
using TBot.WebUI.Services;
using Xunit;

namespace TBot.Tests {
	// A numeric ChatId was shown in clear text because only string secrets were masked.
	public class SettingsGuardNumericSecretTests {
		[Fact]
		public void NumericChatIdIsMaskedAndRestoredOnSave() {
			var stored = JObject.Parse("{\"Telegram\":{\"ChatId\":123456789,\"Active\":true}}");
			var shown = (JObject) stored.DeepClone();

			SettingsGuard.MaskSecrets(shown);
			Assert.NotEqual(123456789L, (long?) (shown["Telegram"]["ChatId"].Type == JTokenType.Integer ? (long) shown["Telegram"]["ChatId"] : (long?) null));

			SettingsGuard.RestoreSecrets(shown, stored);
			Assert.Equal(123456789L, (long) shown["Telegram"]["ChatId"]);
		}

		[Fact]
		public void ZeroChatIdStaysVisible() {
			var json = JObject.Parse("{\"Telegram\":{\"ChatId\":0}}");
			SettingsGuard.MaskSecrets(json);
			Assert.Equal(0L, (long) json["Telegram"]["ChatId"]);
		}
	}
}
