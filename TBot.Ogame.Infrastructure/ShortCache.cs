using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace TBot.Ogame.Infrastructure {
	/// <summary>Keeps a fetched value for a few seconds so workers asking at the same moment share one request to the game.</summary>
	public class ShortCache<T> {
		private readonly TimeSpan _ttl;
		private readonly Func<DateTime> _now;
		private readonly SemaphoreSlim _lock = new(1, 1);
		private T _value;
		private DateTime _fetchedAt = DateTime.MinValue;
		private long _hits;
		private long _version;

		public ShortCache(TimeSpan ttl, Func<DateTime> now = null) {
			_ttl = ttl;
			_now = now ?? (() => DateTime.UtcNow);
		}

		public long Hits => Interlocked.Read(ref _hits);

		/// <summary>Called after anything that changes the data (a fleet sent or recalled), so the next read is fresh.</summary>
		// The version also marks a read already in flight as stale: it was started before the change, so its result must not be kept as fresh.
		public void Invalidate() {
			Interlocked.Increment(ref _version);
			_fetchedAt = DateTime.MinValue;
		}

		public async Task<T> Get(Func<Task<T>> fetch) {
			await _lock.WaitAsync();
			try {
				if (_now() - _fetchedAt < _ttl) {
					Interlocked.Increment(ref _hits);
					return _value;
				}
				long versionAtStart = Interlocked.Read(ref _version);
				_value = await fetch();
				if (Interlocked.Read(ref _version) == versionAtStart)
					_fetchedAt = _now();
				return _value;
			} finally {
				_lock.Release();
			}
		}
	}

	/// <summary>One short cache per key (here: per celestial).</summary>
	public class ShortCacheByKey<TKey, T> where TKey : notnull {
		private readonly ConcurrentDictionary<TKey, ShortCache<T>> _caches = new();
		private readonly TimeSpan _ttl;

		public ShortCacheByKey(TimeSpan ttl) {
			_ttl = ttl;
		}

		public long Hits {
			get { long total = 0; foreach (var c in _caches.Values) total += c.Hits; return total; }
		}

		public Task<T> Get(TKey key, Func<Task<T>> fetch) =>
			_caches.GetOrAdd(key, _ => new ShortCache<T>(_ttl)).Get(fetch);
	}
}
