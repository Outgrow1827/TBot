using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TBot.Model {
	/// <summary>Hostile fleets the user already muted. A mute holds until that fleet lands or returns, i.e. disappears from the attack list.</summary>
	public class AlarmSilencer {
		private readonly HashSet<int> _silenced = new();
		private readonly object _lock = new();

		public void Prune(IEnumerable<int> currentFleetIds) {
			var current = currentFleetIds.ToHashSet();
			lock (_lock)
				_silenced.RemoveWhere(id => !current.Contains(id));
		}

		public void SilenceAll(IEnumerable<int> fleetIds) {
			lock (_lock)
				foreach (var id in fleetIds)
					_silenced.Add(id);
		}

		/// <summary>True when at least one incoming fleet has not been muted yet, so a new attack always sounds.</summary>
		public bool ShouldPlay(IEnumerable<int> currentFleetIds) {
			lock (_lock)
				return currentFleetIds.Any(id => !_silenced.Contains(id));
		}
	}

	/// <summary>Repeats the sound until it is muted or MaxSeconds runs out (0 = no limit). Returns true when it was muted.</summary>
	public static class AlarmLoop {
		public static async Task<bool> Run(
			Func<CancellationToken, Task> playOnce,
			Func<Task<bool>> silenceRequested,
			int maxSeconds,
			TimeSpan pollInterval,
			CancellationToken ct = default) {
			var started = DateTime.UtcNow;
			bool TimedOut() => maxSeconds > 0 && DateTime.UtcNow - started >= TimeSpan.FromSeconds(maxSeconds);

			while (!ct.IsCancellationRequested && !TimedOut()) {
				using var playCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				var playing = playOnce(playCts.Token);
				while (!playing.IsCompleted) {
					await Task.WhenAny(playing, Task.Delay(pollInterval, ct));
					if (silenceRequested != null && await silenceRequested()) {
						playCts.Cancel();
						try { await playing; } catch (OperationCanceledException) { }
						return true;
					}
					if (TimedOut()) {
						playCts.Cancel();
						try { await playing; } catch (OperationCanceledException) { }
						return false;
					}
				}
			}
			return false;
		}
	}
}
