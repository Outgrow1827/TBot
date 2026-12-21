using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TBot.Common.Logging;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using Tbot.Services;
using System.Threading;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	// System visit order of an AutoFarm scan: every system of every range, closest to the farm origins first, taken out of RunScanPhase unchanged.
	public partial class AutoFarmWorker {
		private int GetMinSystemOffsetFromOrigins(int system, List<Celestial> origins) {
			if (origins == null || origins.Count == 0)
				return int.MaxValue;
			var serverData = _tbotInstance.UserData.serverData;
			int systems = serverData?.Systems > 0 ? serverData.Systems : 499;
			bool donut = serverData == null || serverData.DonutSystem;
			return origins.Where(o => o.Coordinate != null)
				.Select(o => AutoFarmScanPlanner.SystemOffset(system, o.Coordinate.System, systems, donut))
				.DefaultIfEmpty(int.MaxValue)
				.Min();
		}

		private List<(int Galaxy, int System, int RangeIndex)> BuildSystemVisitOrder(List<dynamic> orderedRanges, List<Celestial> farmOriginsForScan) {
var allSystems = new List<(int Galaxy, int System, int RangeIndex)>();
for (int ri = 0; ri < orderedRanges.Count; ri++) {
	var r = orderedRanges[ri];
	int galaxy = (int)r.Galaxy;
	int originalStartSystem = (int)r.StartSystem;
	int endSystem = (int)r.EndSystem;
	var systemsInRange = AutoFarmScanPlanner.EnumerateSystems(originalStartSystem, endSystem, originalStartSystem);
	foreach (int sys in systemsInRange) {
		allSystems.Add((galaxy, sys, ri));
	}
}

// Sort by distance from origin (closest first)
allSystems = allSystems
	.OrderBy(t => GetMinDistanceFromOrigins(new Coordinate(t.Galaxy, t.System, 1, Celestials.Planet), farmOriginsForScan))
	// The flight distance is the same for every system of another galaxy, so those systems tie: the system offset from the nearest origin decides.
	.ThenBy(t => GetMinSystemOffsetFromOrigins(t.System, farmOriginsForScan))
	.ToList();
			return allSystems;
		}
	}
}
