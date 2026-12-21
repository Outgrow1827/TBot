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
	// Startup, credentials and initialization part of TBotMain; moved out without changing the logic.
	public partial class TBotMain {
		public IEnumerable<Tbot.Workers.ITBotWorker> GetAllWorkers() {
			foreach (var w in workers.Values) {
				yield return w;
				foreach (var cw in w.celestialWorkers.Values) {
					yield return cw;
				}
			}
		}


		public UserData userData = new();
		public TelegramUserData telegramUserData = new();

		public DateTime startTime = DateTime.UtcNow;
		public SettingsFileWatcher settingsWatcher = null;

		public event EventHandler OnError;

		public dynamic InstanceSettings { get; private set; }
		public string InstanceSettingsPath { get; private set; }
		public string InstanceAlias { get; private set; }
		public UserData UserData {
			set {
				userData = value;
			}
			get {
				return userData;
			}
		}
		public TelegramUserData TelegramUserData {
			set {
				telegramUserData = value;
			}
			get {
				return telegramUserData;
			}
		}
		public IOgameService OgamedInstance {
			get {
				return _ogameService;
			}
		}
		public ICalculationService HelperService {
			get {
				return _helpersService;
			}
		}
		public IFleetScheduler FleetScheduler {
			get {
				return _fleetScheduler;
			}
		}
		public IWorkerFactory WorkerFactory {
			get {
				return _workerFactory;
			}
		}

		public long SleepDuration { get; set; }
		public DateTime NextWakeUpTime { get; set; }

		public TBotMain(
			IOgameService ogameService,
			IFleetScheduler fleetScheduler,
			ICalculationService helpersService,
			IWorkerFactory workerFactory,
			ILoggerService<TBotMain> logger) {

			_ogameService = ogameService;
			_logger = logger;
			_helpersService = helpersService;
			_fleetScheduler = fleetScheduler;
			_workerFactory = workerFactory;
			_tbotOgameBridge = new TBotOgamedBridge(this, _ogameService);

			// Avoid circular dependency
			_fleetScheduler.SetTBotInstance(this);
			_fleetScheduler.SetTBotOgameBridge(_tbotOgameBridge);

			_ogameService.OnError += _ogameService_OnError;
		}

		private void _ogameService_OnError(object sender, EventArgs e) {
			log(LogLevel.Information, LogSender.Tbot, "Ogamed encountered an error.");
			if (OnError != null) {
				OnError(this, EventArgs.Empty);
			}
		}

		private Credentials GetCredentialsFromSettings() {
			return new() {
				Universe = ((string) InstanceSettings.Credentials.Universe).FirstCharToUpper(),
				Username = (string) InstanceSettings.Credentials.Email,
				Password = (string) InstanceSettings.Credentials.Password,
				Language = ((string) InstanceSettings.Credentials.Language).ToLower(),
				IsLobbyPioneers = (bool) InstanceSettings.Credentials.LobbyPioneers,
				BasicAuthUsername = (string) InstanceSettings.Credentials.BasicAuth.Username,
				BasicAuthPassword = (string) InstanceSettings.Credentials.BasicAuth.Password
			};
		}

		private Device GetDeviceFromSettings() {
			return new() {
				Name = ((string) InstanceSettings.Credentials.DeviceConf.Name),
				System = (string) InstanceSettings.Credentials.DeviceConf.System ?? "",
				Browser = (string) InstanceSettings.Credentials.DeviceConf.Browser ?? "",
				UserAgent = (string) InstanceSettings.Credentials.DeviceConf.UserAgent ?? "",
				Memory = (int) InstanceSettings.Credentials.DeviceConf.Memory,
				Concurrency = (int) InstanceSettings.Credentials.DeviceConf.Concurrency,
				Color = (int) InstanceSettings.Credentials.DeviceConf.Color,
				Width = (int) InstanceSettings.Credentials.DeviceConf.Width,
				Height = (int) InstanceSettings.Credentials.DeviceConf.Height,
				Timezone = (string) InstanceSettings.Credentials.DeviceConf.Timezone ?? "",
				Lang = (string) InstanceSettings.Credentials.DeviceConf.Lang ?? ""
			};
		}


		private async Task InitializeOgame() {
			string host = (string) InstanceSettings.General.Host ?? "localhost";
			string port = (string) InstanceSettings.General.Port ?? "8080";
			if (!_ogameService.IsPortAvailable(host, int.Parse(port))) {
				throw new Exception("Port " + port + " is not available");
			}

			string captchaKey = (string) InstanceSettings.General.CaptchaAPIKey ?? "";
			ProxySettings proxy = new();
			string cookiesPath = "cookies" + (string) InstanceSettings.Credentials.Email + ".txt";

			if ((bool) InstanceSettings.General.Proxy.Enabled && (string) InstanceSettings.General.Proxy.Address != "") {
				log(LogLevel.Information, LogSender.Tbot, "Initializing proxy");
				string proxyType = ((string) InstanceSettings.General.Proxy.Type).ToLower();
				string proxyAddress = (string) InstanceSettings.General.Proxy.Address;
				if (proxyType == "https") {
					proxyType = "http";
				}
				if (proxyType == "http" && proxyAddress.Contains(':') && !proxyAddress.StartsWith("http://")) {
					proxyAddress = "http://" + proxyAddress;
				}
				if (proxyType == "socks5" || proxyType == "http") {
					proxy.Enabled = (bool) InstanceSettings.General.Proxy.Enabled;
					proxy.Address = proxyAddress;
					proxy.Type = proxyType;
					proxy.Username = (string) InstanceSettings.General.Proxy.Username ?? "";
					proxy.Password = (string) InstanceSettings.General.Proxy.Password ?? "";
				} else {
					log(LogLevel.Warning, LogSender.Tbot, "Unable to initialize proxy: unsupported proxy type");
					log(LogLevel.Warning, LogSender.Tbot, "Press enter to continue");
				}
			}


			// General.AnonymizeLogs (default true) controls the masked debug\ copy of the log; process-wide, so it stays on while any instance wants it.
			bool anonymizeLogs = true;
			try {
				if (SettingsService.IsSettingSet(InstanceSettings.General, "AnonymizeLogs"))
					anonymizeLogs = (bool) InstanceSettings.General.AnonymizeLogs;
			} catch { }
			_anonymizeByInstance[InstanceAlias ?? ""] = anonymizeLogs;
			LoggerServiceSharedState.AnonymizeLogs = _anonymizeByInstance.Values.Any(v => v);
			try {
				LogAnonymizer.Register((string) InstanceSettings.Credentials.Universe, "[universe]");
				LogAnonymizer.Register((string) InstanceSettings.Credentials.Email, "[email]");
			} catch { }

			int manualModeTimeout = 30;
			try {
				if (SettingsService.IsSettingSet(InstanceSettings.General, "ManualModeTimeout"))
					manualModeTimeout = (int) InstanceSettings.General.ManualModeTimeout;
			} catch { }

			// HttpClientTimeoutSeconds is a separate setting from ManualModeTimeout (which is how long manual mode stays idle-locked).
			int httpClientTimeoutSeconds = 60;
			try {
				if (SettingsService.IsSettingSet(InstanceSettings.General, "HttpClientTimeoutSeconds"))
					httpClientTimeoutSeconds = (int) InstanceSettings.General.HttpClientTimeoutSeconds;
			} catch { }

			// Both values are logged so a json edit can be confirmed from the log alone.
			log(LogLevel.Information, LogSender.Tbot, $"General.ManualModeTimeout: {manualModeTimeout}s. General.HttpClientTimeoutSeconds: {httpClientTimeoutSeconds}s.");

			_ogameService.Initialize(GetCredentialsFromSettings(), GetDeviceFromSettings(), proxy, (string) host, int.Parse(port), (string) captchaKey, _telegramSolverBotToken, _telegramSolverChatId, manualModeTimeout, httpClientTimeoutSeconds);
			await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));
		}

		private LoginPauseSettings ReadLoginPauseSettings() {
			var result = new LoginPauseSettings();
			try {
				if (SettingsService.IsSettingSet(InstanceSettings.General, "LoginPause")) {
					var lp = InstanceSettings.General.LoginPause;
					if (SettingsService.IsSettingSet(lp, "Active")) result.Active = (bool) lp.Active;
				}
			} catch { }
			return result;
		}

		private async Task TrySetOgamedLoginPause(DateTime? untilUtc) {
			try {
				await _ogameService.SetLoginPause(untilUtc);
			} catch (Exception e) {
				log(LogLevel.Debug, LogSender.Tbot, $"Could not tell ogamed about the login pause: {e.Message}");
			}
		}

		private async Task NotifyLoginPause(LoginPauseTracker tracker, DateTime untilUtc) {
			if (!tracker.ShouldNotify(DateTime.UtcNow))
				return;
			try {
				await SendTelegramMessage($"Login failed {tracker.Failures} times in a row. Logins are paused until {untilUtc.ToLocalTime():HH:mm}. If a captcha is pending, solve it by hand on the ogamed page of this instance and restart TBot.");
			} catch (Exception e) {
				log(LogLevel.Debug, LogSender.Tbot, $"Login pause notice not sent: {e.Message}");
			}
		}

		// Returns false when there was no captcha to solve, so the login did not happen.
		private async Task<bool> ResolveCaptcha() {

			var captchaChallenge = await _ogameService.GetCaptchaChallenge();
			if (string.IsNullOrEmpty(captchaChallenge.Id)) {
				log(LogLevel.Warning, LogSender.Tbot, "No captcha found. Unable to login.");
				log(LogLevel.Warning, LogSender.Tbot, "Please check your credentials, language and universe name.");
				log(LogLevel.Warning, LogSender.Tbot, "If your credentials are correct try refreshing your IP address.");
				log(LogLevel.Warning, LogSender.Tbot, "If you are using a proxy, a VPN or hosting TBot on a VPS, be warned that Ogame blocks datacenters' IPs. You probably need a residential proxy.");
				return false;
			} else {
				log(LogLevel.Information, LogSender.Tbot, "Trying to solve captcha...");
				int answer = 0;
				if (captchaChallenge.Icons != "" && captchaChallenge.Question != "" && captchaChallenge.Icons != null && captchaChallenge.Question != null) {
					answer = OgameCaptchaSolver.GetCapcthaSolution(captchaChallenge.Icons, captchaChallenge.Question);
				}
				await _ogameService.SolveCaptcha(captchaChallenge.Id, answer);
				await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));
				await _ogameService.Login();
			}
			return true;
		}

		private async Task InitUserData() {
			userData.serverInfo = await _tbotOgameBridge.UpdateServerInfo();
			userData.serverData = await _tbotOgameBridge.UpdateServerData();
			userData.userInfo = await _tbotOgameBridge.UpdateUserInfo();
			userData.staff = await _tbotOgameBridge.UpdateStaff();
			userData.allianceClass = await _tbotOgameBridge.UpdateAllianceClass();

			var serverTime = await _tbotOgameBridge.GetDateTime();

			LogAnonymizer.Register(userData.userInfo.PlayerName, "[player]");

			log(LogLevel.Information, LogSender.Tbot, $"Server time: {serverTime.ToString()}");
			log(LogLevel.Information, LogSender.Tbot, $"Player name: {userData.userInfo.PlayerName}");
			log(LogLevel.Information, LogSender.Tbot, $"Player class: {userData.userInfo.Class.ToString()}");
			log(LogLevel.Information, LogSender.Tbot, $"Alliance class: {userData.allianceClass.ToString()}");
			log(LogLevel.Information, LogSender.Tbot, $"Player rank: {userData.userInfo.Rank.ToString()}");
			log(LogLevel.Information, LogSender.Tbot, $"Player points: {userData.userInfo.Points.ToString()}");
			log(LogLevel.Information, LogSender.Tbot, $"Player honour points: {userData.userInfo.HonourPoints.ToString()}");
		}

		public async Task Init(string settingPath,
			string alias,
			ITelegramMessenger telegramHandler,
			string telegramSolverBotToken = "",
			long telegramSolverChatId = 0) {

			InstanceSettingsPath = settingPath;
			InstanceAlias = alias;
			InstanceSettings = await SettingsService.GetSettings(settingPath);

			telegramMessenger = telegramHandler;
			_telegramSolverBotToken = telegramSolverBotToken;
			_telegramSolverChatId = telegramSolverChatId;
			try {
				await InitializeOgame();
			} catch (Exception e) {
				log(LogLevel.Error, LogSender.Tbot, $"Unable to start ogamed: {e.Message}");
				throw;
			}

			await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.LessThanASecond));

			var loginPauseSettings = ReadLoginPauseSettings();
			var loginPauseTracker = LoginPauseTracker.Load(Tbot.Workers.ResourceStatsStore.GetDatabaseFilePath(InstanceSettingsPath, InstanceAlias));
			if (loginPauseSettings.Active && loginPauseTracker.IsPaused(DateTime.UtcNow, out var pausedUntil)) {
				log(LogLevel.Warning, LogSender.Tbot, $"Login is paused until {pausedUntil.ToLocalTime()} after {loginPauseTracker.Failures} failed attempts in a row. Not trying again before that.");
				await NotifyLoginPause(loginPauseTracker, pausedUntil);
				await TrySetOgamedLoginPause(pausedUntil);
				throw new UnableToLoginException($"Login paused until {pausedUntil.ToLocalTime()}");
			}

			// An unreachable ogamed is a problem on this machine, not a refusal by the game server, so it does not count towards the login pause.
			bool localConnectionFailure = false;
			try {
				try {
					await _ogameService.Login();
				} catch (OgamedException oe) {
					log(LogLevel.Warning, LogSender.Tbot, $"Unable to login (\"{oe.Message}\"). Checking captcha...");
					bool loggedInAfterCaptcha;
					try {
						loggedInAfterCaptcha = await ResolveCaptcha();
					} catch (Exception ex) {
						localConnectionFailure = ex is System.Net.Http.HttpRequestException;
						log(LogLevel.Error, LogSender.Tbot, $"Unable to login after captcha. (\"{ex.Message}\")");
						throw new UnableToLoginException("Unable to login", ex);
					}
					// No captcha means the refusal is real (credentials, blocked account or IP): it has to count towards the login pause.
					if (!loggedInAfterCaptcha) {
						throw new UnableToLoginException("Unable to login", oe);
					}
				} catch (System.Net.Http.HttpRequestException hre) {
					try {
						if (!await ResolveCaptcha()) {
							throw new UnableToLoginException("Unable to login", hre);
						}
					} catch (Exception ex) {
						localConnectionFailure = ex is System.Net.Http.HttpRequestException;
						log(LogLevel.Error, LogSender.Tbot, $"Unable to login after captcha. (\"{ex.Message}\")");
						throw new UnableToLoginException("Unable to login", ex);
					}
				} catch (Exception e) {
					log(LogLevel.Error, LogSender.Tbot, $"Unable to login. (\"{e.Message}\")");
					throw new UnableToLoginException("Unable to login", e);
				}

			} catch (UnableToLoginException) when (localConnectionFailure) {
				log(LogLevel.Warning, LogSender.Tbot, "Login failed because ogamed could not be reached; not counted towards the login pause.");
				throw;
			} catch (UnableToLoginException) {
				var until = loginPauseTracker.RecordFailure(DateTime.UtcNow, loginPauseSettings);
				if (until.HasValue) {
					log(LogLevel.Warning, LogSender.Tbot, $"{loginPauseTracker.Failures} login failures in a row: pausing logins until {until.Value.ToLocalTime()}.");
					await NotifyLoginPause(loginPauseTracker, until.Value);
					await TrySetOgamedLoginPause(until.Value);
				}
				throw;
			}
			loginPauseTracker.RecordSuccess();
			await TrySetOgamedLoginPause(null);

			await Task.Delay(RandomizeHelper.CalcRandomInterval(IntervalType.AFewSeconds));

			loggedIn = true;
			log(LogLevel.Information, LogSender.Tbot, "Logged in!");			

			await InitUserData();

			var isVacationMode = await _ogameService.IsVacationMode();

			if (isVacationMode) {
				log(LogLevel.Warning, LogSender.Tbot, "Account in vacation mode");
				// The daily offer still works during vacation mode, unlike fleet/building actions, so it's worth one attempt.
				if ((bool) InstanceSettings.Brain.Active && (bool) InstanceSettings.Brain.BuyOfferOfTheDay.Active) {
					try {
						var offerStatus = await _ogameService.BuyOfferOfTheDay();
						log(LogLevel.Information, LogSender.Tbot, $"Offer of the day attempt while in vacation mode: {offerStatus}");
					} catch (Exception e) {
						log(LogLevel.Warning, LogSender.Tbot, $"Unable to buy offer of the day while in vacation mode: {e.Message}");
					}
				}
				// Stay logged in for ManualModeTimeout seconds so the account can be reached before the logout.
				var vacationWaitSeconds = SettingsService.IsSettingSet(InstanceSettings.General, "ManualModeTimeout") ? (int) InstanceSettings.General.ManualModeTimeout : 30;
				log(LogLevel.Information, LogSender.Tbot, $"Waiting {vacationWaitSeconds}s before logging out of vacation mode.");
				await Task.Delay(TimeSpan.FromSeconds(vacationWaitSeconds));
				loggedIn = false;
				await _ogameService.Logout();
				throw new AccountInVacationModeException("Account is in vacation mode");
			}

			if (telegramMessenger != null) {
				await telegramMessenger.AddTbotInstance(this, _tbotOgameBridge);
			}
			userData.lastDOIR = 0;
			userData.nextDOIR = 0;

			log(LogLevel.Information, LogSender.Tbot, "Initializing data...");
			userData.celestials = await _tbotOgameBridge.GetPlanets();
			userData.researches = await _tbotOgameBridge.UpdateResearches();
			userData.scheduledFleets = new();
			userData.farmTargets = new();
			userData.runningProfiles = new();

			if (userData.celestials.Count == 1) {
				await EditSettings(userData.celestials.First());
				InstanceSettings = await SettingsService.GetSettings(InstanceSettingsPath);
			}

			// SleepMode will know if features must be enabled or not
			InitializeSleepMode();

			// Up and running. Lets initialize notification for settings file
			settingsWatcher = new SettingsFileWatcher(OnSettingsChanged, InstanceSettingsPath);
		}

		private readonly ShortCache<bool> _manualModeCache = new(TimeSpan.FromSeconds(5));

		public async Task<bool> IsOgamedInManualMode() {
			try {
				return await _manualModeCache.Get(() => _ogameService.IsManualMode());
			} catch {
				return false;
			}
		}
	}
}
