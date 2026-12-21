using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Tbot.Includes;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Model;
using Tbot.Common.Settings;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Workers {

	public delegate Task WorkerFunction(CancellationToken ct);

	public abstract class WorkerBase : ITBotWorker {
		protected readonly ITBotMain _tbotInstance;

		protected CancellationToken _ct = CancellationToken.None;
		protected Dictionary<string, Timer> timers = new();
		
		private SemaphoreSlim _sem = new SemaphoreSlim(1, 1);
		private AsyncTimer _timer = null;

		// True once the current disabled streak was already logged, so a restart cycle that no-ops again doesn't announce itself twice.
		private bool _disabledStreakLogged = false;
		private bool ShouldLogAdminLines() => IsWorkerEnabledBySettings() || !_disabledStreakLogged;

		protected IWorkerFactory _workerFactory;
		protected ConcurrentDictionary<Celestial, ITBotCelestialWorker> _celestialWorkers = new();

		public ConcurrentDictionary<Celestial, ITBotCelestialWorker> celestialWorkers {
			get {
				return _celestialWorkers ?? new();
			}
		}

		public TimeSpan DueTime {
			get {
				return (_timer != null) ? _timer.DueTime : TimeSpan.Zero;
			}
		}
		public TimeSpan Period {
			get {
				return (_timer != null) ? _timer.Period : TimeSpan.Zero;
			}
		}

		public WorkerBase(ITBotMain parentInstance) {
			_tbotInstance = parentInstance;
		}

		protected abstract Task Execute();
		public void DoLog(LogLevel level, string format) {
			_tbotInstance.log(level, GetLogSender(), format);
		}

		public async Task StartWorker(CancellationToken ct, TimeSpan period, TimeSpan dueTime) {

			if (ShouldLogAdminLines())
				DoLog(LogLevel.Information, $"Starting Worker \"{GetWorkerName()}\"..");

			await StopWorker();

			_ct = ct;

			// TimeSpan periodSpan = TimeSpan.FromMilliseconds(RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));
			// ThreadName cannot be longer than 16 bytes, so
			string cutAlias = (_tbotInstance.InstanceAlias.Length > 6 ? _tbotInstance.InstanceAlias.Substring(0, 6) : _tbotInstance.InstanceAlias);
			_timer = new AsyncTimer(ExecutionWrapper, $"{cutAlias}{GetWorkerName()}");
			await _timer.StartAsync(ct, period, dueTime);
		}
		public async Task StartWorker(CancellationToken ct, TimeSpan dueTime) {
			await StartWorker(ct, Timeout.InfiniteTimeSpan, dueTime);
		}
		public async Task StopWorker() {
			// Stop also all the timers
			RemoveAllTimers();
			if (_timer != null) {
				bool logAdmin = ShouldLogAdminLines();
				if (logAdmin)
					DoLog(LogLevel.Information, $"Closing Worker \"{GetWorkerName()}\"..");
				await _timer.DisposeAsync();
				if (logAdmin)
					DoLog(LogLevel.Information, $"Worker \"{GetWorkerName()}\" closed!");
				_timer = null;
			}
			await Task.WhenAll(_celestialWorkers.Values.Select(worker => worker.StopWorker()));
		}
		public void ChangeWorkerPeriod(long periodMs) {
			if (periodMs >= int.MaxValue)
				periodMs = int.MaxValue;
			ChangeWorkerPeriod(TimeSpan.FromMilliseconds(periodMs));
		}
		public void ChangeWorkerPeriod(TimeSpan period) {
			if (_timer != null)
				_timer.ChangePeriod(period);	
		}
		public void ChangeWorkerDueTime(TimeSpan dueTime) {
			if (_timer != null)
				_timer.ChangeDueTime(dueTime);
		}
		public void ChangeWorkerDueTime(long dueTimeMs) {
			if (_timer != null)
				_timer.ChangeDueTime(TimeSpan.FromMilliseconds(dueTimeMs));
		}
		public async void RestartWorker(CancellationToken ct, TimeSpan period, TimeSpan dueTime) {
			// async void: an exception escaping here would be unobserved and can crash the process.
			try {
				if (ShouldLogAdminLines())
					DoLog(LogLevel.Information, $"Restarting Worker \"{GetWorkerName()}\"...");
				foreach (var worker in _celestialWorkers.Values) {
					await worker.StopWorker();
				}
				await StartWorker(ct, period, dueTime);
			} catch (Exception asyncVoidEx) {
				DoLog(LogLevel.Error, $"Failed to restart worker \"{GetWorkerName()}\": {asyncVoidEx.Message}");
			}
		}
		public bool IsWorkerRunning() {
			return (_timer != null) && (_timer.IsRunning);
		}
		public void SetSemaphore(SemaphoreSlim sem) {
			_sem.Dispose();
			_sem = sem;
		}

		public SemaphoreSlim GetSemaphore() {
			return _sem;
		}
		public async Task WaitWorker() {
			try {
				await _sem.WaitAsync(_ct);
			} catch (OperationCanceledException) {
			}
		}
		public void ReleaseWorker() {
			if (_sem.CurrentCount == 1) {
				DoLog(LogLevel.Debug, $"{GetWorkerName()} already released...");
			} else {
				_sem.Release();
			}
		}

		public abstract bool IsWorkerEnabledBySettings();
		public abstract string GetWorkerName();
		public abstract Feature GetFeature();
		public abstract LogSender GetLogSender();

		public DateTime? LastExecutionStart { get; private set; }
		public DateTime? LastExecutionEnd { get; private set; }

		// Watchdog needs to keep ticking even while the bot is "sleeping" - every other worker
		// intentionally pauses then, but a hang can happen at any time and sleep periods can last hours.
		protected virtual bool RunsDuringSleep => false;

		// Defender and Watchdog keep watching while the user plays by hand; everything else steps aside.
		protected virtual bool PausesInManualMode => true;
		private bool _manualModeLogged;

		// Workers that check very often can turn off the "Next X execution in..." line, which would otherwise dominate their log.
		protected virtual bool LogNextExecution => true;

	// Hook for workers that must keep running while their Active setting is false, e.g. to keep persisting results for the dashboards; called on every tick while disabled.
	protected virtual Task OnDisabledTick() => Task.CompletedTask;



		protected Task EndExecution() {
			// This is meant to be called within the worker callback, so we can't await _timer to end
			ChangeWorkerPeriod(Timeout.InfiniteTimeSpan);
			foreach (var worker in _celestialWorkers.Values) {
				worker.ChangeWorkerPeriod(Timeout.InfiniteTimeSpan);
			}
			return Task.CompletedTask;
		}

		private async Task ExecutionWrapper(CancellationToken ct) {

			if (_tbotInstance.UserData.isSleeping == true && !RunsDuringSleep) {
				DoLog(LogLevel.Debug, $"Sleeping... Ending {GetWorkerName()}");
				await EndExecution();
				return;
			} else if (IsWorkerEnabledBySettings() == false) {
				// "not enabled" is announced once per disabled streak, since a disabled worker is still cycled and the message cannot be filtered out by log level.
				if (!_disabledStreakLogged) {
					DoLog(LogLevel.Information, $"{GetWorkerName()} not enabled by settings. Ending...");
					_disabledStreakLogged = true;
				}
				// Even when disabled, some workers need to keep persisting results (e.g. expedition
				// and discovery messages) so the WebUI dashboards retain lifetime totals.
				await OnDisabledTick();
				await EndExecution();
				return;
			}
			_disabledStreakLogged = false;

			try {
				await WaitWorker();

				ct.ThrowIfCancellationRequested();

				if (PausesInManualMode && await _tbotInstance.IsOgamedInManualMode()) {
					var retry = ManualModePause.RetryDelay(TimeSpan.FromSeconds(ManualModeTimeoutSeconds()), Random.Shared);
					if (!_manualModeLogged) {
						DoLog(LogLevel.Information, $"Manual mode is on in the game: {GetWorkerName()} pauses and checks again in {retry.TotalSeconds:0}s.");
						_manualModeLogged = true;
					}
					ChangeWorkerPeriod(retry);
					return;
				}
				_manualModeLogged = false;

				LastExecutionStart = DateTime.UtcNow;
				await Execute();
				LastExecutionEnd = DateTime.UtcNow;

				if (Period != Timeout.InfiniteTimeSpan) {
					if (LogNextExecution) {
						DoLog(LogLevel.Information, $"Next {GetWorkerName()} execution in {Period}");
					}
				}
				else {
					DoLog(LogLevel.Information, $"{GetWorkerName()} Stopped.");
				}
				
			} catch(OperationCanceledException) {
				// OK
			} finally {
				ReleaseWorker();
			}
		}

		private int ManualModeTimeoutSeconds() =>
			SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.General, "ManualModeTimeout") ? (int) _tbotInstance.InstanceSettings.General.ManualModeTimeout : 30;

		private void RemoveAllTimers() {
			foreach (var tim in timers) {
				DoLog(LogLevel.Information, $"Deleting timer \"{tim.Key}\" for worker \"{GetWorkerName()}\"");
				tim.Value.Dispose();
			}
			timers.Clear();
		}
	}
}
