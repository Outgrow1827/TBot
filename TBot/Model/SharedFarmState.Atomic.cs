using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;

namespace TBot.Model {
	// Shared farm state: atomic variants that lock, reload and save in one step.
	public partial class SharedFarmState {
		public static void AddScannedTargetAtomic(string filePath, Coordinate coord, string scannedBy,
			long totalResources, bool hasFleet, bool hasDefense)
		{
			WithCrossProcessMutex(TimeSpan.FromSeconds(5), () =>
			{
				var state = LoadFromFile(filePath);
				state._filePath = filePath;

				state.AddScannedTarget(coord, scannedBy, totalResources, hasFleet, hasDefense);
				state.SaveNoMutex();
			});
		}

		public static void UpdateScannedTargetAtomic(string filePath, Coordinate coord, long totalResources, bool hasFleet, bool hasDefense)
		{
			WithCrossProcessMutex(TimeSpan.FromSeconds(5), () =>
			{
				var state = LoadFromFile(filePath);
				state._filePath = filePath;

				state.UpdateScannedTarget(coord, totalResources, hasFleet, hasDefense);
				state.SaveNoMutex();
			});
		}

		public static void MarkAttackSentAtomic(string filePath, Coordinate coord, string claimedBy)
		{
			WithCrossProcessMutex(TimeSpan.FromSeconds(5), () =>
			{
				var state = LoadFromFile(filePath);
				state._filePath = filePath;

				state.MarkAttackSent(coord, claimedBy);
				state.SaveNoMutex();
			});
		}

		public static bool TryReserveScan(string filePath, Coordinate coord, string scannedBy,
			int withinHours = 8, int maxAgeMinutes = 30)
		{
			bool result = false;

			bool acquired = WithCrossProcessMutex(TimeSpan.FromSeconds(5), () =>
			{
				var state = LoadFromFile(filePath);
				state._filePath = filePath;

				if (state.ShouldRescan(coord, maxAgeMinutes))
				{
					state.AddScannedTarget(coord, scannedBy, 0, false, false);
					state.SaveNoMutex();
					result = true;
					return;
				}

				string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";
				var recentScan = state.ScannedTargets.FirstOrDefault(s =>
					s.Coord == coordStr &&
					(DateTime.UtcNow - s.ScannedAt).TotalHours < withinHours);

				if (recentScan != null)
				{
					if (recentScan.ScannedBy == scannedBy)
					{
						if (state.ShouldRescan(coord, maxAgeMinutes))
						{
							state.AddScannedTarget(coord, scannedBy, 0, false, false);
							state.SaveNoMutex();
							result = true;
							return;
						}
						result = false;
						return;
					}
					else
					{
						if ((DateTime.UtcNow - recentScan.ScannedAt).TotalMinutes <= maxAgeMinutes)
						{
							result = false;
							return;
						}

						state.AddScannedTarget(coord, scannedBy, 0, false, false);
						state.SaveNoMutex();
						result = true;
						return;
					}
				}

				state.AddScannedTarget(coord, scannedBy, 0, false, false);
				state.SaveNoMutex();
				result = true;
			});

			if (!acquired)
				return false;

			return result;
		}

		public static bool TryClaimAttackAtomic(string filePath, Coordinate coord, string claimedBy, DateTime returnsAt)
		{
			bool claimed = false;

			bool acquired = WithCrossProcessMutex(TimeSpan.FromSeconds(5), () =>
			{
				var state = LoadFromFile(filePath);
				state._filePath = filePath;

				claimed = state.TryClaimAttack_NoReload(coord, claimedBy, returnsAt);

				if (claimed)
					state.SaveNoMutex();
			});

			if (!acquired)
				return false;

			return claimed;
		}
	}
}
