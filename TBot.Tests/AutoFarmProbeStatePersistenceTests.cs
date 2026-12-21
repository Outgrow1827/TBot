using System;
using System.IO;
using System.Linq;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	// After a restart a target waiting for its report had no probe time, so it was never retried nor cleaned up.
	public class AutoFarmProbeStatePersistenceTests {
		[Fact]
		public void ProbeTimingSurvivesAReload() {
			var dataFolder = Path.Combine(Path.GetTempPath(), "tbot-tests", Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dataFolder);
			try {
				var sentAt = new DateTime(2026, 11, 1, 13, 30, 15, DateTimeKind.Unspecified);
				var coordinate = new Coordinate(5, 123, 7, Celestials.Planet);
				using (var store = new AutoFarmStateStore("autofarm.db", dataFolder)) {
					store.UpsertTarget(new FarmTarget(new Planet { Name = "Waiting", Coordinate = coordinate }, FarmState.ProbesSent, null) {
						LastProbeSentAt = sentAt,
						ProbeRetryCount = 2,
						RespyBeforeAttack = true
					}, DateTime.UtcNow);
				}

				using (var reopened = new AutoFarmStateStore("autofarm.db", dataFolder)) {
					var loaded = reopened.LoadTargets().Single();
					Assert.Equal(sentAt, loaded.LastProbeSentAt);
					Assert.Equal(2, loaded.ProbeRetryCount);
					Assert.True(loaded.RespyBeforeAttack);
				}
			} finally {
				try { Directory.Delete(dataFolder, true); } catch { }
			}
		}
	}
}
