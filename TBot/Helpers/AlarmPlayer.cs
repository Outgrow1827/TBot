using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Tbot.Helpers {
	/// <summary>Plays the alarm sound on the local machine with whatever player the system already has, so no extra files or libraries ship with TBot.</summary>
	public static class AlarmPlayer {
		/// <summary>Empty = the console beep. Relative paths are resolved against the folder of TBot.exe.</summary>
		public static string ResolvePath(string soundFile) {
			if (string.IsNullOrWhiteSpace(soundFile))
				return null;
			return Path.IsPathRooted(soundFile) ? soundFile : Path.Combine(AppContext.BaseDirectory, soundFile);
		}

		/// <summary>Executable and arguments for the current platform; null when no player is known.</summary>
		public static (string File, string Arguments)? BuildCommand(string path, bool windows, bool mac, Func<string, bool> toolExists) {
			var quoted = "\"" + path.Replace("\"", "") + "\"";
			if (windows) {
				var uri = new Uri(path).AbsoluteUri.Replace("'", "''");
				var script = "Add-Type -AssemblyName presentationCore; $p = New-Object System.Windows.Media.MediaPlayer; $p.Open([uri]'" + uri + "'); " +
					"$p.Play(); $n = 0; while (-not $p.NaturalDuration.HasTimeSpan -and $n -lt 50) { Start-Sleep -Milliseconds 100; $n++ }; " +
					"if ($p.NaturalDuration.HasTimeSpan) { Start-Sleep -Milliseconds ([int]$p.NaturalDuration.TimeSpan.TotalMilliseconds + 300) }";
				return ("powershell", "-NoProfile -NonInteractive -Command \"" + script.Replace("\"", "\\\"") + "\"");
			}
			if (mac)
				return ("afplay", quoted);
			if (toolExists("mpg123"))
				return ("mpg123", "-q " + quoted);
			if (toolExists("ffplay"))
				return ("ffplay", "-nodisp -autoexit -loglevel quiet " + quoted);
			return null;
		}

		/// <summary>Plays the file once. Returns false when it could not be played at all, so the caller can fall back to the beep.</summary>
		public static async Task<bool> PlayFileOnce(string path, CancellationToken ct) {
			var command = BuildCommand(path, RuntimeInformation.IsOSPlatform(OSPlatform.Windows), RuntimeInformation.IsOSPlatform(OSPlatform.OSX), ToolExists);
			if (command == null)
				return false;
			try {
				using var process = Process.Start(new ProcessStartInfo(command.Value.File, command.Value.Arguments) {
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				});
				if (process == null)
					return false;
				using var registration = ct.Register(() => { try { process.Kill(true); } catch { } });
				await process.WaitForExitAsync(CancellationToken.None);
				return ct.IsCancellationRequested || process.ExitCode == 0;
			} catch {
				return false;
			}
		}

		public static async Task BeepOnce(CancellationToken ct) {
			try {
				for (int i = 0; i < 3 && !ct.IsCancellationRequested; i++) {
					Console.Beep();
					await Task.Delay(1000, ct);
				}
			} catch (OperationCanceledException) { }
		}

		private static bool ToolExists(string tool) {
			try {
				using var process = Process.Start(new ProcessStartInfo("which", tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
				process?.WaitForExit(2000);
				return process?.ExitCode == 0;
			} catch {
				return false;
			}
		}
	}
}
