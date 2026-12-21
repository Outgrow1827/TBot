using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Newtonsoft.Json.Linq;
using Tbot.Common.Extensions;
using Tbot.Common.Settings;
using Tbot.Exceptions;
using Tbot.Helpers;
using Tbot.Includes;
using Tbot.Workers;
using Tbot.Workers.Brain;
using TBot.Common.Logging;
using TBot.Model;
using TBot.Ogame.Infrastructure;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Exceptions;
using TBot.Ogame.Infrastructure.Models;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using static System.Reflection.Metadata.BlobBuilder;

namespace Tbot.Services {
	// Lifecycle, features, settings and profiles part of TBotMain; moved out without changing the logic.
	public partial class TBotMain {
		public async ValueTask DisposeAsync() {
			log(LogLevel.Information, LogSender.Tbot, "Deinitializing instance...");

			if (settingsWatcher != null) {
				settingsWatcher.deinitWatch();
				settingsWatcher = null;
			}

			if (telegramMessenger != null) {
				log(LogLevel.Information, LogSender.Tbot, "Removing instance from telegram...");
				await telegramMessenger.RemoveTBotInstance(this);
			}

			// Deinitialize workers
			List<Task> deInitTasks = new();
			foreach (var worker in workers) {
				log(LogLevel.Information, LogSender.Tbot, $"Deinitializing worker {worker.Value.GetWorkerName()}");

				deInitTasks.Add(worker.Value.StopWorker());
			}
			await Task.WhenAll(deInitTasks);
			deInitTasks.Clear();

			log(LogLevel.Information, LogSender.Tbot, "Deinitializing timers...");
			foreach (var entry in timers) {
				log(LogLevel.Information, LogSender.Tbot, $"Disposing timer \"{entry.Key}\"");
				entry.Value.Dispose();
			}
			timers.Clear();

			log(LogLevel.Information, LogSender.Tbot, "Deinitializing ogamed...");
			if (_ogameService != null) {
				if (loggedIn) {
					loggedIn = false;
					log(LogLevel.Information, LogSender.Tbot, "Logging out");
					await _ogameService.Logout();
				}

				log(LogLevel.Information, LogSender.Tbot, "Killing ogamed instance");
				_ogameService.KillOgamedExecutable();
			}

			log(LogLevel.Information, LogSender.Tbot, "Deinitialization completed");
		}

		public bool Equals(TBotMain other) {
			if (other == null)
				return false;
			return object.ReferenceEquals(this, other);
		}

		public override string ToString() {
			if (loggedIn && (userData.userInfo != null) && (userData.serverData != null))
				return $"{userData.userInfo.PlayerName}@{userData.serverData.Name}";
			else
				return $"{InstanceAlias}";
		}

		public void log(LogLevel logLevel, LogSender sender, string format) {
			_logger.WriteLog(logLevel, sender, $"[{ToString()}] {format}");
		}

		private async void InitializeFeatures() {
			// async void: an exception escaping here would be unobserved and can crash the process.
			try {
				foreach(var feat in Features.AllFeatures) {
					await InitializeFeature(feat);
				}
			} catch (Exception asyncVoidEx) {
				log(LogLevel.Error, LogSender.Tbot, $"Failed to initialize features: {asyncVoidEx.Message}");
			}
		}

