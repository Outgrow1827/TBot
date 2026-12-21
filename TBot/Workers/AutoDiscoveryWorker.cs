using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using Tbot.Includes;
using Tbot.Services;
using TBot.Common.Logging;
using TBot.Model;
using TBot.Ogame.Infrastructure;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	public class AutoDiscoveryWorker : WorkerBase {
		private readonly IOgameService _ogameService;
		private readonly IFleetScheduler _fleetScheduler;
		private readonly ICalculationService _calculationService;
		private readonly ITBotOgamedBridge _tbotOgameBridge;
		private readonly AutoDiscoveryCursorStore _cursorStore;
		private readonly Dictionary<string, ArtifactStorageStateStore> _artifactStorageStores = new();

		private readonly Dictionary<string, DiscoveryCursorState> _originCursors = new();

		// Counts runs; the origin list starts one place later each run.
		private int _originTurn;

		private TBotDataCache _discoveryCache;

		private sealed class DiscoveryRunContext {
			public int FleetsToSend;
			public bool Stop;
			public int Skips;
			public int GlobalAttempts;
			public int MaxGlobalAttempts;
		}

		public AutoDiscoveryWorker(ITBotMain parentInstance,
			IOgameService ogameService,
			IFleetScheduler fleetScheduler,
			ICalculationService calculationService,
			ITBotOgamedBridge tbotOgameBridge) :
			base(parentInstance) {
			_ogameService = ogameService;
			_fleetScheduler = fleetScheduler;
			_calculationService = calculationService;
			_tbotOgameBridge = tbotOgameBridge;
			_cursorStore = new AutoDiscoveryCursorStore(
				$"autodiscovery_cursors_{_tbotInstance.InstanceAlias}.json");
		}

		// Artifact storage is per-celestial in-game, so the store is scoped per origin like the cursor store.
		private ArtifactStorageStateStore GetArtifactStorageStore(Celestial origin) {
			var key = OriginKey(origin);
			if (!_artifactStorageStores.TryGetValue(key, out var store)) {
				store = new ArtifactStorageStateStore($"{_tbotInstance.InstanceAlias}_{key.Replace(':', '_')}");
				_artifactStorageStores[key] = store;
			}
			return store;
		}

		private sealed class CoordinateComparer : IEqualityComparer<Coordinate> {
			public bool Equals(Coordinate x, Coordinate y) {
				if (ReferenceEquals(x, y)) return true;
				if (x is null || y is null) return false;
				return x.Galaxy == y.Galaxy && x.System == y.System && x.Position == y.Position && x.Type == y.Type;
			}

			public int GetHashCode(Coordinate obj) {
				if (obj is null) return 0;
				unchecked {
					int hash = 17;
					hash = hash * 31 + obj.Galaxy.GetHashCode();
					hash = hash * 31 + obj.System.GetHashCode();
					hash = hash * 31 + obj.Position.GetHashCode();
					hash = hash * 31 + obj.Type.GetHashCode();
					return hash;
				}
			}
		}

		private static readonly IEqualityComparer<Coordinate> _coordinateComparer = new CoordinateComparer();

		private void EnsureBlacklistInitialized() {
			if (_tbotInstance?.UserData == null) return;

			if (_tbotInstance.UserData.discoveryBlackList == null) {
				_tbotInstance.UserData.discoveryBlackList = new Dictionary<Coordinate, DateTime>(_coordinateComparer);
				return;
			}

			if (!ReferenceEquals(_tbotInstance.UserData.discoveryBlackList.Comparer, _coordinateComparer)) {
				var old = _tbotInstance.UserData.discoveryBlackList;
				var fresh = new Dictionary<Coordinate, DateTime>(_coordinateComparer);
				foreach (var kv in old) {

					if (fresh.TryGetValue(kv.Key, out var existing)) {
						if (kv.Value > existing) fresh[kv.Key] = kv.Value;
					} else {
						fresh[kv.Key] = kv.Value;
					}
				}
				_tbotInstance.UserData.discoveryBlackList = fresh;
			}
		}

		private void CleanupExpiredBlacklistAll(DateTime now) {
			if (_tbotInstance?.UserData?.discoveryBlackList == null) return;
			var toRemove = _tbotInstance.UserData.discoveryBlackList
				.Where(kv => kv.Value <= now)
				.Select(kv => kv.Key)
				.ToList();
			foreach (var k in toRemove)
				_tbotInstance.UserData.discoveryBlackList.Remove(k);
		}

		private bool IsBlacklistedAndActive(Coordinate c, DateTime now) {
			if (_tbotInstance?.UserData?.discoveryBlackList == null) return false;
			return _tbotInstance.UserData.discoveryBlackList.TryGetValue(c, out var until) && until > now;
		}

		private void UpsertBlacklist(Coordinate c, DateTime until) {
			if (_tbotInstance?.UserData?.discoveryBlackList == null) return;
			_tbotInstance.UserData.discoveryBlackList[c] = until;
		}

		private List<Celestial> GetConfiguredOrigins(List<Celestial> celestials) {
			var result = new List<Celestial>();
			if (celestials == null || celestials.Count == 0) return result;

			var originsCfg = _tbotInstance?.InstanceSettings?.AutoDiscovery?.Origin;
			if (originsCfg == null || originsCfg.Length == 0) {
				// No origin configured: any planet may send, richest first. Moons are left out.
				var cached = _tbotInstance.UserData.celestials;
				return AutoDiscoveryOriginPolicy.RichestPlanetsFirst(cached != null && cached.Count > 0 ? cached : celestials);
			}

			foreach (var o in originsCfg) {
				int galaxy = Convert.ToInt32(o.Galaxy);
				int system = Convert.ToInt32(o.System);
				int position = Convert.ToInt32(o.Position);
				string typeStr = Convert.ToString(o.Type) ?? "Planet";

				Celestials wantedType = Celestials.Planet;
				if (Enum.TryParse(typeStr, true, out Celestials parsed))
					wantedType = parsed;

				var found = celestials.FirstOrDefault(c =>
					c?.Coordinate != null &&
					c.Coordinate.Galaxy == galaxy &&
					c.Coordinate.System == system &&
					c.Coordinate.Position == position &&
					c.Coordinate.Type == wantedType
				);

				if (found != null)
					result.Add(found);
				else
					_tbotInstance.log(LogLevel.Warning, LogSender.AutoDiscovery,
						$"AutoDiscovery origin not found in user celestials: {galaxy}:{system}:{position} ({typeStr})");
			}

			return result;
		}

		private string OriginKey(Celestial origin) {

			return $"{origin.Coordinate.Galaxy}:{origin.Coordinate.System}:{origin.Coordinate.Position}:{origin.Coordinate.Type}";
		}

		private DiscoveryCursorState GetOrInitCursor(Celestial origin) {
			var key = OriginKey(origin);
			if (!_originCursors.TryGetValue(key, out var cursor) || cursor == null) {
				cursor = _cursorStore.Load(key, origin.Coordinate.System);
				_originCursors[key] = cursor;
			}

			int maxSystem = _tbotInstance.UserData.serverData.Systems;
			cursor.Normalize(origin.Coordinate.System, maxSystem);

			return cursor;
		}

		// The counter belongs to the account, but the game only prints it on the lifeform research page of a planet that has a lifeform.
		// A colony without one answers with a page that has no numbers, so the other planets are tried and the one that answers is remembered.
		private long? _artifactsCounterSourceId;

		private async Task<ArtifactsInfo> ReadArtifactsCounter(Celestial origin) {
			var candidates = new List<Celestial>();
			var remembered = _tbotInstance.UserData.celestials?.FirstOrDefault(c => c.ID == _artifactsCounterSourceId);
			if (remembered != null)
				candidates.Add(remembered);
			candidates.Add(origin);
			if (_tbotInstance.UserData.celestials != null)
				candidates.AddRange(_tbotInstance.UserData.celestials.Where(c => c.Coordinate?.Type == Celestials.Planet));

			Exception first = null;
			foreach (var candidate in candidates.GroupBy(c => c.ID).Select(g => g.First())) {
				try {
					var artifacts = await _ogameService.GetArtifacts(candidate);
					_artifactsCounterSourceId = candidate.ID;
					return artifacts;
				} catch (Exception e) {
					first ??= e;
				}
			}
			throw first ?? new InvalidOperationException("no planet available to read the artifacts counter");
		}

		private const int MaxSystemReadsPerOrigin = 5;

		// Steps from the origin's own system to the first system that is not known to be cooling down (unknown systems count as open).
		private int NearestEligibleSteps(Celestial origin) {
			int maxSystem = _tbotInstance.UserData.serverData.Systems;
			var walker = new DiscoveryCursorState(origin.Coordinate.System);
			walker.Normalize(origin.Coordinate.System, maxSystem);
			DateTime utcNow = DateTime.UtcNow;
			for (int step = 0; step < maxSystem; step++, walker.SkipSystem(walker.System, maxSystem)) {
				var next = _discoveryCache.GetSystemNextEligibleUtc(origin.Coordinate.Galaxy, walker.System);
				if (!next.HasValue || next.Value <= utcNow)
					return step;
			}
			return maxSystem;
		}

		private async Task<int> ProcessOneSystemForOrigin(
			Celestial origin,
			int discoveries,
			DiscoveryRunContext ctx) {

			if (origin?.Coordinate == null) return discoveries;
			if (discoveries <= 0 || ctx.FleetsToSend <= 0 || ctx.Stop) return discoveries;

			if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoDiscovery, "PauseWhenArtifactsAbove") && (bool) _tbotInstance.InstanceSettings.AutoDiscovery.PauseWhenArtifactsAbove) {
				// Pause/resume thresholds are percentages of the account's real artifact cap (artifacts.Max), with hysteresis so the state doesn't flap at the pause point.
				long stopAtPercent = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoDiscovery, "ArtifactsStorageStopAtPercent") ?
					(long) _tbotInstance.InstanceSettings.AutoDiscovery.ArtifactsStorageStopAtPercent : 100;
				long resumeBelowPercent = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoDiscovery, "ArtifactsStorageResumeBelowPercent") ?
					(long) _tbotInstance.InstanceSettings.AutoDiscovery.ArtifactsStorageResumeBelowPercent : 80;
				try {
					var artifacts = await ReadArtifactsCounter(origin);
					long stopAt = artifacts.Max * stopAtPercent / 100;
					long resumeBelow = artifacts.Max * resumeBelowPercent / 100;
					var artifactStorageStore = GetArtifactStorageStore(origin);
					var currentState = artifactStorageStore.Load();
					var nextState = ArtifactStoragePolicy.NextState(currentState, artifacts.Collected, stopAt, resumeBelow);
					if (nextState != currentState)
						artifactStorageStore.Save(nextState);
					if (nextState == ArtifactStorageState.Paused) {
						DoLog(LogLevel.Information, $"Pausing: artifacts storage is at {artifacts.Collected}/{artifacts.Max} ({stopAtPercent}% stop / {resumeBelowPercent}% resume).");
						return discoveries;
					}
				} catch (Exception e) {
					// Best-effort: a missing artifacts counter must not crash the worker, so the pause check is skipped instead.
					DoLog(LogLevel.Warning, $"Unable to check artifacts storage, proceeding without the pause check: {e.Message}");
				}
			}

			// The account-wide discovery cooldown can make every system report 0 positions for days, so checking it avoids scanning uselessly.
			try {
				var cooldown = await _ogameService.GetDiscoveryCooldown(origin);
				if (cooldown != null && !cooldown.Available) {
					var remaining = TimeSpan.FromSeconds(cooldown.CooldownSeconds);
					DoLog(LogLevel.Information, $"Skipping {origin.Coordinate}: AutoDiscovery is on cooldown for {remaining:d\\d\\ hh\\h\\ mm\\m} more.");
					return discoveries;
				}
			} catch (Exception e) {
				// Best-effort - a failure here shouldn't stop the worker from trying the normal
				// per-system scan below.
				DoLog(LogLevel.Debug, $"Unable to check discovery cooldown for {origin.Coordinate}: {e.Message}");
			}

			DateTime now = await _tbotOgameBridge.GetDateTime();
			DateTime utcNow = DateTime.UtcNow;
			_discoveryCache ??= await TBotDataCache.Load(_tbotInstance.InstanceSettingsPath, _tbotInstance.InstanceAlias);
			int maxSystem = _tbotInstance.UserData.serverData.Systems;
			bool randomize = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.AutoDiscovery, "RandomizeDestination") && (bool) _tbotInstance.InstanceSettings.AutoDiscovery.RandomizeDestination;

			// Nearest first: every run starts at the origin's own system and widens. A system the database knows to be cooling down costs no request.
			var walker = new DiscoveryCursorState(origin.Coordinate.System);
			walker.Normalize(origin.Coordinate.System, maxSystem);
			int reads = 0;
			for (int visited = 0; visited < maxSystem; visited++, walker.SkipSystem(walker.System, maxSystem)) {
				if (discoveries <= 0 || ctx.FleetsToSend <= 0 || ctx.Stop) break;
				int systemToDo = walker.System;
				var nextEligible = _discoveryCache.GetSystemNextEligibleUtc(origin.Coordinate.Galaxy, systemToDo);
				if (nextEligible.HasValue && nextEligible.Value > utcNow)
					continue;
				if (reads >= MaxSystemReadsPerOrigin)
					break;
				reads++;

				List<DiscoveryPosition> positions;
				try {
					positions = await _ogameService.GetDiscoveryPositions(origin, new Coordinate {
						Galaxy = origin.Coordinate.Galaxy,
						System = systemToDo,
						Position = 0,
						Type = Celestials.Planet
					});
				} catch (Exception e) {
					DoLog(LogLevel.Warning,
						$"System view failed for {origin.Coordinate.Galaxy}:{systemToDo}; no discovery positions will be probed this cycle: {e.Message}");
					return discoveries;
				}
				positions = (positions ?? new List<DiscoveryPosition>())
					.Where(p => p?.Coordinate != null && p.Coordinate.Galaxy == origin.Coordinate.Galaxy && p.Coordinate.System == systemToDo && p.Coordinate.Position >= 1 && p.Coordinate.Position <= 15)
					.ToList();
				// A position that cannot be sent yet is kept with at least one second, so only a "can send" position counts as open.
				_discoveryCache.RecordDiscoveryPositions(origin.Coordinate.Galaxy, systemToDo,
					positions.Select(p => (p.Coordinate.Position, p.Available ? 0L : Math.Max(1L, p.CooldownSeconds))), utcNow);

				var availablePositions = new HashSet<int>(positions.Where(p => p.Available).Select(p => p.Coordinate.Position));
				var blacklistedPositions = new HashSet<int>();
				for (int position = 1; position <= 15; position++) {
					var positionCoordinate = new Coordinate {
						Galaxy = origin.Coordinate.Galaxy,
						System = systemToDo,
						Position = position,
						Type = Celestials.Planet
					};
					if (IsBlacklistedAndActive(positionCoordinate, now))
						blacklistedPositions.Add(position);
				}

				var plannedPositions = DiscoverySystemPlanner.SelectAvailablePositions(
					availablePositions,
					1,
					blacklistedPositions,
					Math.Min(discoveries, ctx.FleetsToSend),
					randomize ? Random.Shared : null);

				DoLog(LogLevel.Debug,
					$"System {origin.Coordinate.Galaxy}:{systemToDo} reports {availablePositions.Count} available discovery positions; planned {plannedPositions.Count}.");

				if (plannedPositions.Count == 0)
					continue;

				foreach (int pos in plannedPositions) {
					if (discoveries <= 0 || ctx.FleetsToSend <= 0 || ctx.Stop) break;
					if (_tbotInstance.UserData.slots.Free <= (int)_tbotInstance.InstanceSettings.General.SlotsToLeaveFree) { ctx.Stop = true; break; }

					if (++ctx.GlobalAttempts > ctx.MaxGlobalAttempts) { ctx.Stop = true; break; }

					var dest = new Coordinate {
						Galaxy = origin.Coordinate.Galaxy,
						System = systemToDo,
						Position = pos,
						Type = Celestials.Planet
					};

					if (IsBlacklistedAndActive(dest, now)) {
						ctx.Skips++;
						continue;
					}

					var ok = await _ogameService.SendDiscovery(origin, dest);
					if (ok) {
						DoLog(LogLevel.Information, $"Discovery fleet sent to {dest} from {origin}.");
						discoveries--;
						ctx.FleetsToSend--;
					} else {
						DoLog(LogLevel.Warning, $"Failed to send discovery fleet to {dest} from {origin}.");
					}

					// Keep a failed or sent position out of the next planning pass; the next read of the system brings the game's own time.
					UpsertBlacklist(dest, now.AddDays(7));
					_discoveryCache.MarkDiscoverySent(origin.Coordinate.Galaxy, systemToDo, pos, utcNow.AddDays(7));
					_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
				}
			}

			return discoveries;
		}


		private long CalcFallbackIntervalMs() {
			return RandomizeHelper.CalcRandomInterval(
				(int)_tbotInstance.InstanceSettings.AutoDiscovery.CheckIntervalMin,
				(int)_tbotInstance.InstanceSettings.AutoDiscovery.CheckIntervalMax
			);
		}

		private long CalcNextIntervalFromDiscoveryFleetsOrFallback() {
			var discFleet = _tbotInstance.UserData.fleets
				.Where(f => f.Mission == Missions.Discovery && f.BackIn.HasValue)
				.OrderBy(f => f.BackIn.Value)
				.FirstOrDefault();

			if (discFleet == null) return CalcFallbackIntervalMs();

			long backInSec = discFleet.BackIn ?? 0;
			long interval = backInSec * 1000 + RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);
			if (interval <= 0) interval = RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);
			return interval;
		}

		protected override async Task Execute() {
			bool delay = false;
			bool stop = false;
			int skips = 0;

			try {
				DoLog(LogLevel.Information, $"Starting AutoDiscovery...");

				EnsureBlacklistInitialized();

				if (_tbotInstance.UserData.isSleeping) {
					stop = true;
					return;
				}

				if ((bool)_tbotInstance.InstanceSettings.SleepMode.Active) {
					DateTime.TryParse((string)_tbotInstance.InstanceSettings.SleepMode.GoToSleep, out DateTime goToSleep);
					DateTime.TryParse((string)_tbotInstance.InstanceSettings.SleepMode.WakeUp, out DateTime wakeUp);
					DateTime timeSleep = await _tbotOgameBridge.GetDateTime();
					if (GeneralHelper.ShouldSleep(timeSleep, goToSleep, wakeUp)) {
						DoLog(LogLevel.Warning, "Unable to send discovery fleet: bed time has passed");
						stop = true;
						return;
					}
				}

				DateTime now = await _tbotOgameBridge.GetDateTime();
				CleanupExpiredBlacklistAll(now);

				_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
				_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();

				List<RankSlotsPriority> rankSlotsPriority = new() {
					new RankSlotsPriority(Feature.BrainAutoMine, (int)_tbotInstance.InstanceSettings.General.SlotPriorityLevel.Brain,
						((bool)_tbotInstance.InstanceSettings.Brain.Active && (bool)_tbotInstance.InstanceSettings.Brain.Transports.Active &&
						((bool)_tbotInstance.InstanceSettings.Brain.AutoMine.Active || (bool)_tbotInstance.InstanceSettings.Brain.AutoResearch.Active ||
						 (bool)_tbotInstance.InstanceSettings.Brain.LifeformAutoMine.Active || (bool)_tbotInstance.InstanceSettings.Brain.LifeformAutoResearch.Active)),
						(int)_tbotInstance.InstanceSettings.Brain.Transports.MaxSlots,
						(int)_tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Transport)
					),
					new RankSlotsPriority(Feature.Expeditions, (int)_tbotInstance.InstanceSettings.General.SlotPriorityLevel.Expeditions,
						(bool)_tbotInstance.InstanceSettings.Expeditions.Active,
						(int)_tbotInstance.UserData.slots.ExpTotal,
						(int)_tbotInstance.UserData.slots.ExpInUse
					),
					new RankSlotsPriority(Feature.AutoFarm, (int)_tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoFarm,
						(bool)_tbotInstance.InstanceSettings.AutoFarm.Active,
						(int)_tbotInstance.InstanceSettings.AutoFarm.MaxSlots,
						(int)_tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Attack)
					),
					new RankSlotsPriority(Feature.Colonize, (int)_tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoColonize,
						(bool)_tbotInstance.InstanceSettings.AutoColonize.Active,
						(bool)_tbotInstance.InstanceSettings.AutoColonize.IntensiveResearch.Active ? (int)_tbotInstance.InstanceSettings.AutoColonize.IntensiveResearch.MaxSlots : 1,
						(int)_tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Colonize)
					),
					new RankSlotsPriority(Feature.AutoDiscovery, (int)_tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoDiscovery,
						(bool)_tbotInstance.InstanceSettings.AutoDiscovery.Active,
						(int)_tbotInstance.InstanceSettings.AutoDiscovery.MaxSlots,
						(int)_tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Discovery)
					),
					new RankSlotsPriority(Feature.Harvest, (int)_tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoHarvest,
						(bool)_tbotInstance.InstanceSettings.AutoHarvest.Active,
						(int)_tbotInstance.InstanceSettings.AutoHarvest.MaxSlots,
						(int)_tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Harvest)
					)
				};

				int fleetsToSend = _calculationService.CalcSlotsPriority(
					Feature.AutoDiscovery, rankSlotsPriority,
					_tbotInstance.UserData.slots, _tbotInstance.UserData.fleets,
					(int)_tbotInstance.InstanceSettings.General.SlotsToLeaveFree
				);

				if (fleetsToSend <= 0) {
					delay = true;
					return;
				}

				var celestials = await _ogameService.GetCelestials();
				var origins = GetConfiguredOrigins(celestials);

				if (origins == null || origins.Count == 0) {
					stop = true;
					DoLog(LogLevel.Warning, "Unable to parse AutoDiscovery origin.");
					return;
				}

				// OGame exposes discovery availability through the planet-scoped endpoint.
				// The returned count is account-wide, so query it once instead of asking
				// every configured origin and creating unnecessary activity.
				var availabilityOrigin = origins.FirstOrDefault(origin =>
					origin?.Coordinate?.Type == Celestials.Planet) ?? origins[0];
				int discoveries = await _ogameService.GetAvailableDiscoveries(availabilityOrigin);
				if (discoveries <= 0) {
					delay = true;
					DoLog(LogLevel.Information, "No discoveries available right now.");
					return;
				}

				var ctx = new DiscoveryRunContext {
					FleetsToSend = Math.Min(fleetsToSend, discoveries),
					Stop = false,
					Skips = 0,
					GlobalAttempts = 0,
					MaxGlobalAttempts = 600
				};

				// Each origin walks its own cursor outward from its own system, so its targets are the nearest ones; the origins take turns.
				_discoveryCache ??= await TBotDataCache.Load(_tbotInstance.InstanceSettingsPath, _tbotInstance.InstanceAlias);
				// The origin whose nearest open system is closest goes first; origins that tie take turns.
				var turnOrder = AutoDiscoveryOriginPolicy.OrderByNearest(
					AutoDiscoveryOriginPolicy.Rotate(origins.Where(o => o?.Coordinate != null).ToList(), _originTurn++), NearestEligibleSteps);
				int fleetsLeft = ctx.FleetsToSend;
				for (int i = 0; i < turnOrder.Count; i++) {
					if (ctx.Stop) break;
					if (fleetsLeft <= 0) break;
					var origin = turnOrder[i];

					DoLog(LogLevel.Information, $"Origin {origin}: nearest open system is {NearestEligibleSteps(origin)} steps away (discoveries={discoveries})");

					// An even share per origin; what one does not send stays for the next ones.
					int share = AutoDiscoveryOriginPolicy.Share(fleetsLeft, turnOrder.Count - i);
					ctx.FleetsToSend = share;
					discoveries = await ProcessOneSystemForOrigin(origin, discoveries, ctx);
					fleetsLeft -= share - ctx.FleetsToSend;
					ctx.FleetsToSend = fleetsLeft;

					fleetsToSend = ctx.FleetsToSend;
					stop = ctx.Stop;
					skips = ctx.Skips;
				}

				if (skips > 0)
					DoLog(LogLevel.Information, $"{skips} positions skipped (blacklisted)");

				_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();

				long interval = CalcNextIntervalFromDiscoveryFleetsOrFallback();
				DateTime time = await _tbotOgameBridge.GetDateTime();
				var nextTime = time.AddMilliseconds(interval);

				ChangeWorkerPeriod(interval);
				DoLog(LogLevel.Information, $"Next AutoDiscovery check at {nextTime.ToString()}");
				await _tbotOgameBridge.CheckCelestials();
		    	} catch (Exception e) {
				DoLog(LogLevel.Error, $"An error occured: {e.Message}");
				DoLog(LogLevel.Debug, e.StackTrace);
		    	} finally {
				if (stop) {
					DoLog(LogLevel.Information, $"Stopping feature.");
					await EndExecution();
				}

				if (delay) {
					DoLog(LogLevel.Information, $"Delaying...");
					var timeDelay = await _tbotOgameBridge.GetDateTime();
					_tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();

					long intervalDelay = CalcNextIntervalFromDiscoveryFleetsOrFallback();
					var newTimeDelay = timeDelay.AddMilliseconds(intervalDelay);

					ChangeWorkerPeriod(intervalDelay);
					DoLog(LogLevel.Information, $"Next AutoDiscovery check at {newTimeDelay.ToString()}");
				}

				await _tbotOgameBridge.CheckCelestials();
			}
		}

		public override bool IsWorkerEnabledBySettings() {
			try {
				return (bool)_tbotInstance.InstanceSettings.AutoDiscovery.Active;
			} catch (Exception) {
				return false;
			}
		}

		public override string GetWorkerName() {
			return "AutoDiscovery";
		}
		public override Feature GetFeature() {
			return Feature.AutoDiscovery;
		}

		public override LogSender GetLogSender() {
			return LogSender.AutoDiscovery;
		}
	}
}
