using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace TBot.WebUI.Services {
	/// <summary>Protects the Settings page: only the configured files can be opened, and secrets are never sent to the browser.</summary>
	public static class SettingsGuard {
		public const string Placeholder = "********";
		private static readonly HashSet<string> SecretKeys = new(StringComparer.OrdinalIgnoreCase) {
			"Password", "API", "CaptchaAPIKey", "Token", "BotToken", "ApiKey", "WebhookUrl", "Secret", "ChatId"
		};

		/// <summary>Only a name listed in the settings can be read or written, which also rules out paths such as ..\..\file.</summary>
		public static bool IsAllowedFile(string fileName, IEnumerable<string> allowedFiles) =>
			!string.IsNullOrWhiteSpace(fileName) && allowedFiles.Any(f => string.Equals(f, fileName, StringComparison.OrdinalIgnoreCase));

		public static void MaskSecrets(JToken token) {
			foreach (var property in Properties(token))
				if (SecretKeys.Contains(property.Name) && IsFilledSecret(property.Value))
					property.Value = Placeholder;
		}

		// A numeric ChatId is a secret too; zero is the unset default and stays visible.
		private static bool IsFilledSecret(JToken value) =>
			(value.Type == JTokenType.String && !string.IsNullOrEmpty((string) value))
			|| (value.Type == JTokenType.Integer && (long) value != 0);

		/// <summary>A secret still showing the placeholder was not edited, so the stored value is kept.</summary>
		public static void RestoreSecrets(JToken edited, JToken original) {
			if (edited == null || original == null)
				return;
			if (edited is JObject editedObject && original is JObject originalObject) {
				foreach (var property in editedObject.Properties().ToList()) {
					if (SecretKeys.Contains(property.Name) && property.Value.Type == JTokenType.String && (string) property.Value == Placeholder) {
						var stored = originalObject[property.Name];
						if (stored != null)
							property.Value = stored.DeepClone();
					} else if (originalObject[property.Name] is JToken child) {
						RestoreSecrets(property.Value, child);
					}
				}
			} else if (edited is JArray editedArray && original is JArray originalArray) {
				for (int i = 0; i < Math.Min(editedArray.Count, originalArray.Count); i++)
					RestoreSecrets(editedArray[i], originalArray[i]);
			}
		}

		private static IEnumerable<JProperty> Properties(JToken token) =>
			(token is JContainer container ? container.Descendants() : Enumerable.Empty<JToken>()).OfType<JProperty>().ToList();
	}
}
