using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TBot.Ogame.Infrastructure.Models;
using Xunit;

namespace TBot.Tests {
	public class ShipsMovableTests {
		[Fact]
		public void GetMovableShipsLeavesTheOriginalFleetUntouched() {
			var ships = new Ships { LargeCargo = 5, SolarSatellite = 3, Crawler = 2 };

			var movable = ships.GetMovableShips();

			Assert.Equal(0, movable.SolarSatellite);
			Assert.Equal(0, movable.Crawler);
			Assert.Equal(5, movable.LargeCargo);
			Assert.Equal(3, ships.SolarSatellite);
			Assert.Equal(2, ships.Crawler);
		}

		[Fact]
		public void GetMovableShipsCopiesEveryOtherFieldAndKeepsTheOrigin() {
			// Every property gets a distinct value, so a field missing from the copy cannot pass unnoticed.
			var props = typeof(Ships).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.PropertyType == typeof(long) && p.CanWrite).ToList();
			var ships = new Ships();
			for (int i = 0; i < props.Count; i++)
				props[i].SetValue(ships, 1000L + i);
			var before = props.ToDictionary(p => p.Name, p => (long) p.GetValue(ships));

			var movable = ships.GetMovableShips();

			foreach (var p in props) {
				long expected = p.Name is "SolarSatellite" or "Crawler" ? 0 : before[p.Name];
				Assert.Equal(expected, (long) p.GetValue(movable));
				Assert.Equal(before[p.Name], (long) p.GetValue(ships));
			}
		}
	}
}
