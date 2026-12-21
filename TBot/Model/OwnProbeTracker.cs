using System.Collections.Generic;
using System.Linq;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	/// <summary>Remembers the espionage fleets AutoFarm itself launched, so it waits only for those and never for the user's, the Defender's or another worker's probes.</summary>
	public class OwnProbeTracker {
		private readonly HashSet<int> _ids = new();
		private readonly object _lock = new();

		public void Register(int fleetId) {
			if (fleetId <= 0)
				return;
			lock (_lock)
				_ids.Add(fleetId);
		}

		public bool Owns(int fleetId) {
			lock (_lock)
				return _ids.Contains(fleetId);
		}

		/// <summary>Seconds until the last own probe still in flight is back; null when none is.</summary>
		public int? SecondsUntilAllReturned(IEnumerable<Fleet> fleets) {
			lock (_lock) {
				var present = fleets.Where(f => _ids.Contains(f.ID)).ToList();
				// A fleet that is gone has already returned, so it no longer needs remembering.
				_ids.IntersectWith(present.Select(f => f.ID));
				return present.Count == 0 ? null : present.Max(f => f.BackIn ?? 0);
			}
		}
	}
}
