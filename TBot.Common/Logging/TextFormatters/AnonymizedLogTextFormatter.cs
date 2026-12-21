using System.IO;
using Serilog.Events;
using Serilog.Formatting;

namespace TBot.Common.Logging.TextFormatters {
	/// <summary>Plain-text line for the shareable debug log, with the account data masked.</summary>
	public class AnonymizedLogTextFormatter : ITextFormatter {
		public void Format(LogEvent logEvent, TextWriter output) {
			var line = $"{logEvent.Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{logEvent.Level.ToString().Substring(0, 3).ToUpperInvariant()}] {logEvent.RenderMessage()}";
			if (logEvent.Exception != null)
				line += output.NewLine + logEvent.Exception;
			output.Write(LogAnonymizer.Anonymize(line));
			output.Write(output.NewLine);
		}
	}
}
