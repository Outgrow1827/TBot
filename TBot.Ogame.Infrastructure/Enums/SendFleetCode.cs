using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace TBot.Ogame.Infrastructure.Enums {
	public enum SendFleetCode : int {
		GenericError = 0,
		AfterSleepTime = -1,
		NotEnoughSlots = -2,
		QuickerToWaitForProduction = -3,
		NotEnoughRessources = -4,
		NotEnoughDeuterium = -5,
		TargetInvalid = -6
	}

	public static class SendFleetCodeExtensions {
		/// <summary>A positive value is the id of a fleet that really left; zero and the negative values are the SendFleetCode failures.</summary>
		public static bool WasSent(this int fleetId) => fleetId > (int) SendFleetCode.GenericError;
	}
}