		public async Task InitializeFeature(Feature feat) {
			if (feat == Feature.SleepMode) {
				return;// always enabled
			}
			long dueTime = feat switch {
				Feature.Defender => RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds),
				Feature.BrainAutobuildCargo => RandomizeHelper.CalcRandomInterval(IntervalType.AMinuteOrTwo),
				Feature.BrainAutobuildDefence => RandomizeHelper.CalcRandomInterval(IntervalType.AMinuteOrTwo),
				Feature.BrainAutoRepatriate => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds),
				Feature.BrainAutoMine => RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds),
				Feature.BrainLifeformAutoMine => RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds),
				Feature.BrainLifeformAutoResearch => RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds),
				Feature.BrainOfferOfTheDay => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds),
				Feature.BrainAutoResearch => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds),
				Feature.AutoFarm => RandomizeHelper.CalcRandomInterval(IntervalType.AMinuteOrTwo),
				Feature.Expeditions => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds),
				Feature.Harvest => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds),
				Feature.Colonize => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds),
				Feature.AutoDiscovery => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds),
				_ => RandomizeHelper.CalcRandomInterval(IntervalType.SomeSeconds)
			};

			// Its ok to add an infinite period time, since each worker will change its period accordingly after first execution
			if (workers.TryGetValue(feat, out var worker)) {
				worker.RestartWorker(cts.Token, Timeout.InfiniteTimeSpan, TimeSpan.FromMilliseconds(dueTime));
			} else {
				ITBotWorker newWorker = _workerFactory.InitializeWorker(feat, this, _tbotOgameBridge);
				if (newWorker != null) {
					workers.TryAdd(feat, newWorker);
					await newWorker.StartWorker(cts.Token, TimeSpan.FromMilliseconds(dueTime));
				} else {
					log(LogLevel.Warning, LogSender.Tbot, $"Cannot start worker for {feat.ToString()}");
				}
			}
		}

		public async Task StopFeature(Feature feat) {
			if (workers.TryGetValue(feat, out var worker)) {
				await worker.StopWorker();
			}
		}

		public bool IsFeatureRunning(Feature feat) {
			if (workers.TryGetValue(feat, out var worker)) {
				return worker.IsWorkerRunning();
			} else if (feat == Feature.SleepMode) {
				return true;    // Always running
			} else {
				return false;
			}
		}

		public async Task<bool> EditSettings(Celestial celestial = null, Feature feature = Feature.Null, string recall = "", int cargo = 0) {
			await Task.Delay(500, cts.Token);
			var file = await SettingsService.GetSettingsFileContents(Path.GetFullPath(InstanceSettingsPath));
			var jsonObj = new JObject();
			jsonObj = Newtonsoft.Json.JsonConvert.DeserializeObject<dynamic>(file);

			if (recall != "") {
				jsonObj["SleepMode"]["AutoFleetSave"]["Recall"] = Convert.ToBoolean(recall);
			}

			if (cargo > 0) {
				jsonObj["Expeditions"]["MinPrimaryToSend"] = (int) cargo;
			}

			if (celestial != null) {
				string type = "";
				if (celestial.Coordinate.Type == Celestials.Moon)
					type = "Moon" ?? "Planet";
				else
					type = "Planet";

				if (feature == Feature.BrainAutoMine || feature == Feature.Null) {
					jsonObj["Brain"]["Transports"]["Origin"]["Galaxy"] = (int) celestial.Coordinate.Galaxy;
					jsonObj["Brain"]["Transports"]["Origin"]["System"] = (int) celestial.Coordinate.System;
					jsonObj["Brain"]["Transports"]["Origin"]["Position"] = (int) celestial.Coordinate.Position;
					jsonObj["Brain"]["Transports"]["Origin"]["Type"] = type;
				}

				if (feature == Feature.BrainAutoResearch || feature == Feature.Null) {
					jsonObj["Brain"]["AutoResearch"]["Target"]["Galaxy"] = (int) celestial.Coordinate.Galaxy;
					jsonObj["Brain"]["AutoResearch"]["Target"]["System"] = (int) celestial.Coordinate.System;
					jsonObj["Brain"]["AutoResearch"]["Target"]["Position"] = (int) celestial.Coordinate.Position;
					jsonObj["Brain"]["AutoResearch"]["Target"]["Type"] = "Planet";

					jsonObj["Brain"]["Transports"]["Origin"]["Galaxy"] = (int) celestial.Coordinate.Galaxy;
					jsonObj["Brain"]["Transports"]["Origin"]["System"] = (int) celestial.Coordinate.System;
					jsonObj["Brain"]["Transports"]["Origin"]["Position"] = (int) celestial.Coordinate.Position;
					jsonObj["Brain"]["Transports"]["Origin"]["Type"] = type;
				}

				if (feature == Feature.BrainAutoRepatriate || feature == Feature.Null) {
					jsonObj["Brain"]["AutoRepatriate"]["Target"][0]["Galaxy"] = (int) celestial.Coordinate.Galaxy;
					jsonObj["Brain"]["AutoRepatriate"]["Target"][0]["System"] = (int) celestial.Coordinate.System;
					jsonObj["Brain"]["AutoRepatriate"]["Target"][0]["Position"] = (int) celestial.Coordinate.Position;
					jsonObj["Brain"]["AutoRepatriate"]["Target"][0]["Type"] = type;
				}

				if (feature == Feature.Expeditions || feature == Feature.Null) {
					jsonObj["Expeditions"]["Origin"][0]["Galaxy"] = (int) celestial.Coordinate.Galaxy;
					jsonObj["Expeditions"]["Origin"][0]["System"] = (int) celestial.Coordinate.System;
					jsonObj["Expeditions"]["Origin"][0]["Position"] = (int) celestial.Coordinate.Position;
					jsonObj["Expeditions"]["Origin"][0]["Type"] = type;
				}

				if (feature == Feature.AutoDiscovery || feature == Feature.Null) {
					jsonObj["AutoDiscovery"]["Origin"][0]["Galaxy"] = (int) celestial.Coordinate.Galaxy;
					jsonObj["AutoDiscovery"]["Origin"][0]["System"] = (int) celestial.Coordinate.System;
					jsonObj["AutoDiscovery"]["Origin"][0]["Position"] = (int) celestial.Coordinate.Position;
					jsonObj["AutoDiscovery"]["Origin"][0]["Type"] = type;
				}

				if (feature == Feature.Colonize || feature == Feature.Null) {
					jsonObj["AutoColonize"]["Origin"]["Galaxy"] = (int) celestial.Coordinate.Galaxy;
					jsonObj["AutoColonize"]["Origin"]["System"] = (int) celestial.Coordinate.System;
					jsonObj["AutoColonize"]["Origin"]["Position"] = (int) celestial.Coordinate.Position;
					jsonObj["AutoColonize"]["Origin"]["Type"] = "Planet";
				}
			}

			string output = Newtonsoft.Json.JsonConvert.SerializeObject(jsonObj, Newtonsoft.Json.Formatting.Indented);
			await SettingsService.WriteSettings(Path.GetFullPath(InstanceSettingsPath), output);

			return true;
		}

		public async Task WaitFeature() {
			List<Task> tasks = new List<Task>();
			List<SemaphoreSlim> semaphores = new List<SemaphoreSlim>();
			foreach (var feat in Features.AllFeatures) {
				ITBotWorker worker = _workerFactory.GetWorker(feat);
				if (worker != null) {
					var semaphore = worker.GetSemaphore();
					if (!semaphores.Contains(semaphore)) {
						tasks.Add(semaphore.WaitAsync()); //Avoid waiting the same semaphore more than once (Brain)
						semaphores.Add(semaphore);
					}
				}
			}
			await Task.WhenAll(
				tasks.ToArray()
			);
		}

		public void releaseFeature() {
			foreach (var feat in Features.AllFeatures) {
				ITBotWorker worker = _workerFactory.GetWorker(feat);
				if (worker != null) {
					worker.ReleaseWorker();
				}
			}
		}
		private DateTime _lastReloadFinished = DateTime.MinValue;
		private async void OnSettingsChanged() {
			DateTime onSettingsLaunched = DateTime.Now;
			await _settingsReloadSemaphore.WaitAsync();
			try {
				if (_lastReloadFinished > onSettingsLaunched) {
					return;
				}
				log(LogLevel.Information, LogSender.Tbot, "Settings file change detected! Waiting workers to complete ongoing activities...");

				// Wait on feature to be shut down
				cts.Cancel();
				// Stopped together: one after the other, a reload took minutes with many colonies.
				await Task.WhenAll(workers.Select(async worker => {
					log(LogLevel.Information, LogSender.Tbot, $"Stopping feature {worker.Key.ToString()}...");
					await worker.Value.StopWorker();
					log(LogLevel.Information, LogSender.Tbot, $"Feature {worker.Key.ToString()} stopped for settings reload!");
				}));

				log(LogLevel.Information, LogSender.Tbot, "Reloading Settings file");
				InstanceSettings = await SettingsService.GetSettings(InstanceSettingsPath);

				cts = new();
				// If wakeUp, then all features will be restored
				await HandleSleepModeAsync(null);
				_lastReloadFinished = DateTime.Now;
			}
			catch (Exception e) {
				// async void callback: an escaping exception has no caller to observe it and would crash the process, so it's absorbed and logged.
				log(LogLevel.Error, LogSender.Tbot, $"OnSettingsChanged exception: {e.Message}");
				log(LogLevel.Warning, LogSender.Tbot, $"Stacktrace: {e.StackTrace}");
			}
			finally {
				_settingsReloadSemaphore.Release();
			}

		}
		public async Task ListProfiles() {
			string profilesDir = Path.Combine(Path.GetDirectoryName(InstanceSettingsPath), "profiles");
			string profileList = "Available profiles:\n";
			if (Directory.Exists(profilesDir)) {
				var profileFiles = Directory.GetFiles(profilesDir, "*.json");
				log(LogLevel.Information, LogSender.Tbot, "Available profiles:");
				foreach (var profileFile in profileFiles) {
					profileList += $"- {Path.GetFileNameWithoutExtension(profileFile)}\n";
					log(LogLevel.Information, LogSender.Tbot, $"- {Path.GetFileNameWithoutExtension(profileFile)}");
				}
			} else {
				log(LogLevel.Warning, LogSender.Tbot, "Profiles directory not found.");
				profileList = "No profiles found.";
			}
			await SendTelegramMessage(profileList);
		}
		public async Task ListRunningProfiles() {
			List<string> profiles = userData.runningProfiles;
			if (profiles.Count <= 0 || profiles == null) {
				await SendTelegramMessage("No profile is currently running.");
				return;
			}
			string txt = profiles.Count > 1 ? "Profiles currently running:\n" : "Profile currently running:\n";
			foreach (var profile in profiles) {
				txt += $"- {profile}\n";
			}
			await SendTelegramMessage(txt);
		}
		public async Task LoadProfile(List<string> profileName) {
			for (int i = 0; i < profileName.Count; i++)
				profileName[i] = profileName[i].Trim();

			log(LogLevel.Information, LogSender.Tbot, "Loading profile detected !");
			await _settingsReloadSemaphore.WaitAsync();

			try {
				List<string> profilePath = new();
				for (int i = 0; i < profileName.Count; i++) {
					string pPath = Path.Combine(Path.GetDirectoryName(InstanceSettingsPath), "profiles", profileName[i] + ".json");
					profilePath.Add(pPath);
					if (!File.Exists(pPath)) {
						log(LogLevel.Warning, LogSender.Tbot, $"Profile {profileName[i]} not found in the profile folder, loading abandoned.");
						await SendTelegramMessage($"Profile {profileName[i]} not found in the profile folder, loading abandoned.");
						return;
					}
				}
				string txt = " "+ profileName.First();
				foreach (var p in profileName.Skip(1)) {
					txt += " + "+ p;
				}
				if (profilePath.Count > 1)
					log(LogLevel.Information, LogSender.Tbot, $"Loading profiles{txt}. Waiting workers to complete ongoing activities...");
				else
					log(LogLevel.Information, LogSender.Tbot, $"Loading profile{txt}. Waiting workers to complete ongoing activities...");
				
				cts.Cancel();
				// Stopped together: one after the other, a reload took minutes with many colonies.
				await Task.WhenAll(workers.Select(async worker => {
					log(LogLevel.Information, LogSender.Tbot, $"Stopping feature {worker.Key.ToString()}...");
					await worker.Value.StopWorker();
					log(LogLevel.Information, LogSender.Tbot, $"Feature {worker.Key.ToString()} stopped for settings reload!");
				}));

				InstanceSettings = await SettingsService.GetMergedSettings(InstanceSettingsPath, profilePath);

				if (profilePath.Count > 1) {
					log(LogLevel.Information, LogSender.Tbot, $"Profiles{txt} loaded successfully.");
					await SendTelegramMessage($"Profiles{txt} loaded successfully.");
				} else {
					log(LogLevel.Information, LogSender.Tbot, $"Profile{txt} loaded successfully.");
					await SendTelegramMessage($"Profile{txt} loaded successfully.");
				}
				userData.runningProfiles = profileName;

				_lastReloadFinished = DateTime.Now;
			} catch (Newtonsoft.Json.JsonException jsonEx) {
				log(LogLevel.Error, LogSender.Tbot, $"Invalid JSON Format: {jsonEx.Message}");
				await SendTelegramMessage($"Invalid JSON Format: {jsonEx.Message}");
			} catch (Exception e) {
				log(LogLevel.Warning, LogSender.Tbot, $"Exception: {e.Message}");
				log(LogLevel.Warning, LogSender.Tbot, $"Stacktrace: {e.StackTrace}");
				await SendTelegramMessage($"Error loading profile: refer to logs.");
			} finally {
				if (cts.IsCancellationRequested) {
					cts = new();
					// If wakeUp, then all features will be restored
					await HandleSleepModeAsync(null);
				}
				_settingsReloadSemaphore.Release();
			}
		}
		public async Task ResetProfile() {

			log(LogLevel.Information, LogSender.Tbot, "Unloading profile detected! Waiting workers to complete ongoing activities...");
			await _settingsReloadSemaphore.WaitAsync();

			try {
				// Wait on feature to be shut down
				cts.Cancel();
				// Stopped together: one after the other, a reload took minutes with many colonies.
				await Task.WhenAll(workers.Select(async worker => {
					log(LogLevel.Information, LogSender.Tbot, $"Stopping feature {worker.Key.ToString()}...");
					await worker.Value.StopWorker();
					log(LogLevel.Information, LogSender.Tbot, $"Feature {worker.Key.ToString()} stopped for settings reload!");
				}));

				log(LogLevel.Information, LogSender.Tbot, "Loading origin settings file");
				await SendTelegramMessage($"Loading origin settings file");
				InstanceSettings = await SettingsService.GetSettings(InstanceSettingsPath);
				userData.runningProfiles = new List<string>();

				_lastReloadFinished = DateTime.Now;
			} catch (Exception e) {
				log(LogLevel.Warning, LogSender.Tbot, $"Exception: {e.Message}");
				log(LogLevel.Warning, LogSender.Tbot, $"Stacktrace: {e.StackTrace}");
				await SendTelegramMessage($"Error loading profile: refer to logs.");
			} finally {
				if (cts.IsCancellationRequested) {
					cts = new();
					// If wakeUp, then all features will be restored
					await HandleSleepModeAsync(null);
				}
				_settingsReloadSemaphore.Release();
			}
		}
	}
}
