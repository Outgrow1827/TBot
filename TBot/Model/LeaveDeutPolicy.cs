using Tbot.Common.Settings;

namespace TBot.Model {
	/// <summary>Deuterium a Brain worker leaves on a celestial body. Brain.Transports.LeaveDeut (OnMoons / OnPlanets) wins for every worker; without it the older lines keep their meaning.</summary>
	public static class LeaveDeutPolicy {
		private static bool TryFromBrain(dynamic brain, bool isMoon, out long amount) {
			amount = 0;
			if (!SettingsService.IsSettingSet(brain, "Transports") || !SettingsService.IsSettingSet(brain["Transports"], "LeaveDeut"))
				return false;
			dynamic leave = brain["Transports"]["LeaveDeut"];
			string key = isMoon ? "OnMoons" : "OnPlanets";
			if (SettingsService.IsSettingSet(leave, key))
				amount = (long) leave[key];
			return true;
		}

		/// <summary>Transports and the workers that send resources to a construction site.</summary>
		public static long ForTransport(dynamic brain, bool isMoon) {
			if (TryFromBrain(brain, isMoon, out long amount))
				return amount;
			if (isMoon && SettingsService.IsSettingSet(brain, "Transports") && SettingsService.IsSettingSet(brain["Transports"], "DeutToLeaveOnMoons"))
				return (long) brain["Transports"]["DeutToLeaveOnMoons"];
			return 0;
		}

		/// <summary>Workers that spend deuterium on the spot (cargo ships, defences): only the new line applies, so nothing changes until it is set.</summary>
		public static long ForBuilders(dynamic brain, bool isMoon) =>
			TryFromBrain(brain, isMoon, out long amount) ? amount : 0;

		/// <summary>Fleetsave: the same Brain.Transports.LeaveDeut; the older SleepMode.AutoFleetSave.DeutToLeave only applies when the new line is absent.</summary>
		public static long ForFleetSave(dynamic instanceSettings, bool isMoon) {
			if (TryFromBrain(instanceSettings["Brain"], isMoon, out long amount))
				return amount;
			if (SettingsService.IsSettingSet(instanceSettings, "SleepMode") && SettingsService.IsSettingSet(instanceSettings["SleepMode"], "AutoFleetSave")
				&& SettingsService.IsSettingSet(instanceSettings["SleepMode"]["AutoFleetSave"], "DeutToLeave"))
				return (long) instanceSettings["SleepMode"]["AutoFleetSave"]["DeutToLeave"];
			return 0;
		}

		public static long ForRepatriate(dynamic brain, bool isMoon) {
			if (TryFromBrain(brain, isMoon, out long amount))
				return amount;
			if (!SettingsService.IsSettingSet(brain, "AutoRepatriate") || !SettingsService.IsSettingSet(brain["AutoRepatriate"], "LeaveDeut"))
				return 0;
			dynamic legacy = brain["AutoRepatriate"]["LeaveDeut"];
			long toLeave = SettingsService.IsSettingSet(legacy, "DeutToLeave") ? (long) legacy["DeutToLeave"] : 0;
			bool onlyOnMoons = SettingsService.IsSettingSet(legacy, "OnlyOnMoons") && (bool) legacy["OnlyOnMoons"];
			return toLeave > 0 && (!onlyOnMoons || isMoon) ? toLeave : 0;
		}
	}
}
