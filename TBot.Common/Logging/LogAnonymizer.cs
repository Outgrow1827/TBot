using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.RegularExpressions;

namespace TBot.Common.Logging {
	/// <summary>Masks account data in the copy of the log that is meant to be shared. The main log is never passed through here.</summary>
	public static class LogAnonymizer {
		private static readonly ConcurrentDictionary<string, string> _terms = new(StringComparer.OrdinalIgnoreCase);

		private static readonly Regex Email = new(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
		private static readonly Regex BracketCoordinate = new(@"\[([PM]):\d{1,2}:\d{1,3}:(\d{1,2})\]", RegexOptions.Compiled);
		private static readonly Regex BareCoordinate = new(@"(?<![\d:])[1-9]:\d{1,3}:(\d{1,2})(?![\d:])", RegexOptions.Compiled);
		private static readonly Regex Ip = new(@"\b\d{1,3}(?:\.\d{1,3}){3}\b", RegexOptions.Compiled);
		private static readonly Regex TelegramToken = new(@"\b\d{8,10}:[A-Za-z0-9_\-]{30,}\b", RegexOptions.Compiled);
		private static readonly Regex LongSecret = new(@"\b[A-Za-z0-9_\-]{40,}\b", RegexOptions.Compiled);
		private static readonly Regex WindowsUserFolder = new(@"(?i)([A-Z]:\\Users\\)[^\\\s]+", RegexOptions.Compiled);

		/// <summary>Registers a name that must never appear (player, universe, planet, e-mail...). Very short terms are ignored, since they would mangle ordinary words.</summary>
		public static void Register(string term, string replacement) {
			if (string.IsNullOrWhiteSpace(term) || term.Length < 3)
				return;
			_terms[term.Trim()] = replacement;
		}

		public static void Clear() => _terms.Clear();

		public static string Anonymize(string text) {
			if (string.IsNullOrEmpty(text))
				return text;

			foreach (var term in _terms.Keys.OrderByDescending(t => t.Length))
				text = text.Replace(term, _terms[term], StringComparison.OrdinalIgnoreCase);

			text = Email.Replace(text, "[email]");
			text = TelegramToken.Replace(text, "[token]");
			text = BracketCoordinate.Replace(text, "[$1:x:x:$2]");
			text = BareCoordinate.Replace(text, "x:x:$1");
			text = Ip.Replace(text, "[ip]");
			text = LongSecret.Replace(text, "[token]");
			text = WindowsUserFolder.Replace(text, "$1user");
			return text;
		}
	}
}
