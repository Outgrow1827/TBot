using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace TBot.Model {
	/// <summary>Reads a boolean setting that may have been typed by hand. Accepts a JSON boolean, true/false in any case with surrounding spaces, and 1/0. Anything else gives the fallback plus a reason, so the caller can log it instead of throwing.</summary>
	public static class SettingFlag {
		public static (bool Value, string Problem) Read(object raw, bool fallback) {
			if (raw is JToken token)
				raw = token.Type == JTokenType.Null ? null : token.ToObject<object>();
			if (raw == null)
				return (fallback, null);
			if (raw is bool flag)
				return (flag, null);
			string text = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
			if (bool.TryParse(text, out var parsed))
				return (parsed, null);
			if (text == "1")
				return (true, null);
			if (text == "0")
				return (false, null);
			return (fallback, $"\"{text}\" is not a boolean");
		}
	}
}
