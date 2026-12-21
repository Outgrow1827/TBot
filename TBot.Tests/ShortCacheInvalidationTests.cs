using System.Threading.Tasks;
using TBot.Ogame.Infrastructure;
using Xunit;

namespace TBot.Tests {
	// A fleet sent while a read was in flight used to leave that older read cached as fresh for the whole TTL.
	public class ShortCacheInvalidationTests {
		[Fact]
		public async Task ReadStartedBeforeInvalidateIsNotKeptAsFresh() {
			var cache = new ShortCache<int>(System.TimeSpan.FromMinutes(5));
			var release = new TaskCompletionSource<int>();
			int fetches = 0;

			var inFlight = cache.Get(() => { fetches++; return release.Task; });
			cache.Invalidate();
			release.SetResult(1);
			await inFlight;

			var second = await cache.Get(() => { fetches++; return Task.FromResult(2); });

			Assert.Equal(2, fetches);
			Assert.Equal(2, second);
		}

		[Fact]
		public async Task UndisturbedReadIsStillServedFromTheCache() {
			var cache = new ShortCache<int>(System.TimeSpan.FromMinutes(5));
			int fetches = 0;

			await cache.Get(() => { fetches++; return Task.FromResult(1); });
			await cache.Get(() => { fetches++; return Task.FromResult(2); });

			Assert.Equal(1, fetches);
		}
	}
}
