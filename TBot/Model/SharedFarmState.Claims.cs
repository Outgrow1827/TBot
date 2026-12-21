using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;

namespace TBot.Model {
	// Shared farm state: attack claims between accounts.
	public partial class SharedFarmState {
		public bool TryClaimAttack(Coordinate coord, string claimedBy, DateTime returnsAt)
		{
			Reload();
			return TryClaimAttack_NoReload(coord, claimedBy, returnsAt);
		}

		private bool TryClaimAttack_NoReload(Coordinate coord, string claimedBy, DateTime returnsAt)
		{
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";

			var existingClaim = ClaimedAttacks.FirstOrDefault(c => c.Coord == coordStr && !c.IsExpired());
			if (existingClaim != null && existingClaim.ClaimedBy != claimedBy)
				return false;

			ClaimedAttacks.RemoveAll(c => c.Coord == coordStr);
			ClaimedAttacks.Add(new ClaimedAttack
			{
				Coord = coordStr,
				ClaimedBy = claimedBy,
				ClaimedAt = DateTime.UtcNow,
				AttackSentAt = null,
				ReturnsAt = returnsAt
			});

			return true;
		}

		public void MarkAttackSent(Coordinate coord, string claimedBy)
		{
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";
			var claim = ClaimedAttacks.FirstOrDefault(c => c.Coord == coordStr && c.ClaimedBy == claimedBy);
			if (claim != null)
			{
				claim.AttackSentAt = DateTime.UtcNow;
			}
		}

		public bool IsTargetClaimed(Coordinate coord)
		{
			if (coord == null) return false;
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";
			return ClaimedAttacks.Any(c => c.Coord == coordStr && !c.IsExpired());
		}

		public string GetClaimOwner(Coordinate coord)
		{
			if (coord == null) return null;
			string coordStr = $"{coord.Galaxy}:{coord.System}:{coord.Position}";
			return ClaimedAttacks.FirstOrDefault(c => c.Coord == coordStr && !c.IsExpired())?.ClaimedBy;
		}
	}
}
