using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Numerics;
using Tbot.Services;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TBot.Common.Logging;
using TBot.Model;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Operations;
using System.Reflection.Emit;
using System.Data;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Tbot.Includes {
	// Calculation service: distances between coordinates.
	public partial class CalculationService {
		public int CalcDistance(Coordinate origin, Coordinate destination, int galaxiesNumber, int systemsNumber = 499, bool donutGalaxy = true, bool donutSystem = true) {
			if (origin.Galaxy != destination.Galaxy)
				return CalcGalaxyDistance(origin, destination, galaxiesNumber, donutGalaxy);

			if (origin.System != destination.System)
				return CalcSystemDistance(origin, destination, systemsNumber, donutSystem);

			if (origin.Position != destination.Position)
				return CalcPlanetDistance(origin, destination);

			return 5;
		}

		public int CalcDistance(Coordinate origin, Coordinate destination, ServerData serverData) {
			return CalcDistance(origin, destination, serverData.Galaxies, serverData.Systems, serverData.DonutGalaxy, serverData.DonutSystem);
		}

		private int CalcGalaxyDistance(Coordinate origin, Coordinate destination, int galaxiesNumber, bool donutGalaxy = true) {
			if (!donutGalaxy)
				return 20000 * Math.Abs(origin.Galaxy - destination.Galaxy);

			if (origin.Galaxy > destination.Galaxy)
				return 20000 * Math.Min((origin.Galaxy - destination.Galaxy), ((destination.Galaxy + galaxiesNumber) - origin.Galaxy));

			return 20000 * Math.Min((destination.Galaxy - origin.Galaxy), ((origin.Galaxy + galaxiesNumber) - destination.Galaxy));
		}

		private int CalcSystemDistance(Coordinate origin, Coordinate destination, int systemsNumber, bool donutSystem = true) {
			if (!donutSystem)
				return 2700 + 95 * Math.Abs(origin.System - destination.System);

			if (origin.System > destination.System)
				return 2700 + 95 * Math.Min((origin.System - destination.System), ((destination.System + systemsNumber) - origin.System));

			return 2700 + 95 * Math.Min((destination.System - origin.System), ((origin.System + systemsNumber) - destination.System));

		}

		private int CalcPlanetDistance(Coordinate origin, Coordinate destination) {
			return 1000 + 5 * Math.Abs(destination.Position - origin.Position);
		}
	}
}
