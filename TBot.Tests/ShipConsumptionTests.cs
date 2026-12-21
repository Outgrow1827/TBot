using System;
using Microsoft.Extensions.Logging;
using Serilog.Events;
using Tbot.Includes;
using TBot.Common.Logging;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	public class ShipConsumptionTests {
		private class NoOpLogger : ILoggerService<CalculationService> {
			public void WriteLog(LogLevel level, LogSender source, string message) { }
			public void ConfigureLogging(string logPath) { }
			public void AddTelegramLogger(string botToken, string chatId) { }
			public void RemoveTelegramLogger() { }
			public bool IsTelegramLoggerEnabled() => false;
			public void SetTelegramLoggerLogLevel(LogEventLevel logLevel) { }
			public LogEventLevel GetTelegramLoggerLevel() => LogEventLevel.Information;
		}

		private static readonly CalculationService Calc = new(new NoOpLogger(), ogameService: null);

		[Fact]
		public void ShipCapacityMatchesExactDecimalMathForEveryHyperspaceAndLifeformBonus() {
			var server = new ServerData { CargoHyperspaceTechMultiplier = 5 };
			for (var hyperspace = 0; hyperspace <= 40; hyperspace++) {
				for (var lifeformPercent = 0; lifeformPercent <= 99; lifeformPercent++) {
					var expected = (int) Math.Floor(25000m + 25000m * (hyperspace * 5m / 100 + lifeformPercent / 100m));
					Assert.Equal(expected, Calc.CalcShipCapacity(Buildables.LargeCargo, hyperspace, server, lifeformPercent / 100f));
				}
			}
		}

		[Fact]
		public async System.Threading.Tasks.Task SettingsCanBeReadWhileAnEditorHoldsTheFileOpen() {
			var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"settings-{Guid.NewGuid():N}.json");
			try {
				await System.IO.File.WriteAllTextAsync(path, "{\"a\":1}");
				using var editor = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite, System.IO.FileShare.Read);

				Assert.Equal("{\"a\":1}", await Tbot.Common.Settings.SettingsService.GetSettingsFileContents(path));
			} finally {
				System.IO.File.Delete(path);
			}
		}

		[Fact]
		public async System.Threading.Tasks.Task AbandonFailureMarkIsPermanentAndPerPlanet() {
			var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"abandon-{Guid.NewGuid():N}");
			System.IO.Directory.CreateDirectory(dir);
			var settingsPath = System.IO.Path.Combine(dir, "instance_settings.json");
			try {
				var planet = new TBot.Ogame.Infrastructure.Models.Planet { ID = 77, Coordinate = new TBot.Ogame.Infrastructure.Models.Coordinate { Galaxy = 1, System = 2, Position = 3, Type = Celestials.Planet } };
				using (var store = await Tbot.Workers.AbandonFailureStore.Load(settingsPath, "t")) {
					Assert.False(await store.IsMarked(77));
					await store.Mark(planet, "refused");
					await store.Mark(planet, "refused again");
					Assert.True(await store.IsMarked(77));
					Assert.False(await store.IsMarked(78));
				}
				using var reopened = await Tbot.Workers.AbandonFailureStore.Load(settingsPath, "t");
				Assert.True(await reopened.IsMarked(77));
			} finally {
				Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
				System.IO.Directory.Delete(dir, true);
			}
		}

		[Fact]
		public async System.Threading.Tasks.Task ServerClockReadsTheGameOnlyWhenTheOffsetIsOld() {
			var local = new DateTime(2026, 10, 29, 12, 0, 0);
			var reads = 0;
			var clock = new Tbot.Workers.ServerClock(TimeSpan.FromHours(1), () => local);
			System.Threading.Tasks.Task<DateTime> Fetch() { reads++; return System.Threading.Tasks.Task.FromResult(local.AddHours(-1)); }

			Assert.Equal(local.AddHours(-1), await clock.Now(Fetch));
			local = local.AddMinutes(30);
			Assert.Equal(local.AddHours(-1), await clock.Now(Fetch));
			Assert.Equal(1, reads);

			local = local.AddMinutes(31);
			await clock.Now(Fetch);
			Assert.Equal(2, reads);
		}

		[Fact]
		public void LogAnonymizerMasksAccountDataAndKeepsOrdinaryText() {
			TBot.Common.Logging.LogAnonymizer.Clear();
			TBot.Common.Logging.LogAnonymizer.Register("Lord Serpentis", "[player]");
			TBot.Common.Logging.LogAnonymizer.Register("Singularity", "[universe]");
			var line = "Lord Serpentis@Singularity: Colony [P:8:201:6] fleet to 2:201:9 mail me@x.com ip 10.20.30.40 " +
				"token 123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw12 in C:\\Users\\Raphael\\TBot at 12:30:45";

			var result = TBot.Common.Logging.LogAnonymizer.Anonymize(line);

			Assert.DoesNotContain("Serpentis", result);
			Assert.DoesNotContain("Singularity", result);
			Assert.DoesNotContain("201", result);
			Assert.DoesNotContain("me@x.com", result);
			Assert.DoesNotContain("10.20.30.40", result);
			Assert.DoesNotContain("AAHdq", result);
			Assert.DoesNotContain("Raphael", result);
			Assert.Contains("[P:x:x:6]", result);
			Assert.Contains("x:x:9", result);
			Assert.Contains("at 12:30:45", result);
			TBot.Common.Logging.LogAnonymizer.Clear();
		}

		[Fact]
		public void DebugLogLineIsMasked() {
			TBot.Common.Logging.LogAnonymizer.Clear();
			TBot.Common.Logging.LogAnonymizer.Register("Lord Serpentis", "[player]");
			var logEvent = new Serilog.Events.LogEvent(DateTimeOffset.Now, Serilog.Events.LogEventLevel.Warning, null,
				new Serilog.Parsing.MessageTemplateParser().Parse("Lord Serpentis failed at [P:1:2:3]"), new Serilog.Events.LogEventProperty[0]);
			var writer = new System.IO.StringWriter();

			new TBot.Common.Logging.TextFormatters.AnonymizedLogTextFormatter().Format(logEvent, writer);

			Assert.Contains("[WAR] [player] failed at [P:x:x:3]", writer.ToString());
			Assert.DoesNotContain("Serpentis", writer.ToString());
			TBot.Common.Logging.LogAnonymizer.Clear();
		}

		[Fact]
		public void AlarmSilencerMutesPerFleetUntilItDisappearsAndNewAttacksStillSound() {
			var silencer = new TBot.Model.AlarmSilencer();
			Assert.True(silencer.ShouldPlay(new[] { 1, 2 }));

			silencer.SilenceAll(new[] { 1, 2 });
			Assert.False(silencer.ShouldPlay(new[] { 1, 2 }));
			Assert.True(silencer.ShouldPlay(new[] { 1, 2, 3 }));

			silencer.Prune(new[] { 2 });
			Assert.False(silencer.ShouldPlay(new[] { 2 }));
			Assert.True(silencer.ShouldPlay(new[] { 1 }));
		}

		[Fact]
		public async System.Threading.Tasks.Task AlarmLoopStopsWhenMutedAndWhenTimeRunsOut() {
			var plays = 0;
			System.Threading.Tasks.Task Play(System.Threading.CancellationToken t) { plays++; return System.Threading.Tasks.Task.Delay(30, t); }

			var calls = 0;
			var muted = await TBot.Model.AlarmLoop.Run(Play, () => System.Threading.Tasks.Task.FromResult(++calls >= 3), 0, TimeSpan.FromMilliseconds(10));
			Assert.True(muted);

			plays = 0;
			var started = DateTime.UtcNow;
			var mutedAfterTimeout = await TBot.Model.AlarmLoop.Run(Play, () => System.Threading.Tasks.Task.FromResult(false), 1, TimeSpan.FromMilliseconds(10));
			Assert.False(mutedAfterTimeout);
			Assert.True(plays > 1);
			Assert.InRange((DateTime.UtcNow - started).TotalSeconds, 0.9, 3);
		}

		[Fact]
		public void AlarmPlayerPicksTheSystemPlayer() {
			var path = System.IO.Path.GetFullPath("Alarm.mp3");
			Assert.Equal("afplay", Tbot.Helpers.AlarmPlayer.BuildCommand(path, false, true, _ => false)?.File);
			Assert.Equal("mpg123", Tbot.Helpers.AlarmPlayer.BuildCommand(path, false, false, t => t == "mpg123")?.File);
			Assert.Equal("ffplay", Tbot.Helpers.AlarmPlayer.BuildCommand(path, false, false, t => t == "ffplay")?.File);
			Assert.Null(Tbot.Helpers.AlarmPlayer.BuildCommand(path, false, false, _ => false));
			Assert.Equal("powershell", Tbot.Helpers.AlarmPlayer.BuildCommand(path, true, false, _ => false)?.File);
			Assert.Null(Tbot.Helpers.AlarmPlayer.ResolvePath(""));
			Assert.Equal(System.IO.Path.Combine(AppContext.BaseDirectory, "Alarm.mp3"), Tbot.Helpers.AlarmPlayer.ResolvePath("Alarm.mp3"));
		}

		[Fact]
		public async System.Threading.Tasks.Task ShortCacheSharesOneFetchUntilItExpiresOrIsInvalidated() {
			var now = new DateTime(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);
			var cache = new TBot.Ogame.Infrastructure.ShortCache<int>(TimeSpan.FromSeconds(4), () => now);
			var fetches = 0;
			System.Threading.Tasks.Task<int> Fetch() => System.Threading.Tasks.Task.FromResult(++fetches);

			Assert.Equal(1, await cache.Get(Fetch));
			now = now.AddSeconds(3);
			Assert.Equal(1, await cache.Get(Fetch));
			Assert.Equal(1, cache.Hits);

			cache.Invalidate();
			Assert.Equal(2, await cache.Get(Fetch));

			now = now.AddSeconds(5);
			Assert.Equal(3, await cache.Get(Fetch));
		}

		[Fact]
		public void SettingsGuardAllowsOnlyListedFilesAndHidesSecrets() {
			var allowed = new[] { "instance_settings.json", "profiles/a.json" };
			Assert.True(TBot.WebUI.Services.SettingsGuard.IsAllowedFile("INSTANCE_SETTINGS.json", allowed));
			Assert.False(TBot.WebUI.Services.SettingsGuard.IsAllowedFile("..\\..\\secret.txt", allowed));
			Assert.False(TBot.WebUI.Services.SettingsGuard.IsAllowedFile("", allowed));

			var original = Newtonsoft.Json.Linq.JToken.Parse("{\"Credentials\":{\"Email\":\"a@b.com\",\"Password\":\"pw\"},\"Telegram\":{\"API\":\"tok\",\"ChatId\":\"1\"},\"List\":[{\"Password\":\"x\"}],\"Empty\":{\"Password\":\"\"}}");
			var shown = original.DeepClone();
			TBot.WebUI.Services.SettingsGuard.MaskSecrets(shown);
			Assert.DoesNotContain("pw", shown.ToString());
			Assert.DoesNotContain("tok", shown.ToString());
			Assert.Contains("a@b.com", shown.ToString());
			Assert.DoesNotContain("\"ChatId\": \"1\"", shown.ToString());

			shown["Credentials"]["Email"] = "new@b.com";
			TBot.WebUI.Services.SettingsGuard.RestoreSecrets(shown, original);
			Assert.Equal("new@b.com", (string) shown["Credentials"]["Email"]);
			Assert.Equal("pw", (string) shown["Credentials"]["Password"]);
			Assert.Equal("tok", (string) shown["Telegram"]["API"]);
			Assert.Equal("1", (string) shown["Telegram"]["ChatId"]);
			Assert.Equal("x", (string) shown["List"][0]["Password"]);
			Assert.Equal("", (string) shown["Empty"]["Password"]);
		}

		[Fact]
		public void ManualModeRetriesAfterTheTimeoutWithASpread() {
			var delay = TBot.Model.ManualModePause.RetryDelay(TimeSpan.FromSeconds(30), new Random(1));
			Assert.InRange(delay.TotalSeconds, 30, 90);
		}

		[Fact]
		public void LoginPauseStartsAfterTheConfiguredFailuresDoublesAndResetsOnSuccess() {
			var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"loginpause-{Guid.NewGuid():N}", "p.db");
			try {
				var settings = new TBot.Model.LoginPauseSettings();
				var now = new DateTime(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);
				var tracker = TBot.Model.LoginPauseTracker.Load(path);

				Assert.Null(tracker.RecordFailure(now, settings));
				Assert.Equal(now.AddMinutes(15), tracker.RecordFailure(now, settings));
				Assert.Equal(now.AddMinutes(30), tracker.RecordFailure(now, settings));
				Assert.Equal(now.AddMinutes(45), tracker.RecordFailure(now, settings));
				Assert.Equal(now.AddMinutes(60), tracker.RecordFailure(now, settings));
				Assert.Equal(now.AddMinutes(90), tracker.RecordFailure(now, settings));
				Assert.Equal(now.AddMinutes(120), tracker.RecordFailure(now, settings));
				Assert.Equal(now.AddMinutes(120), tracker.RecordFailure(now, settings));
				Assert.True(tracker.IsPaused(now.AddMinutes(10), out _));
				Assert.False(tracker.IsPaused(now.AddMinutes(121), out _));

				var reloaded = TBot.Model.LoginPauseTracker.Load(path);
				Assert.Equal(8, reloaded.Failures);

				Assert.True(reloaded.ShouldNotify(now));
				Assert.False(reloaded.ShouldNotify(now.AddMinutes(10)));
				Assert.True(reloaded.ShouldNotify(now.AddMinutes(31)));

				reloaded.RecordSuccess();
				Assert.Equal(0, reloaded.Failures);
				Assert.False(reloaded.IsPaused(now, out _));

				var off = new TBot.Model.LoginPauseSettings { Active = false };
				Assert.Null(reloaded.RecordFailure(now, off));
				Assert.Null(reloaded.RecordFailure(now, off));
			} finally {
				Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
				var dir = System.IO.Path.GetDirectoryName(path);
				if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
			}
		}

		[Fact]
		public void FleetSaveRecheckCancelsOnlyWhenTheAttackIsReallyGone() {
			var original = new TBot.Ogame.Infrastructure.Models.AttackerFleet { ID = 7, ArriveIn = 300 };
			var postponed = new System.Collections.Generic.List<TBot.Ogame.Infrastructure.Models.AttackerFleet> { new() { ID = 7, ArriveIn = 900 } };
			var other = new System.Collections.Generic.List<TBot.Ogame.Infrastructure.Models.AttackerFleet> { new() { ID = 8, ArriveIn = 100 } };
			var empty = new System.Collections.Generic.List<TBot.Ogame.Infrastructure.Models.AttackerFleet>();

			Assert.Equal((false, 900), TBot.Model.FleetSaveRecheck.Resolve(original, postponed, false, true));
			Assert.Equal((true, 300), TBot.Model.FleetSaveRecheck.Resolve(original, empty, false, false));
			Assert.Equal((false, 300), TBot.Model.FleetSaveRecheck.Resolve(original, other, false, true));
			Assert.Equal((false, 300), TBot.Model.FleetSaveRecheck.Resolve(original, null, true, false));
			Assert.Equal((false, 300), TBot.Model.FleetSaveRecheck.Resolve(original, empty, true, false));
		}

		[Fact]
		public void FleetSaveTimingConstantsStayInTheirRanges() {
			var random = new Random(3);
			for (var i = 0; i < 500; i++) {
				Assert.InRange(TBot.Model.FleetSaveRecheck.SafetyMarginSeconds(random), 120, 240);
				Assert.InRange(TBot.Model.FleetSaveRecheck.ScheduledCheckLeadSeconds(random), 120, 240);
			}
			Assert.False(TBot.Model.FleetSaveRecheck.ShouldRecheck(90));
			Assert.True(TBot.Model.FleetSaveRecheck.ShouldRecheck(91));
			// a delayed fleetsave is always re-checked before the margin runs out
			Assert.False(TBot.Model.FleetSaveRecheck.CanWaitForNextCheck(220, 60, 180));
			Assert.True(TBot.Model.FleetSaveRecheck.CanWaitForNextCheck(300, 60, 180));
		}

		[Fact]
		public void FleetSaveCanWaitOnlyBeyondTheNextCheckPlusTheMargin() {
			Assert.True(TBot.Model.FleetSaveRecheck.CanWaitForNextCheck(1000, 600, 120));
			Assert.False(TBot.Model.FleetSaveRecheck.CanWaitForNextCheck(700, 600, 120));
			Assert.True(TBot.Model.FleetSaveRecheck.CanWaitForNextCheck(700, 600, 0));
		}

		[Fact]
		public void SecondaryShipsFollowTheRatioShareTheStockAndRespectTheMinimum() {
			// 100 primary at ratio 2 allows 200; the stock of 90 shared by 3 fleets gives 30 each
			Assert.Equal(30, TBot.Model.ExpeditionSecondaryPlanner.Plan(90, 0, 3, 100, 2m, 0));
			// the ratio caps it when the stock is plentiful
			Assert.Equal(200, TBot.Model.ExpeditionSecondaryPlanner.Plan(10000, 0, 1, 100, 2m, 0));
			// ships already in the fleet are not counted twice
			Assert.Equal(40, TBot.Model.ExpeditionSecondaryPlanner.Plan(100, 60, 1, 100, 2m, 0));
			// the minimum rejects a small share
			Assert.Null(TBot.Model.ExpeditionSecondaryPlanner.Plan(10, 0, 1, 100, 2m, 20));
			Assert.Equal(0, TBot.Model.ExpeditionSecondaryPlanner.Plan(0, 0, 1, 100, 2m, 0));
			Assert.Equal(long.MaxValue, TBot.Model.ExpeditionSecondaryPlanner.Plan(long.MaxValue, 0, 1, 1000, 1e20m, 0));
			Assert.Throws<ArgumentException>(() => TBot.Model.ExpeditionSecondaryPlanner.Plan(1, 0, 1, 1, -1m, 0));
		}

		[Fact]
		public void OwnProbeTrackerWaitsOnlyForFleetsItLaunched() {
			var tracker = new TBot.Model.OwnProbeTracker();
			tracker.Register(10);
			tracker.Register(11);
			tracker.Register(0);
			var fleets = new System.Collections.Generic.List<TBot.Ogame.Infrastructure.Models.Fleet> {
				new() { ID = 10, BackIn = 120 },
				new() { ID = 11, BackIn = 300 },
				new() { ID = 99, BackIn = 57000 } // someone else's probe, 15 hours away
			};

			Assert.Equal(300, tracker.SecondsUntilAllReturned(fleets));

			fleets.RemoveAll(f => f.ID != 99);
			Assert.Null(tracker.SecondsUntilAllReturned(fleets));
			Assert.Null(tracker.SecondsUntilAllReturned(new System.Collections.Generic.List<TBot.Ogame.Infrastructure.Models.Fleet>()));
		}

		[Theory]
		[InlineData(7)]
		[InlineData(8)]
		[InlineData(20)]
		public void BomberConsumptionIgnoresHyperspaceLevel(int hyperspaceDrive) {
			Assert.Equal(
				Calc.CalcShipConsumption(Buildables.Bomber, 0, 0, 1.0),
				Calc.CalcShipConsumption(Buildables.Bomber, 0, hyperspaceDrive, 1.0));
		}

		private static long Capacity(Buildables type) => type switch {
			Buildables.LargeCargo => 50000,
			Buildables.SmallCargo => 10000,
			Buildables.Recycler => 40000,
			_ => 0
		};

		[Fact]
		public void MoonFleetSaveKeepsTheFewestCargoShipsThatHoldTheResources() {
			var movable = new Ships().Add(Buildables.LargeCargo, 100).Add(Buildables.SmallCargo, 500).Add(Buildables.Destroyer, 7);
			var carriers = MoonFleetSavePlanner.SelectCarriers(movable, 1_000_001, Capacity);
			Assert.Equal(21, carriers.LargeCargo);
			Assert.Equal(0, carriers.SmallCargo);
			var spare = MoonFleetSavePlanner.Spare(movable, carriers);
			Assert.Equal(79, spare.LargeCargo);
			Assert.Equal(500, spare.SmallCargo);
			Assert.Equal(7, spare.Destroyer);
		}

		[Fact]
		public void MoonFleetSaveKeepsEveryCargoShipWhenTheyCannotHoldEverything() {
			var movable = new Ships().Add(Buildables.LargeCargo, 2).Add(Buildables.SmallCargo, 3).Add(Buildables.Cruiser, 10);
			var carriers = MoonFleetSavePlanner.SelectCarriers(movable, 10_000_000, Capacity);
			Assert.Equal(2, carriers.LargeCargo);
			Assert.Equal(3, carriers.SmallCargo);
			Assert.Equal(0, carriers.Cruiser);
			Assert.Equal(10, MoonFleetSavePlanner.Spare(movable, carriers).Cruiser);
		}

		[Fact]
		public void MoonFleetSaveFillsTheRemainderWithTheNextCargoType() {
			var movable = new Ships().Add(Buildables.LargeCargo, 3).Add(Buildables.SmallCargo, 20);
			var carriers = MoonFleetSavePlanner.SelectCarriers(movable, 170_000, Capacity);
			Assert.Equal(3, carriers.LargeCargo);
			Assert.Equal(2, carriers.SmallCargo);
		}

		[Fact]
		public void MoonFleetSaveWithNoResourcesJumpsEverything() {
			var movable = new Ships().Add(Buildables.LargeCargo, 5).Add(Buildables.Battleship, 4);
			var carriers = MoonFleetSavePlanner.SelectCarriers(movable, 0, Capacity);
			Assert.True(carriers.IsEmpty());
			var spare = MoonFleetSavePlanner.Spare(movable, carriers);
			Assert.Equal(5, spare.LargeCargo);
			Assert.Equal(4, spare.Battleship);
		}

		[Fact]
		public void ReportWithPlanetaryDefensesIsDefended() {
			Assert.True(new EspionageReport { HasDefensesInformation = true, RocketLauncher = 10 }.HasDefensiveStructures());
			Assert.True(new EspionageReport { HasDefensesInformation = true, InterplanetaryMissiles = 1 }.HasDefensiveStructures());
		}

		[Fact]
		public void ReportWithoutDefensesOrWithOnlyShipsIsNotDefended() {
			Assert.False(new EspionageReport { HasDefensesInformation = true }.HasDefensiveStructures());
			Assert.False(new EspionageReport { HasDefensesInformation = true, Cruiser = 50 }.HasDefensiveStructures());
			Assert.False(new EspionageReport { HasDefensesInformation = false, RocketLauncher = 10 }.HasDefensiveStructures());
		}

		[Fact]
		public void SettingsSaveKeepsAnEditedSecretAndDoesNotInventARemovedOne() {
			var original = Newtonsoft.Json.Linq.JToken.Parse("{\"Telegram\":{\"Token\":\"abc\"},\"Credentials\":{\"Password\":\"p1\"}}");
			var edited = Newtonsoft.Json.Linq.JToken.Parse("{\"Telegram\":{\"Token\":\"new\"},\"Credentials\":{}}");
			TBot.WebUI.Services.SettingsGuard.RestoreSecrets(edited, original);
			Assert.Equal("new", (string) edited["Telegram"]["Token"]);
			Assert.Null(edited["Credentials"]["Password"]);
		}

		[Fact]
		public void AnonymizerIgnoresEmptyAndTwoCharacterTerms() {
			TBot.Common.Logging.LogAnonymizer.Clear();
			TBot.Common.Logging.LogAnonymizer.Register("", "[x]");
			TBot.Common.Logging.LogAnonymizer.Register("ab", "[x]");
			Assert.Equal("a table about nothing", TBot.Common.Logging.LogAnonymizer.Anonymize("a table about nothing"));
			TBot.Common.Logging.LogAnonymizer.Clear();
		}

		[Fact]
		public void ReportCooldownExpiresOnlyAfterTheConfiguredTimeAndZeroNeverExpires() {
			var report = new DateTime(2026, 10, 29, 10, 0, 0, DateTimeKind.Utc);
			var keep = TimeSpan.FromMinutes(120);
			Assert.False(AutoFarmCooldownPolicy.IsExpired(report, report.AddMinutes(119), keep));
			Assert.True(AutoFarmCooldownPolicy.IsExpired(report, report.AddMinutes(121), keep));
			Assert.False(AutoFarmCooldownPolicy.IsExpired(report, report.AddDays(30), TimeSpan.Zero));
		}

		[Fact]
		public void ReportCooldownComparesTheSameInstantAcrossTimeZones() {
			var utc = new DateTime(2026, 10, 29, 10, 0, 0, DateTimeKind.Utc);
			var local = utc.AddMinutes(60).ToLocalTime();
			Assert.False(AutoFarmCooldownPolicy.IsExpired(utc, local, TimeSpan.FromMinutes(120)));
			Assert.True(AutoFarmCooldownPolicy.IsExpired(utc, utc.AddMinutes(121).ToLocalTime(), TimeSpan.FromMinutes(120)));
		}

		[Fact]
		public void NotSuitableTargetWaitsForTheCooldownThenReopens() {
			var date = new DateTime(2026, 10, 29, 10, 0, 0, DateTimeKind.Utc);
			var target = new FarmTarget(new Planet(), FarmState.NotSuitable, new EspionageReport { Date = date });
			var keep = TimeSpan.FromHours(24);
			Assert.True(AutoFarmCooldownPolicy.IsWaiting(target, date.AddHours(2), keep, out var next));
			Assert.Equal(date.AddHours(24), next);
			Assert.False(AutoFarmCooldownPolicy.ShouldReopenAfterSystemRefresh(target, date.AddHours(2), keep));
			Assert.True(AutoFarmCooldownPolicy.ShouldReopenAfterSystemRefresh(target, date.AddHours(25), keep));
			AutoFarmCooldownPolicy.Reopen(target);
			Assert.Equal(FarmState.ProbesPending, target.State);
		}

		[Fact]
		public void TargetsInProgressAreNotReopenedByASystemRefresh() {
			var target = new FarmTarget(new Planet(), FarmState.ProbesSent, null);
			Assert.False(AutoFarmCooldownPolicy.ShouldReopenAfterSystemRefresh(target, DateTime.UtcNow, TimeSpan.FromHours(24)));
			var attack = new FarmTarget(new Planet(), FarmState.AttackPending, null);
			Assert.False(AutoFarmCooldownPolicy.ShouldReopenAfterSystemRefresh(attack, DateTime.UtcNow, TimeSpan.FromHours(24)));
		}

		private static async System.Threading.Tasks.Task<dynamic> BrainSettings(string brainJson) {
			var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"leavedeut-{Guid.NewGuid():N}.json");
			try {
				await System.IO.File.WriteAllTextAsync(path, "{\"Brain\":" + brainJson + "}");
				dynamic all = await Tbot.Common.Settings.SettingsService.GetSettings(path);
				return all.Brain;
			} finally {
				System.IO.File.Delete(path);
			}
		}

		[Fact]
		public async System.Threading.Tasks.Task LeaveDeutNewLineSetsMoonsAndPlanetsSeparatelyForEveryWorker() {
			var brain = await BrainSettings("{\"Transports\":{\"LeaveDeut\":{\"OnMoons\":1000,\"OnPlanets\":50},\"DeutToLeaveOnMoons\":7},\"AutoRepatriate\":{\"LeaveDeut\":{\"OnlyOnMoons\":true,\"DeutToLeave\":9}}}");
			Assert.Equal(1000, LeaveDeutPolicy.ForTransport(brain, true));
			Assert.Equal(50, LeaveDeutPolicy.ForTransport(brain, false));
			Assert.Equal(1000, LeaveDeutPolicy.ForRepatriate(brain, true));
			Assert.Equal(50, LeaveDeutPolicy.ForBuilders(brain, false));
		}

		[Fact]
		public async System.Threading.Tasks.Task LeaveDeutOlderLinesStillWorkWhenTheNewOneIsMissing() {
			var brain = await BrainSettings("{\"Transports\":{\"DeutToLeaveOnMoons\":7},\"AutoRepatriate\":{\"LeaveDeut\":{\"OnlyOnMoons\":true,\"DeutToLeave\":9}}}");
			Assert.Equal(7, LeaveDeutPolicy.ForTransport(brain, true));
			Assert.Equal(0, LeaveDeutPolicy.ForTransport(brain, false));
			Assert.Equal(9, LeaveDeutPolicy.ForRepatriate(brain, true));
			Assert.Equal(0, LeaveDeutPolicy.ForRepatriate(brain, false));
			Assert.Equal(0, LeaveDeutPolicy.ForBuilders(brain, true));
		}

		[Fact]
		public async System.Threading.Tasks.Task LeaveDeutOlderRepatriateLineOnPlanetsWhenNotOnlyOnMoons() {
			var brain = await BrainSettings("{\"AutoRepatriate\":{\"LeaveDeut\":{\"OnlyOnMoons\":false,\"DeutToLeave\":9}}}");
			Assert.Equal(9, LeaveDeutPolicy.ForRepatriate(brain, false));
			Assert.Equal(0, LeaveDeutPolicy.ForTransport(brain, false));
		}

		[Fact]
		public async System.Threading.Tasks.Task LeaveDeutNewLineWithoutAPlanetValueMeansNoReserveOnPlanets() {
			var brain = await BrainSettings("{\"Transports\":{\"LeaveDeut\":{\"OnMoons\":500}}}");
			Assert.Equal(500, LeaveDeutPolicy.ForTransport(brain, true));
			Assert.Equal(0, LeaveDeutPolicy.ForTransport(brain, false));
		}

		private static async System.Threading.Tasks.Task<dynamic> AllSettings(string json) {
			var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"allsettings-{Guid.NewGuid():N}.json");
			try {
				await System.IO.File.WriteAllTextAsync(path, json);
				return await Tbot.Common.Settings.SettingsService.GetSettings(path);
			} finally {
				System.IO.File.Delete(path);
			}
		}

		[Fact]
		public async System.Threading.Tasks.Task FleetSaveUsesTheBrainReserveWhenSetAndTheOlderLineOtherwise() {
			var withNew = await AllSettings("{\"Brain\":{\"Transports\":{\"LeaveDeut\":{\"OnMoons\":900,\"OnPlanets\":30}}},\"SleepMode\":{\"AutoFleetSave\":{\"DeutToLeave\":200}}}");
			Assert.Equal(900, LeaveDeutPolicy.ForFleetSave(withNew, true));
			Assert.Equal(30, LeaveDeutPolicy.ForFleetSave(withNew, false));
			var older = await AllSettings("{\"Brain\":{\"Transports\":{}},\"SleepMode\":{\"AutoFleetSave\":{\"DeutToLeave\":200}}}");
			Assert.Equal(200, LeaveDeutPolicy.ForFleetSave(older, true));
			Assert.Equal(200, LeaveDeutPolicy.ForFleetSave(older, false));
			var none = await AllSettings("{\"Brain\":{\"Transports\":{}},\"SleepMode\":{}}");
			Assert.Equal(0, LeaveDeutPolicy.ForFleetSave(none, true));
		}

		[Theory]
		[InlineData(0, false)]
		[InlineData(-1, false)]
		[InlineData(-2, false)]
		[InlineData(-3, false)]
		[InlineData(-4, false)]
		[InlineData(-5, false)]
		[InlineData(-6, false)]
		[InlineData(1, true)]
		[InlineData(73125, true)]
		public void OnlyARealFleetIdCountsAsSent(int fleetId, bool sent) {
			Assert.Equal(sent, fleetId.WasSent());
		}

		[Fact]
		public void EveryFailureCodeIsNotSent() {
			foreach (SendFleetCode code in Enum.GetValues(typeof(SendFleetCode)))
				Assert.False(((int) code).WasSent(), code.ToString());
		}

		[Fact]
		public void ReportThatCannotBeDeletedIsRememberedAsHandled() {
			var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"farmstate-{Guid.NewGuid():N}");
			try {
				using var store = new AutoFarmStateStore("state.db", folder);
				var report = new EspionageReport { ID = 4711, Coordinate = new Coordinate(2, 100, 7, Celestials.Planet) };
				Assert.False(store.HasConsumedReport(4711));
				Assert.True(store.RecordUndeletableReport(report));
				Assert.True(store.HasConsumedReport(4711));
				Assert.True(store.RecordUndeletableReport(report));
				Assert.False(store.RecordUndeletableReport(new EspionageReport { ID = 0, Coordinate = report.Coordinate }));
			} finally {
				Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
				if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
			}
		}

		[Fact]
		public void ProbeIsLostWhenAProbesOnlyFleetLosesValueOrTheShipListSaysSo() {
			Assert.True(new CombatReportSummary { AttackerOnlyProbes = true, AttackerLostValue = 1000 }.LostEspionageProbe());
			Assert.False(new CombatReportSummary { AttackerOnlyProbes = true, AttackerLostValue = 0 }.LostEspionageProbe());
			Assert.False(new CombatReportSummary { AttackerOnlyProbes = false, AttackerLostValue = 5000 }.LostEspionageProbe());
			var listed = new CombatReportSummary();
			listed.LostShipsAttacker["EspionageProbe"] = 2;
			Assert.True(listed.LostEspionageProbe());
		}

	}
}
