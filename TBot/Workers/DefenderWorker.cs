using System.IO;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TBot.Common.Logging;
using Tbot.Helpers;
using TBot.Model;
using Tbot.Services;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;
using Tbot.Includes;
using System.Timers;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	internal class DefenderWorker : WorkerBase {
		// Keyed by instance alias + attack ID, since attack IDs are only unique per universe and a bare int key let one account suppress another's reaction.
		private static readonly ConcurrentDictionary<string, DateTime> _handledAttackIds = new();
		private static readonly TimeSpan _handledAttackTtl = TimeSpan.FromMinutes(60);

		// Per attack-origin cooldown for the SpyWatch Telegram notification, so a player re-probing
		// repeatedly doesn't flood the chat.
		private readonly Dictionary<string, DateTime> _spyWatchNotifiedUntil = new();
		// Per (attacker, coordinate) cooldown for the actual counter-spy send - without this, a
		// player probing the same coordinate 10x in a row would dumb-fire 10 counter-spy waves back.
		private readonly Dictionary<string, DateTime> _spyBackSentUntil = new();

		private readonly IFleetScheduler _fleetScheduler;
		private readonly IOgameService _ogameService;
		private readonly ITBotOgamedBridge _tbotOgameBridge;
		public DefenderWorker(ITBotMain parentInstance,
			IOgameService ogameService,
			IFleetScheduler fleetScheduler,
			ITBotOgamedBridge tbotOgameBridge)
			: base(parentInstance) {
			_fleetScheduler = fleetScheduler;
			_ogameService = ogameService;
			_tbotOgameBridge = tbotOgameBridge;
		}

		protected override async Task Execute() {
			try {
				DoLog(LogLevel.Information, "Checking attacks...");

				if (!UseCurrentCelestial) await FakeActivity();
				if (!UseCurrentCelestial) _tbotInstance.UserData.fleets = await _fleetScheduler.UpdateFleets();
				await _fleetScheduler.ReconcilePendingRecalls();
				bool isUnderAttack = await _ogameService.IsUnderAttack();
				DateTime time = await _tbotOgameBridge.GetDateTime();
				if (isUnderAttack) {
					DoLog(LogLevel.Warning, "ENEMY ACTIVITY!!!");
					_tbotInstance.UserData.attacks = await _ogameService.GetAttacks() ?? new List<AttackerFleet>();
						// Forget postponed saves and alert marks for attacks that are no longer listed.
						var activeKeys = _tbotInstance.UserData.attacks.Select(a => $"{_tbotInstance.InstanceAlias}:{a.ID}").ToHashSet();
						foreach (var key in _pendingFleetSaves.Keys.Where(k => !activeKeys.Contains(k)).ToArray()) {
							_pendingFleetSaves.TryRemove(key, out _);
							DoLog(LogLevel.Information, $"Delayed fleetsave cancelled: {key} is no longer listed.");
						}
						var activeIds = _tbotInstance.UserData.attacks.Select(a => a.ID).ToHashSet();
						foreach (var id in _notifiedAttackIds.Keys.Where(i => !activeIds.Contains(i)).ToArray()) {
							_notifiedAttackIds.TryRemove(id, out _);
						}
					foreach (var id in _fleetSaveFailures.Keys.Where(i => !_tbotInstance.UserData.attacks.Any(a => a.ID == i)).ToArray()) {
						_fleetSaveFailures.TryRemove(id, out _);
					}
					StartAlarmIfNeeded(_tbotInstance.UserData.attacks.Select(a => a.ID).ToList());
					foreach (AttackerFleet attack in _tbotInstance.UserData.attacks.OrderBy(a => a.ArriveIn)) {
						await HandleAttack(attack);
					}
				} else {
					DoLog(LogLevel.Information, "Your empire is safe");
				}
				long interval = RandomizeHelper.CalcRandomInterval((int) _tbotInstance.InstanceSettings.Defender.CheckIntervalMin, (int) _tbotInstance.InstanceSettings.Defender.CheckIntervalMax);
				if (interval <= 0)
					interval = RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);

				DateTime newTime = time.AddMilliseconds(interval);
				ChangeWorkerPeriod(TimeSpan.FromMilliseconds(interval));
				DoLog(LogLevel.Information, $"Next check at {newTime.ToString()}");
				if (!UseCurrentCelestial) await _tbotOgameBridge.CheckCelestials();
			} catch (Exception e) {
				DoLog(LogLevel.Warning, $"An error has occurred while checking for attacks: {e.Message}");
				DoLog(LogLevel.Warning, $"Stacktrace: {e.StackTrace}");
				DateTime time = await _tbotOgameBridge.GetDateTime();
				long interval = RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds);
				DateTime newTime = time.AddMilliseconds(interval);
				ChangeWorkerPeriod(TimeSpan.FromMilliseconds(interval));
				DoLog(LogLevel.Information, $"Next check at {newTime.ToString()}");
				if (!UseCurrentCelestial) await _tbotOgameBridge.CheckCelestials();
			} finally {

			}
		}
		// One extra check per delayed attack, so a late periodic check can never leave the fleetsave to the last seconds.
		private readonly ConcurrentDictionary<int, bool> _scheduledChecks = new();
		// Attacks whose fleetsave was postponed, keyed like _handledAttackIds. Not a "handled" mark.
		private readonly ConcurrentDictionary<string, bool> _pendingFleetSaves = new();
		// Attacks already announced. The scheduled pre-impact check re-enters HandleAttack; alerts and messages to the attacker must go out once.
		private readonly ConcurrentDictionary<int, bool> _notifiedAttackIds = new();
		// Routine checks read the empire event list, which needs no cp. Off when the key is absent, so existing installs keep their behaviour.
		private bool UseCurrentCelestial {
			get {
				dynamic defender = _tbotInstance.InstanceSettings.Defender;
				if (!SettingsService.IsSettingSet(defender, "UseCurrentCelestial"))
					return false;
				object raw = defender["UseCurrentCelestial"];
				return SettingFlag.Read(raw, false).Value;
			}
		}

		// Settings are hand-edited JSON: "true" or "yes" where a boolean belongs must not throw, or HandleAttack sends no fleetsave at all.
		private bool AutofleetFlag(string name, bool fallback) {
			dynamic autofleet = _tbotInstance.InstanceSettings.Defender.Autofleet;
			if (!SettingsService.IsSettingSet(autofleet, name))
				return fallback;
			object raw = autofleet[name];
			var result = SettingFlag.Read(raw, fallback);
			if (result.Problem != null)
				DoLog(LogLevel.Warning, $"Defender.Autofleet.{name}: {result.Problem}; using {fallback}.");
			return result.Value;
		}

		// Failed fleetsave attempts per attack, for the log only; FleetSaveRetryPolicy decides by time left.
		private readonly ConcurrentDictionary<int, int> _fleetSaveFailures = new();

		private void ScheduleRetryCheck(int attackId, int seconds) {
			_ = Task.Run(async () => {
				try {
					await Task.Delay(TimeSpan.FromSeconds(seconds), _ct);
					await WaitWorker();
					try {
						await Execute();
					} finally {
						ReleaseWorker();
					}
				} catch (OperationCanceledException) {
				} catch (Exception e) {
					DoLog(LogLevel.Warning, $"Fleetsave retry check for attack {attackId} failed: {e.Message}");
				}
			}, _ct);
		}

		private void ScheduleCheckBeforeImpact(int attackId, int arriveIn) {
			if (!_scheduledChecks.TryAdd(attackId, true))
				return;
			int lead = FleetSaveRecheck.ScheduledCheckLeadSeconds(Random.Shared);
			int wait = Math.Max(0, arriveIn - lead);
			DoLog(LogLevel.Information, $"Extra Defender check scheduled in {wait}s, about {lead}s before the impact.");
			_ = Task.Run(async () => {
				try {
					await Task.Delay(TimeSpan.FromSeconds(wait), _ct);
					_scheduledChecks.TryRemove(attackId, out _);
					await WaitWorker();
					try {
						await Execute();
					} finally {
						ReleaseWorker();
					}
				} catch (OperationCanceledException) {
				} catch (Exception e) {
					_scheduledChecks.TryRemove(attackId, out _);
					DoLog(LogLevel.Warning, $"Extra Defender check failed: {e.Message}");
				}
			}, _ct);
		}

		// One more look at the attack list right before acting. A failed or slow query keeps the plan; a cancellation counts only when two queries, two seconds apart, agree.
		private async Task<(bool Canceled, int ArriveIn)> RecheckAttack(AttackerFleet attack) {
			var first = await QueryAttacks();
			var result = FleetSaveRecheck.Resolve(attack, first.Fresh, first.Failed, first.StillUnderAttack);
			if (!result.Canceled)
				return result;
			await Task.Delay(TimeSpan.FromSeconds(2), _ct);
			var second = await QueryAttacks();
			var confirmation = FleetSaveRecheck.Resolve(attack, second.Fresh, second.Failed, second.StillUnderAttack);
			return confirmation.Canceled ? confirmation : (false, confirmation.ArriveIn);
		}

		private async Task<(List<AttackerFleet> Fresh, bool Failed, bool StillUnderAttack)> QueryAttacks() {
			try {
				var query = Task.Run(async () => (Attacks: await _ogameService.GetAttacks(), UnderAttack: await _ogameService.IsUnderAttack()));
				if (await Task.WhenAny(query, Task.Delay(TimeSpan.FromSeconds(4))) == query) {
					var result = await query;
					return (result.Attacks, false, result.UnderAttack);
				}
			} catch (Exception e) {
				DoLog(LogLevel.Debug, $"Recheck of the attack list failed, keeping the plan: {e.Message}");
			}
			return (null, true, true);
		}

		private readonly AlarmSilencer _alarmSilencer = new();
		private Task _alarmTask = Task.CompletedTask;
		private volatile List<int> _alarmFleetIds = new();

		// Runs beside the attack handling: the sound repeats for up to Alarm.MaxSeconds and must never delay the fleetsave.
		private void StartAlarmIfNeeded(List<int> fleetIds) {
			var alarm = _tbotInstance.InstanceSettings.Defender.Alarm;
			if (!(bool) alarm.Active)
				return;
			_alarmFleetIds = fleetIds;
			_alarmSilencer.Prune(fleetIds);
			if (!_alarmSilencer.ShouldPlay(fleetIds) || !_alarmTask.IsCompleted)
				return;

			string soundFile = SettingsService.IsSettingSet(alarm, "SoundFile") ? (string) alarm.SoundFile : "";
			bool allowSilence = true;
			int maxSeconds = SettingsService.GetSetting(alarm, "MaxSeconds", 300);
			if (maxSeconds < 1)
				maxSeconds = 300;
			_alarmTask = Task.Run(async () => {
				try {
					var path = AlarmPlayer.ResolvePath(soundFile);
					if (path != null && !File.Exists(path)) {
						DoLog(LogLevel.Warning, $"Alarm sound file not found: {path}. Using the beep instead.");
						path = null;
					}
					if (allowSilence)
						{
								TelegramAlarmSilence.Consume(_tbotInstance.InstanceAlias);
								await _ogameService.ConsumeAlarmSilence(); // drops a click made while no alarm was sounding
							}
					bool fileFailed = false;
					Func<CancellationToken, Task> playOnce = async token => {
						if (path != null && !fileFailed) {
							if (await AlarmPlayer.PlayFileOnce(path, token))
								return;
							fileFailed = true;
							DoLog(LogLevel.Warning, "No audio player available for the alarm sound file (needs PowerShell, afplay, mpg123 or ffplay). Using the beep instead.");
						}
						await AlarmPlayer.BeepOnce(token);
					};
					bool silenced = await AlarmLoop.Run(playOnce, allowSilence ? async () => TelegramAlarmSilence.Consume(_tbotInstance.InstanceAlias) || await _ogameService.ConsumeAlarmSilence() : null, maxSeconds, TimeSpan.FromSeconds(1), _ct);
					if (silenced) {
						_alarmSilencer.SilenceAll(_alarmFleetIds);
						DoLog(LogLevel.Information, "Alarm silenced for the current attack.");
					}
				} catch (Exception e) {
					DoLog(LogLevel.Warning, $"Alarm failed: {e.Message}");
				}
			}, _ct);
		}

		protected override bool PausesInManualMode => false;

		public override bool IsWorkerEnabledBySettings() {
			try {
				return (bool) _tbotInstance.InstanceSettings.Defender.Active;
			} catch (Exception) {
				return false;
			}
		}
		public override string GetWorkerName() {
			return "Defender";
		}
		public override Feature GetFeature() {
			return Feature.Defender;
		}

		public override LogSender GetLogSender() {
			return LogSender.Defender;
		}


		private async Task FakeActivity() {

			Celestial celestial;
			Celestial randomCelestial;
			var randomActivity = (bool) _tbotInstance.InstanceSettings.Defender.RandomActivity;

			if (randomActivity == false) {
				celestial = _tbotInstance.UserData.celestials
				.Unique()
				.Where(c => c.Coordinate.Galaxy == (int) _tbotInstance.InstanceSettings.Defender.Home.Galaxy)
				.Where(c => c.Coordinate.System == (int) _tbotInstance.InstanceSettings.Defender.Home.System)
				.Where(c => c.Coordinate.Position == (int) _tbotInstance.InstanceSettings.Defender.Home.Position)
				.Where(c => c.Coordinate.Type == Enum.Parse<Celestials>((string) _tbotInstance.InstanceSettings.Defender.Home.Type))
				.SingleOrDefault() ?? new() { ID = 0 };

				if (celestial.ID != 0) {
					DoLog(LogLevel.Information, $"Check from Home {celestial.Coordinate}");
					celestial = await _tbotOgameBridge.UpdatePlanet(celestial, UpdateTypes.Defences);
				}
			} else {
				randomCelestial = _tbotInstance.UserData.celestials.Shuffle().FirstOrDefault() ?? new() { ID = 0 };

				if (randomCelestial.ID != 0) {
					DoLog(LogLevel.Information, $"Check from Random Celestial");
					randomCelestial = await _tbotOgameBridge.UpdatePlanet(randomCelestial, UpdateTypes.Defences);
				}
			}
			return;
		}

		// Notifies by Telegram when someone spies us, with a per-origin cooldown so repeated probing doesn't flood the chat.
		private async Task NotifySpyWatch(AttackerFleet attack) {
			if (!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender, "SpyWatch") ||
				!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender.SpyWatch, "Active") ||
				!(bool) _tbotInstance.InstanceSettings.Defender.SpyWatch.Active)
				return;

			string originKey = attack.Origin?.ToString() ?? attack.AttackerID.ToString();
			DateTime now = DateTime.UtcNow;
			if (_spyWatchNotifiedUntil.TryGetValue(originKey, out DateTime notifiedUntil) && now < notifiedUntil)
				return;

			int cooldownMinutes = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender.SpyWatch, "CooldownMinutes")
				? (int) _tbotInstance.InstanceSettings.Defender.SpyWatch.CooldownMinutes : 30;
			_spyWatchNotifiedUntil[originKey] = now.AddMinutes(cooldownMinutes);

			await _tbotInstance.SendTelegramMessage($"Player {attack.AttackerName} ({attack.AttackerID}) is spying your celestial {attack.Destination} from {attack.Origin}.");
		}

		// Spies back at every coordinate recorded for that attacker, including the sibling celestial at the same position, rate-limited per (player, coordinate).
		private async Task SpyBackAtOrigin(Celestial attackedCelestial, Coordinate origin, AttackerFleet attack) {
			_tbotInstance.UserData.slots = await _tbotOgameBridge.UpdateSlots();
			if (attackedCelestial.Ships.EspionageProbe == 0) {
				DoLog(LogLevel.Warning, "Could not spy attacker: no probes available.");
				return;
			}

			int probes = (int) _tbotInstance.InstanceSettings.Defender.SpyAttacker.Probes;
			int cooldownMinutes = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender.SpyAttacker, "CooldownMinutes")
				? (int) _tbotInstance.InstanceSettings.Defender.SpyAttacker.CooldownMinutes : 60;
			int maxKnownCoordinates = SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender.SpyAttacker, "MaxKnownCoordinates")
				? (int) _tbotInstance.InstanceSettings.Defender.SpyAttacker.MaxKnownCoordinates : 5;

			bool spyAllKnownCoordinates = !SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender.SpyAttacker, "SpyAllKnownCoordinates") ||
				(bool) _tbotInstance.InstanceSettings.Defender.SpyAttacker.SpyAllKnownCoordinates;

			var targets = new List<Coordinate> { origin };
			if (spyAllKnownCoordinates) {
				try {
					var playersDb = await PlayersDatabase.Load(_tbotInstance.InstanceSettingsPath, _tbotInstance.InstanceAlias);
					playersDb.RecordSighting(attack.AttackerID, attack.AttackerName, origin.ToRawString());
					await playersDb.Save();

					foreach (var known in playersDb.GetKnownCoordinates(attack.AttackerID, attack.AttackerName)) {
						if (Coordinate.TryParse(known, out Coordinate knownCoord) && !targets.Any(t => t.IsSame(knownCoord)))
							targets.Add(knownCoord);
					}
					if (targets.Count > maxKnownCoordinates) {
						DoLog(LogLevel.Debug, $"Counter-spy: {attack.AttackerName} has {targets.Count} known coordinates, capping to {maxKnownCoordinates} (origin always included).");
						targets = targets.Take(maxKnownCoordinates).ToList();
					}
				} catch (Exception e) {
					DoLog(LogLevel.Warning, $"Could not load known coordinates for {attack.AttackerName}, spying only the origin: {e.Message}");
				}
			}

			foreach (var target in targets) {
				string cooldownKey = $"{attack.AttackerID}:{target}";
				DateTime now = DateTime.UtcNow;
				if (_spyBackSentUntil.TryGetValue(cooldownKey, out DateTime sentUntil) && now < sentUntil) {
					DoLog(LogLevel.Debug, $"Counter-spy on {target} skipped: already spied within the last {cooldownMinutes}min.");
					continue;
				}
				_spyBackSentUntil[cooldownKey] = now.AddMinutes(cooldownMinutes);

				attackedCelestial = await _tbotOgameBridge.UpdatePlanet(attackedCelestial, UpdateTypes.Ships);
				await SendSpyProbes(attackedCelestial, target, probes);

				if (!spyAllKnownCoordinates)
					continue;

				try {
					var galaxyInfo = await _ogameService.GetGalaxyInfo(target.Galaxy, target.System);
					var targetPlanet = galaxyInfo?.Planets?.SingleOrDefault(p => p != null && p.Coordinate.Position == target.Position);
					Coordinate sibling = null;
					if (target.Type == Celestials.Planet && targetPlanet?.Moon != null) {
						sibling = new Coordinate(target.Galaxy, target.System, target.Position, Celestials.Moon);
					} else if (target.Type == Celestials.Moon && targetPlanet != null) {
						sibling = new Coordinate(target.Galaxy, target.System, target.Position, Celestials.Planet);
					}
					if (sibling != null && !targets.Any(t => t.IsSame(sibling))) {
						attackedCelestial = await _tbotOgameBridge.UpdatePlanet(attackedCelestial, UpdateTypes.Ships);
						await SendSpyProbes(attackedCelestial, sibling, probes);
					}
				} catch (Exception e) {
					DoLog(LogLevel.Debug, $"Could not check/spy sibling celestial of {target}: {e.Message}");
				}
			}
		}

		private async Task SendSpyProbes(Celestial origin, Coordinate destination, int probes) {
			if (origin.Ships.EspionageProbe < probes) {
				DoLog(LogLevel.Warning, $"Could not spy {destination.ToString()}: not enough probes available.");
				return;
			}
			try {
				Ships ships = new() { EspionageProbe = probes };
				int fleetId = await _fleetScheduler.SendFleet(origin, ships, destination, Missions.Spy, Speeds.HundredPercent, new Resources(), _tbotInstance.UserData.userInfo.Class, false, true);
				Fleet fleet = _tbotInstance.UserData.fleets.SingleOrDefault(fleet => fleet.ID == fleetId);
				if (fleet == null) {
					DoLog(LogLevel.Warning, $"SpyAttacker: SendFleet returned id={fleetId}, but fleet was not found in current fleet list (send may have failed or list not updated yet).");
				} else {
					DoLog(LogLevel.Information, $"Spying {destination.ToString()} from {origin.ToString()} with {probes} probes. Arrival at {fleet.ArrivalTime.ToString()}");
				}
			} catch (Exception e) {
				DoLog(LogLevel.Error, $"Could not spy {destination.ToString()}: an exception has occurred: {e.Message}");
				DoLog(LogLevel.Warning, $"Stacktrace: {e.StackTrace}");
			}
		}

		private async Task HandleAttack(AttackerFleet attack) {
			try {
				var nowUtc = DateTime.UtcNow;
				foreach (var kv in _handledAttackIds.ToArray()) {
					if (nowUtc - kv.Value > _handledAttackTtl)
						_handledAttackIds.TryRemove(kv.Key, out _);
				}
				string attackKey = $"{_tbotInstance.InstanceAlias}:{attack?.ID}";
				DateTime seenAt = default;
				bool seen = attack != null && attack.ID != 0 && _handledAttackIds.TryGetValue(attackKey, out seenAt);
				// A postponed save leaves a pending mark; this run takes it over and decides again.
				bool fleetSavePending = attack != null && _pendingFleetSaves.TryRemove(attackKey, out _);
				if (attack != null && attack.ID != 0 && AttackDuplicateGuard.ShouldSkip(seen, seenAt, nowUtc, _handledAttackTtl, fleetSavePending)) {
					DoLog(LogLevel.Information, $"Attack {attack.ID} already handled recently; skipping duplicate actions.");
					return;
				}
				if (attack != null && attack.ID != 0) {
					_handledAttackIds[$"{_tbotInstance.InstanceAlias}:{attack.ID}"] = nowUtc;
				}

			if (_tbotInstance.UserData.celestials.Count() == 0) {
				DateTime time = await _tbotOgameBridge.GetDateTime();
				long interval = RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds);
				DateTime newTime = time.AddMilliseconds(interval);
				ChangeWorkerPeriod(TimeSpan.FromMilliseconds(interval));
				DoLog(LogLevel.Warning, "Unable to handle attack at the moment: bot is still getting account info.");
				DoLog(LogLevel.Information,  $"Next check at {newTime.ToString()}");
				return;
			}

			bool firstSeen = _notifiedAttackIds.TryAdd(attack.ID, true);

				Celestial attackedCelestial = _tbotInstance.UserData.celestials.Unique().FirstOrDefault(planet => planet.HasCoords(attack.Destination));
			if (attackedCelestial == null) {
				DoLog(LogLevel.Warning, $"Unable to handle attack {attack.ID}: attacked celestial not found in account data.");
				return;
			}
			attackedCelestial = await _tbotOgameBridge.UpdatePlanet(attackedCelestial, UpdateTypes.Ships);
			try {
				if ((bool)_tbotInstance.InstanceSettings.Defender.IgnoreAttackIfIHave.Active) {
					attackedCelestial = await _tbotOgameBridge.UpdatePlanet(attackedCelestial, UpdateTypes.Resources);
				}
			} catch {
			}

			// Anti-Bashing: an attacker AutoFarm farmed before is a retaliator; AutoFarm never targets them again.
			try {
				var playersDb = await PlayersDatabase.Load(_tbotInstance.InstanceSettingsPath, _tbotInstance.InstanceAlias);
				var existing = playersDb.Get(attack.AttackerID, attack.AttackerName);
				if (existing != null && existing.TimesFarmedByUs > 0) {
					bool isNewlyBlacklisted = playersDb.RecordRetaliation(attack.AttackerID, attack.AttackerName);
					await playersDb.Save();
					if (isNewlyBlacklisted) {
						DoLog(LogLevel.Critical, $"Anti-Bashing: player {attack.AttackerName} ({attack.AttackerID}), farmed by us {existing.TimesFarmedByUs}x before, just retaliated. Blocked from AutoFarm permanently.");
						await _tbotInstance.SendTelegramMessage($"Anti-Bashing: {attack.AttackerName} retaliated after we farmed them {existing.TimesFarmedByUs}x. Blocked from AutoFarm permanently.");
					}
				}
			} catch (Exception e) {
				DoLog(LogLevel.Warning, $"Unable to check/update players database for Anti-Bashing: {e.Message}");
			}

			try {
				var wlObj = _tbotInstance.InstanceSettings.Defender.WhiteList;
				IEnumerable<long> whiteListIds = wlObj switch {
					long[] a => a,
					int[] a => a.Select(x => (long)x),
					IEnumerable<long> e => e,
					IEnumerable<int> e => e.Select(x => (long)x),
					_ => Enumerable.Empty<long>()
				};

				if (!whiteListIds.Any() && wlObj != null) {
					DoLog(LogLevel.Debug, $"Defender WhiteList present but unsupported type: {wlObj.GetType().FullName}");
				}

				foreach (var playerId in whiteListIds) {
					if (attack.AttackerID == playerId) {
						DoLog(LogLevel.Information, $"Attack {attack.ID.ToString()} skipped: attacker {attack.AttackerName} whitelisted.");
						return;
					}
				}
			} catch (Exception ex) {
				DoLog(LogLevel.Warning, $"An error has occurred while checking Defender WhiteList: {ex.Message}");
			}

			try {
				if (attack.MissionType == Missions.MissileAttack) {
					if ((bool) _tbotInstance.InstanceSettings.Defender.TelegramMessenger.Active) {
						if (firstSeen) await _tbotInstance.SendTelegramMessage($"Player {attack.AttackerName} ({attack.AttackerID}) is attacking your planet {attack.Destination.ToString()} with IPM!");
					}
					if (firstSeen) DoLog(LogLevel.Information, $"Player {attack.AttackerName} ({attack.AttackerID}) is attacking your planet {attack.Destination.ToString()} with IPM!");
					if (
						!SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender, "DefendFromMissiles") ||
						(SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender, "DefendFromMissiles") && (bool) _tbotInstance.InstanceSettings.Defender.DefendFromMissiles)
					) {
						Celestial defenderCelestial = attackedCelestial;
						if (attackedCelestial.Coordinate.Type == Celestials.Moon) {
							 defenderCelestial = _tbotInstance.UserData.celestials.Unique().SingleOrDefault(planet => planet.HasCoords(new Coordinate {
								 Galaxy = attackedCelestial.Coordinate.Galaxy,
								 System = attackedCelestial.Coordinate.System,
								 Position = attackedCelestial.Coordinate.Position,
								 Type = Celestials.Planet
							}));
						}
						if (defenderCelestial == null) {
							DoLog(LogLevel.Warning, $"Missile attack detected on {attack.Destination.ToString()} but planet celestial was not found in account data. Skipping missile defence.");
							return;
						}
						defenderCelestial = await _tbotOgameBridge.UpdatePlanet(defenderCelestial, UpdateTypes.Facilities);
						if (defenderCelestial.Facilities.MissileSilo >= 2) {
							defenderCelestial = await _tbotOgameBridge.UpdatePlanet(defenderCelestial, UpdateTypes.Defences);
							defenderCelestial = await _tbotOgameBridge.UpdatePlanet(defenderCelestial, UpdateTypes.Productions);
							if (defenderCelestial.Productions.Count == 0) {
								var availableSpace = (defenderCelestial.Facilities.MissileSilo * 10) - defenderCelestial.Defences.AntiBallisticMissiles - (2 * defenderCelestial.Defences.InterplanetaryMissiles);
								defenderCelestial = await _tbotOgameBridge.UpdatePlanet(defenderCelestial, UpdateTypes.Resources);
								if (availableSpace > 0) {
									DoLog(LogLevel.Information, $"Building {availableSpace} AntiBallisticMissiles on {defenderCelestial.ToString()}");
									await _ogameService.BuildDefences(defenderCelestial, Buildables.AntiBallisticMissiles, availableSpace);
								}
								else {
									DoLog(LogLevel.Information, $"Unable to build AntiBallisticMissiles on {defenderCelestial.ToString()}: there is no space");
								}
							}
							else {
								DoLog(LogLevel.Information, $"Unable to build AntiBallisticMissiles on {defenderCelestial.ToString()}: a production is ongoing");
							}
						}
						else {
							DoLog(LogLevel.Information, $"No MissileSilo level >= 2 on {defenderCelestial.ToString()}");
						}
					}
					return;
				}
				if (attack.Ships != null && _tbotInstance.UserData.researches.EspionageTechnology >= 8) {
					if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender, "IgnoreProbes") && (bool) _tbotInstance.InstanceSettings.Defender.IgnoreProbes && attack.IsOnlyProbes()) {
						if (attack.MissionType == Missions.Spy) {
							DoLog(LogLevel.Information, "Attacker sent only Probes! Espionage action skipped.");
							await NotifySpyWatch(attack);
							if ((bool) _tbotInstance.InstanceSettings.Defender.SpyAttacker.Active)
								await SpyBackAtOrigin(attackedCelestial, attack.Origin, attack);
						} else {
							DoLog(LogLevel.Information, $"Attack {attack.ID.ToString()} skipped: only Espionage Probes.");
						}

						return;
					}
					// A WeakAttackRatio of 0 would divide by zero and be swallowed by the catch around this block, so it falls back to 1 (not weak).
					int weakAttackRatio = Math.Max(1, (int) _tbotInstance.InstanceSettings.Defender.WeakAttackRatio);
					if (
						(bool) _tbotInstance.InstanceSettings.Defender.IgnoreWeakAttack &&
						attack.Ships.GetFleetPoints() < (attackedCelestial.Ships.GetFleetPoints() / weakAttackRatio)
					) {
						DoLog(LogLevel.Information, $"Attack {attack.ID.ToString()} skipped: weak attack.");
						return;
					}
				} else {
					DoLog(LogLevel.Information, "Unable to detect fleet composition.");
				}
				var ignoreAttackIfIHaveActive = (bool) _tbotInstance.InstanceSettings.Defender.IgnoreAttackIfIHave.Active;
				var totalResources = attackedCelestial.Resources?.TotalResources ?? 0;
				var fleetPoints = attackedCelestial.Ships?.GetFleetPoints() ?? 0;

				if (
					ignoreAttackIfIHaveActive &&
					totalResources < (long) _tbotInstance.InstanceSettings.Defender.IgnoreAttackIfIHave.MinResourcesToSave &&
					(fleetPoints * 1000) < (long) _tbotInstance.InstanceSettings.Defender.IgnoreAttackIfIHave.MinFleetToSave
				) {
					DoLog(LogLevel.Information, $"Attack {attack.ID.ToString()} skipped: it's not worth it.");
					return;
				}
			} catch {
				DoLog(LogLevel.Warning, "An error has occurred while checking attacker fleet composition");
			}

			if ((bool) _tbotInstance.InstanceSettings.Defender.TelegramMessenger.Active) {
				if (firstSeen) await _tbotInstance.SendTelegramMessage($"Player {attack.AttackerName} ({attack.AttackerID}) is attacking your planet {attack.Destination.ToString()} arriving at {attack.ArrivalTime.ToString()}");
				if (attack.Ships != null) { 
					await Task.Delay(1000, _ct);
					if (firstSeen) await _tbotInstance.SendTelegramMessage($"The attack is composed by: {attack.Ships.ToString()}");
				}
			}
			if (firstSeen) DoLog(LogLevel.Warning, $"Player {attack.AttackerName} ({attack.AttackerID}) is attacking your planet {attackedCelestial.ToString()} arriving at {attack.ArrivalTime.ToString()}");
			if (attack.Ships != null) {
				await Task.Delay(1000, _ct);
				if (firstSeen) DoLog(LogLevel.Warning, $"The attack is composed by: {attack.Ships.ToString()}");
			}

			if ((bool) _tbotInstance.InstanceSettings.Defender.SpyAttacker.Active && firstSeen) {
				await SpyBackAtOrigin(attackedCelestial, attack.Origin, attack);
			}

			if (firstSeen && (bool) _tbotInstance.InstanceSettings.Defender.MessageAttacker.Active) {
				try {
					if (attack.AttackerID != 0) {
						Random random = new();
						string[] messages = _tbotInstance.InstanceSettings.Defender.MessageAttacker.Messages;
						string message = messages.ToList().Shuffle().First();
						DoLog(LogLevel.Information, $"Sending message \"{message}\" to attacker {attack.AttackerName}");
						try {
							await _ogameService.SendMessage(attack.AttackerID, message);
							DoLog(LogLevel.Information, "Message succesfully sent.");
						} catch {
							DoLog(LogLevel.Warning, "Unable send message.");
						}
					} else {
						DoLog(LogLevel.Warning, "Unable send message.");
					}

				} catch (Exception e) {
					DoLog(LogLevel.Error, $"Could not message attacker: an exception has occurred: {e.Message}");
					DoLog(LogLevel.Warning, $"Stacktrace: {e.StackTrace}");
				}
			}

			if (AutofleetFlag("Active", false)) {
				var autofleet = _tbotInstance.InstanceSettings.Defender.Autofleet;
				int arriveIn = attack.ArriveIn;
				if (FleetSaveRecheck.ShouldRecheck(arriveIn)) {
					var recheck = await RecheckAttack(attack);
					if (recheck.Canceled) {
						DoLog(LogLevel.Warning, $"Attack {attack.ID} on {attack.Destination} is no longer listed (confirmed twice): no fleetsave.");
						return;
					}
					if (recheck.ArriveIn != attack.ArriveIn)
						DoLog(LogLevel.Information, $"Attack {attack.ID} impact time changed from {attack.ArriveIn}s to {recheck.ArriveIn}s.");
					arriveIn = recheck.ArriveIn;
				}
				int safetyMargin = FleetSaveRecheck.SafetyMarginSeconds(Random.Shared);
				if (AutofleetFlag("DelayFleetSaveIfImpactOccurLaterThanNextCheck", false)) {
					try {
					int intervalMax = (int) _tbotInstance.InstanceSettings.Defender.CheckIntervalMax;
					int delayThreshold = intervalMax * 60;
					if (SettingsService.IsSettingSet(_tbotInstance.InstanceSettings.Defender.Autofleet, "MaxDelayMinutes")) {
						int maxDelaySeconds = (int) _tbotInstance.InstanceSettings.Defender.Autofleet.MaxDelayMinutes * 60;
						if (maxDelaySeconds > 0 && delayThreshold > maxDelaySeconds) {
							DoLog(LogLevel.Information, $"Delay threshold ({delayThreshold}s) capped to MaxDelayMinutes ({maxDelaySeconds}s).");
							delayThreshold = maxDelaySeconds;
						}
					}
					DoLog(LogLevel.Warning, $"Attack arrives in {arriveIn} seconds, next check will be in {delayThreshold} seconds MAX (safety margin {safetyMargin}s)");
					if (FleetSaveRecheck.CanWaitForNextCheck(arriveIn, delayThreshold, safetyMargin)) {
							if ((bool) _tbotInstance.InstanceSettings.Defender.TelegramMessenger.Active)
								await _tbotInstance.SendTelegramMessage($"Delaying FleetSave on {attack.Destination.ToString()} arriving at {attack.ArrivalTime.ToString()}");
							DoLog(LogLevel.Warning, $"Delaying FleetSave on {attack.Destination.ToString()} arriving at {attack.ArrivalTime.ToString()}");
							_pendingFleetSaves[attackKey] = true;
							ScheduleCheckBeforeImpact(attack.ID, arriveIn);
							return;
						} else {
							if ((bool) _tbotInstance.InstanceSettings.Defender.TelegramMessenger.Active)
								await _tbotInstance.SendTelegramMessage($"To late to delay fleetsave: impact in {arriveIn} seconds, under the limite: {delayThreshold + safetyMargin} seconds MAX");
							DoLog(LogLevel.Warning, $"To late to delay fleetsave: impact in {arriveIn} seconds, under the limite: {delayThreshold + safetyMargin} seconds MAX");
						}
					} catch (Exception e) {
						DoLog(LogLevel.Error, $"Could not DELAY fleetsave: an exception has occurred: {e.Message}");
						DoLog(LogLevel.Warning, $"Stacktrace: {e.StackTrace}");
					}
				}
				try {
					var minFlightTime = arriveIn + (arriveIn / 100 * 30) + (RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds) / 1000);
					int fleetId = await _fleetScheduler.AutoFleetSaveWithResult(attackedCelestial, minFlightTime);
					if (fleetId > 0) {
						_pendingFleetSaves.TryRemove(attackKey, out _);
						_fleetSaveFailures.TryRemove(attack.ID, out _);
					} else {
						// Nothing left the planet. Keep the attack pending and retry on a timer while there is time left before impact.
						int failures = _fleetSaveFailures.AddOrUpdate(attack.ID, 1, (_, n) => n + 1);
						if (FleetSaveRetryPolicy.ShouldRetry(arriveIn)) {
							int retrySeconds = FleetSaveRetryPolicy.RetryIntervalSeconds(arriveIn);
							_handledAttackIds.TryRemove(attackKey, out _);
							_pendingFleetSaves[attackKey] = true;
							ScheduleRetryCheck(attack.ID, retrySeconds);
							DoLog(LogLevel.Warning, $"Fleetsave for attack {attack.ID} was not sent (attempt {failures}); retrying in {retrySeconds}s, {arriveIn}s before impact.");
						} else {
							_pendingFleetSaves.TryRemove(attackKey, out _);
							DoLog(LogLevel.Error, $"Fleetsave for attack {attack.ID} was not sent after {failures} attempt(s), {arriveIn}s before impact: too close to retry.");
						}
					}
				} catch (Exception e) {
					DoLog(LogLevel.Error, $"Could not fleetsave: an exception has occurred: {e.Message}");
					DoLog(LogLevel.Warning, $"Stacktrace: {e.StackTrace}");
				}
			}
			} catch (Exception e) {
				DoLog(LogLevel.Error, $"HandleAttack error for attack {attack?.ID}: {e.Message}");
				DoLog(LogLevel.Warning, $"Stacktrace: {e.StackTrace}");
			}
		}
	}
}