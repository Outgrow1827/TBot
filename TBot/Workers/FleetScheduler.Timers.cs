using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using Tbot.Includes;
using TBot.Common.Logging;
using Tbot.Services;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using System.ComponentModel.Design;
using TBot.Model;
using System.Threading;
using System.Globalization;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;
using System.Numerics;

namespace Tbot.Workers {
	// Fleet scheduler: timer bookkeeping.
	public partial class FleetScheduler {
		private bool TryGetTimer(string key, out Timer timer) {
			lock (_timersLock) {
				return timers.TryGetValue(key, out timer);
			}
		}
		private bool ContainsTimer(string key) {
			lock (_timersLock) {
				return timers.ContainsKey(key);
			}
		}
		private void AddTimer(string key, Timer timer) {
			lock (_timersLock) {
				if (!timers.ContainsKey(key)) timers.Add(key, timer);
			}
		}
		private void ReplaceTimer(string key, Timer timer) {
			lock (_timersLock) {
				if (timers.TryGetValue(key, out var oldTimer)) {
					try { oldTimer.Dispose(); } catch { }
					timers.Remove(key);
				}
				timers[key] = timer;
			}
		}
		private void DisposeAndRemoveTimer(string key) {
			lock (_timersLock) {
				if (timers.TryGetValue(key, out var t)) {
					try { t.Dispose(); } catch { }
					timers.Remove(key);
				}
			}
		}


		public FleetScheduler(
			ICalculationService helpService,
			IOgameService ogameService) {
			_calcService = helpService;
			_ogameService = ogameService;
		}
	}
}
