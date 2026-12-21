using System;
using Microsoft.Extensions.Logging;
using Serilog.Events;
using Tbot.Includes;
using TBot.Common.Logging;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;
using Tbot.Workers;

namespace TBot.Tests {
	// Tests for the features restored on 2026-10-30 (Anti-Bashing, blacklists, shared state, successful targets, Telegram silence).
	public class RestoredFeaturesTests {
		[Fact]
		public async System.Threading.Tasks.Task AntiBashingBlocksOnlyAFarmedPlayerWhoRetaliated() {
			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tbot-pdb-" + Guid.NewGuid());
			System.IO.Directory.CreateDirectory(dir);
			string settings = System.IO.Path.Combine(dir, "instance_settings.json");
			var db = await Tbot.Workers.PlayersDatabase.Load(settings, "a");
			Assert.Same(db, await Tbot.Workers.PlayersDatabase.Load(settings, "a"));

			db.RecordFarmed(7, "Farmed", "[1:2:3]");
			db.RecordSighting(8, "Seen", "[1:2:4]");
			Assert.False(db.IsBlacklisted(7, "Farmed"));
			Assert.True(db.RecordRetaliation(7, "Farmed"));
			Assert.False(db.RecordRetaliation(7, "Farmed"));
			Assert.True(db.IsBlacklisted(7, "Farmed"));
			Assert.False(db.IsBlacklisted(8, "Seen"));
			Assert.Equal(1, db.Get(7, "Farmed").TimesFarmedByUs);
			System.IO.Directory.Delete(dir, true);
		}

		[Fact]
		public async System.Threading.Tasks.Task ExpiredBlacklistEntriesAreDroppedAndActiveOnesKept() {
			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tbot-fc-" + Guid.NewGuid());
			System.IO.Directory.CreateDirectory(dir);
			var cache = await Tbot.Workers.FarmTargetCache.Load(System.IO.Path.Combine(dir, "instance_settings.json"), "a");
			var expired = new Coordinate(1, 2, 3, Celestials.Planet);
			var active = new Coordinate(1, 2, 4, Celestials.Planet);
			cache.Blacklist(expired, DateTime.UtcNow.AddHours(-1));
			cache.Blacklist(active, DateTime.UtcNow.AddHours(1));
			Assert.False(cache.IsBlacklisted(expired, out _));
			Assert.True(cache.IsBlacklisted(active, out _));
			cache.BlacklistPlayer("Old", DateTime.UtcNow.AddHours(-1), 5);
			cache.BlacklistPlayer("New", DateTime.UtcNow.AddHours(1), 6);
			Assert.False(cache.IsPlayerBlacklisted("Old", out _, 5));
			Assert.True(cache.IsPlayerBlacklisted("New", out _, 6));
			await cache.RecordAttack(active, "New", 100, 100, 100, DateTime.UtcNow);
			await cache.RecordAttack(active, "New", 300, 300, 300, DateTime.UtcNow);
			Assert.Equal(2, cache.GetPlayerAttackCount("New"));
			Assert.Equal(600d, cache.GetAveragePlayerLoot("New"));
			Assert.Equal(2, cache.GetAttackCount(active));
			Assert.Equal(600d, cache.GetAverageLoot(active));
			cache.Dispose();
			try { System.IO.Directory.Delete(dir, true); } catch { }
		}

		[Fact]
		public void TelegramSilenceIsConsumedOncePerInstance() {
			TelegramAlarmSilence.Request("a");
			Assert.False(TelegramAlarmSilence.Consume("b"));
			Assert.True(TelegramAlarmSilence.Consume("a"));
			Assert.False(TelegramAlarmSilence.Consume("a"));
		}

		[Fact]
		public void SharedBlacklistIsOneInstanceAndManualRemovalsPersist() {
			string name = $"autofarm_blacklist_test_{Guid.NewGuid():N}.json";
			var a = AutoFarmBlacklist.Shared(name);
			var b = AutoFarmBlacklist.Shared(name);
			Assert.Same(a, b);

			var coordinate = new Coordinate(1, 2, 3, Celestials.Planet);
			a.AddPlayer("Bob", BlacklistReason.LowResources, 5);
			a.AddTarget(coordinate, BlacklistReason.HasDefense, 5);
			Assert.Single(b.GetAllBlacklistedPlayers());
			Assert.Single(b.GetAllBlacklistedTargets());

			b.RemovePlayer("bob");
			b.RemoveTarget(coordinate);
			Assert.Empty(a.GetAllBlacklistedPlayers());
			Assert.Empty(a.GetAllBlacklistedTargets());
			// A fresh load from the file sees the removals too.
			Assert.Empty(new AutoFarmBlacklist(name).GetAllBlacklistedPlayers());
			try { System.IO.File.Delete(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", name)); } catch { }
		}

		[Fact]
		public void SuccessfulTargetsKeepRealLootAndRankTheBestFirst() {
			string name = $"autofarm_successful_test_{Guid.NewGuid():N}.json";
			var store = AutoFarmSuccessfulTargets.Shared(name);
			Assert.Same(store, AutoFarmSuccessfulTargets.Shared(name));
			store.RecordAttack(new Coordinate(1, 1, 1, Celestials.Planet), new Resources(100, 0, 0));
			store.RecordAttack(new Coordinate(1, 1, 2, Celestials.Planet), new Resources(500, 500, 0));
			store.RecordAttack(new Coordinate(1, 1, 1, Celestials.Planet), new Resources(100, 0, 0));
			var top = store.GetTopTargets(2);
			Assert.Equal("1:1:2", top[0].Coordinate);
			Assert.Equal(2, top[1].TimesAttacked);
			Assert.Equal(1200, store.GetTotalLootCollected());
			store.ForceSave();
			try { System.IO.File.Delete(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", name)); } catch { }
		}

		[Fact]
		public void SharedClaimsAreExclusivePerAccountAndSurviveReload() {
			string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"shared_farm_test_{Guid.NewGuid():N}.json");
			var coordinate = new Coordinate(1, 2, 3, Celestials.Planet);
			Assert.True(SharedFarmState.TryClaimAttackAtomic(path, coordinate, "A", DateTime.UtcNow.AddMinutes(10)));
			Assert.False(SharedFarmState.TryClaimAttackAtomic(path, coordinate, "B", DateTime.UtcNow.AddMinutes(10)));
			// The owner extends its own claim to the return of the fleet.
			Assert.True(SharedFarmState.TryClaimAttackAtomic(path, coordinate, "A", DateTime.UtcNow.AddHours(1)));
			SharedFarmState.MarkAttackSentAtomic(path, coordinate, "A");
			Assert.False(SharedFarmState.TryClaimAttackAtomic(path, new Coordinate(1, 2, 3, Celestials.Planet), "B", DateTime.UtcNow.AddMinutes(10)));
			// Another coordinate is free for the other account.
			Assert.True(SharedFarmState.TryClaimAttackAtomic(path, new Coordinate(1, 2, 4, Celestials.Planet), "B", DateTime.UtcNow.AddMinutes(10)));
			try { System.IO.File.Delete(path); } catch { }
		}
	}
}
