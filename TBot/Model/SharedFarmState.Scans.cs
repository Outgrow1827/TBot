using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;

namespace TBot.Model {
	// Shared farm state: scanned targets and rescan decisions.
	public partial class SharedFarmState {
		public ScannedTarget GetRecentScan(Coordinate coord, int withinHours = 8)
		{
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";
			return ScannedTargets.FirstOrDefault(s =>
				s.Coord == coordStr &&
				(DateTime.UtcNow - s.ScannedAt).TotalHours < withinHours);
		}

		public void AddScannedTarget(Coordinate coord, string scannedBy, long totalResources,
			bool hasFleet, bool hasDefense, int expiresInHours = 8)
		{
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";

			ScannedTargets.RemoveAll(s => s.Coord == coordStr);

			ScannedTargets.Add(new ScannedTarget
			{
				Coord = coordStr,
				ScannedBy = scannedBy,
				ScannedAt = DateTime.UtcNow,
				ExpiresAt = DateTime.UtcNow.AddHours(expiresInHours),
				TotalResources = totalResources,
				HasFleet = hasFleet,
				HasDefense = hasDefense
			});
		}

		public void UpdateScannedTarget(Coordinate coord, long totalResources, bool hasFleet, bool hasDefense)
		{
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";
			var existing = ScannedTargets.FirstOrDefault(s => s.Coord == coordStr);

			if (existing != null)
			{
				existing.TotalResources = totalResources;
				existing.HasFleet = hasFleet;
				existing.HasDefense = hasDefense;
			}
		}

		public List<ScannedTarget> GetGoodTargets(long minResources, int maxAgeMinutes = 30)
		{
			return ScannedTargets
				.Where(s => !s.IsExpired())
				.Where(s => (DateTime.UtcNow - s.ScannedAt).TotalMinutes <= maxAgeMinutes)
				.Where(s => s.TotalResources > 0)
				.Where(s => s.TotalResources >= minResources)
				.Where(s => !s.HasFleet)
				.Where(s => !s.HasDefense)
				.Where(s => !IsTargetClaimed(s.GetCoordinate()))
				.OrderByDescending(s => s.TotalResources)
				.ToList();
		}

		public List<ScannedTarget> GetTargetsWithoutReports(string scannedByInstance = null)
		{
			var query = ScannedTargets
				.Where(s => !s.IsExpired())
				.Where(s => s.TotalResources == 0);

			if (!string.IsNullOrEmpty(scannedByInstance))
				query = query.Where(s => s.ScannedBy == scannedByInstance);

			return query.OrderBy(s => s.ScannedAt).ToList();
		}

		public bool ShouldRescan(Coordinate coord, int maxAgeMinutes = 30)
		{
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";
			var scan = ScannedTargets.FirstOrDefault(s => s.Coord == coordStr && !s.IsExpired());

			if (scan == null) return true;
			if (scan.TotalResources == 0) return true;

			return (DateTime.UtcNow - scan.ScannedAt).TotalMinutes > maxAgeMinutes;
		}
	}
}
