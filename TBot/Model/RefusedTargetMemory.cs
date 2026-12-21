using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Model {
	public static class RefusedTargetMemory {
		private static readonly TimeSpan DefaultDuration = TimeSpan.FromMinutes(30);
		private static readonly TimeSpan VacationDuration = TimeSpan.FromHours(24);
		private static readonly Dictionary<string, TimeSpan> RefusalDurations = new(StringComparer.Ordinal) {
			{ "140035", DefaultDuration },
			{ "140010", DefaultDuration },
			{ "140016", DefaultDuration },
			{ "140006", DefaultDuration },
			{ "140008", VacationDuration },
		};
		private static readonly ConcurrentDictionary<string, DateTime> _until = new();

		public static bool AppliesTo(Missions mission) =>
			mission is Missions.Spy or Missions.Attack or Missions.Transport or Missions.Deploy;

		public static bool IsRefusal(string errorMessage) {
			if (string.IsNullOrEmpty(errorMessage))
				return false;
			foreach (var code in RefusalDurations.Keys)
				if (errorMessage.Contains(code))
					return true;
			return false;
		}

		public static TimeSpan DurationFor(string errorMessage) {
			if (string.IsNullOrEmpty(errorMessage))
				return DefaultDuration;
			foreach (var kvp in RefusalDurations)
				if (errorMessage.Contains(kvp.Key))
					return kvp.Value;
			return DefaultDuration;
		}

		public static void Remember(string alias, Coordinate target, DateTime now, string errorMessage = null) =>
			_until[Key(alias, target)] = now + DurationFor(errorMessage);

		public static bool IsRemembered(string alias, Coordinate target, DateTime now) {
			var key = Key(alias, target);
			if (!_until.TryGetValue(key, out var until))
				return false;
			if (now < until)
				return true;
			_until.TryRemove(key, out _);
			return false;
		}

		private static string Key(string alias, Coordinate c) => $"{alias}|{c.Galaxy}:{c.System}:{c.Position}:{(int) c.Type}";
	}
}
