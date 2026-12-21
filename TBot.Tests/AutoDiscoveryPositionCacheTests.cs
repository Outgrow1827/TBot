using System;
using System.IO;
using System.Threading.Tasks;
using Tbot.Workers;
using Xunit;

namespace TBot.Tests {
	// AutoDiscovery remembers, per system, when some position can be searched again, so a system that is cooling down is not read.
	public class AutoDiscoveryPositionCacheTests : IDisposable {
		private readonly string _folder = Path.Combine(Path.GetTempPath(), "tbot_discovery_" + Guid.NewGuid().ToString("N"));
		private static readonly DateTime Now = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);

		private string SettingsPath => Path.Combine(_folder, "instance_settings.json");

		public AutoDiscoveryPositionCacheTests() => Directory.CreateDirectory(_folder);

		public void Dispose() {
			Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
			try { Directory.Delete(_folder, true); } catch (IOException) { }
		}

		[Fact]
		public async Task ASystemNeverReadIsUnknown() {
			using var cache = await TBotDataCache.Load(SettingsPath, "t");
			Assert.Null(cache.GetSystemNextEligibleUtc(2, 177));
		}

		[Fact]
		public async Task TheSystemIsEligibleWhenTheEarliestPositionIs() {
			using var cache = await TBotDataCache.Load(SettingsPath, "t");
			cache.RecordDiscoveryPositions(2, 177, new[] { (1, 500_000L), (2, 90_000L), (3, 200_000L) }, Now);
			Assert.Equal(Now.AddSeconds(90_000), cache.GetSystemNextEligibleUtc(2, 177));
		}

		[Fact]
		public async Task APositionThatCanBeSentNowMakesTheSystemEligibleNow() {
			using var cache = await TBotDataCache.Load(SettingsPath, "t");
			cache.RecordDiscoveryPositions(2, 177, new[] { (1, 500_000L), (4, 0L) }, Now);
			Assert.Equal(Now, cache.GetSystemNextEligibleUtc(2, 177));
		}

		[Fact]
		public async Task ASystemWithNoDiscoverablePositionIsLookedAtAgainInADay() {
			using var cache = await TBotDataCache.Load(SettingsPath, "t");
			cache.RecordDiscoveryPositions(2, 178, Array.Empty<(int, long)>(), Now);
			Assert.Equal(Now.AddDays(1), cache.GetSystemNextEligibleUtc(2, 178));
		}

		[Fact]
		public async Task ReadingTheSystemAgainReplacesTheOldTimes() {
			using var cache = await TBotDataCache.Load(SettingsPath, "t");
			cache.RecordDiscoveryPositions(2, 177, new[] { (1, 500_000L) }, Now);
			cache.RecordDiscoveryPositions(2, 177, new[] { (1, 100L) }, Now.AddHours(1));
			Assert.Equal(Now.AddHours(1).AddSeconds(100), cache.GetSystemNextEligibleUtc(2, 177));
		}

		[Fact]
		public async Task TheTimesSurviveReopeningTheDatabase() {
			using (var cache = await TBotDataCache.Load(SettingsPath, "t")) {
				cache.RecordDiscoveryPositions(5, 201, new[] { (7, 3_600L) }, Now);
			}
			using var again = await TBotDataCache.Load(SettingsPath, "t");
			Assert.Equal(Now.AddHours(1), again.GetSystemNextEligibleUtc(5, 201));
		}
	}
}
