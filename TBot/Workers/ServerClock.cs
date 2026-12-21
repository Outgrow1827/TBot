using System;
using System.Threading;
using System.Threading.Tasks;

namespace Tbot.Workers {
	/// <summary>Server time from the local clock plus an offset read from the game, refreshed rarely, so asking the time doesn't hit the game on every call (and keeps working through daylight saving changes).</summary>
	public class ServerClock {
		private readonly TimeSpan _maxAge;
		private readonly Func<DateTime> _localNow;
		private readonly SemaphoreSlim _lock = new(1, 1);
		private TimeSpan _offset;
		private DateTime _offsetReadAt = DateTime.MinValue;

		public ServerClock(TimeSpan maxAge, Func<DateTime> localNow = null) {
			_maxAge = maxAge;
			_localNow = localNow ?? (() => DateTime.Now);
		}

		/// <param name="fetchServerTime">Reads the server time from the game, already converted to local time.</param>
		public async Task<DateTime> Now(Func<Task<DateTime>> fetchServerTime) {
			var local = _localNow();
			await _lock.WaitAsync();
			try {
				if (local - _offsetReadAt >= _maxAge || local < _offsetReadAt) {
					var server = await fetchServerTime();
					_offset = server - local;
					_offsetReadAt = local;
				}
				return local + _offset;
			} finally {
				_lock.Release();
			}
		}
	}
}
