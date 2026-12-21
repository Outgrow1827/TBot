using System;
using System.Collections.Generic;
using System.Linq;

namespace TBot.Model {
	public readonly record struct JumpGateTarget(int Galaxy, int System, int Position);

	/// <summary>Reads AutoFleetJumpGate.Target, either a single target or an array so the worker can fall back to the next moon without a JumpGate.</summary>
	public static class JumpGateTargetResolver {
		public static List<JumpGateTarget> ResolveAll(IDictionary<string, object> settings) {
			if (settings == null || !settings.TryGetValue("Target", out var rawTarget) || rawTarget == null)
				throw new InvalidOperationException("Defender.AutoFleetJumpGate.Target settings are missing.");

			var results = new List<JumpGateTarget>();
			if (rawTarget is Array targetArray) {
				if (targetArray.Length == 0)
					throw new InvalidOperationException("Defender.AutoFleetJumpGate.Target array is empty.");

				results.AddRange(targetArray.OfType<IDictionary<string, object>>().Select(ToTarget));
			} else if (rawTarget is IDictionary<string, object> target) {
				results.Add(ToTarget(target));
			} else {
				throw new InvalidOperationException("Defender.AutoFleetJumpGate.Target must be an object or an array of objects.");
			}

			if (results.Count == 0)
				throw new InvalidOperationException("Defender.AutoFleetJumpGate.Target did not contain any valid entry.");

			return results;
		}

		// Kept for callers that only ever want the first configured target.
		public static JumpGateTarget Resolve(IDictionary<string, object> settings, out bool usedLegacyArray) {
			usedLegacyArray = settings != null && settings.TryGetValue("Target", out var rawTarget) && rawTarget is Array;
			var all = ResolveAll(settings);
			return all[0];
		}

		private static JumpGateTarget ToTarget(IDictionary<string, object> target) {
			return new JumpGateTarget(
				Convert.ToInt32(target["Galaxy"]),
				Convert.ToInt32(target["System"]),
				Convert.ToInt32(target["Position"]));
		}
	}
}
