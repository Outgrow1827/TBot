using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Net.Sockets;
using System.Net;
using System.Threading;
using TBot.Ogame.Infrastructure.Models;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using RestSharp;
using Newtonsoft.Json;
using System.Text;
using TBot.Ogame.Infrastructure.Exceptions;
using TBot.Ogame.Infrastructure.Enums;
using Newtonsoft.Json.Linq;
using TBot.Common.Logging;
using System.Net.Http;
using Polly;
using Polly.Extensions.Http;
using Polly.Retry;

namespace TBot.Ogame.Infrastructure {
	// Ogamed process lifecycle part of OgameService; moved out without changing the logic.
	public partial class OgameService {
		public void Initialize(Credentials credentials,
				Device device,
				ProxySettings proxySettings,
				string host = "127.0.0.1",
				int port = 8080,
				string captchaKey = "",
				string telegramSolverBotToken = "",
				long telegramSolverChatId = 0,
				int manualModeTimeout = 30,
				int httpClientTimeoutSeconds = 60) {
			_credentials = credentials;
			_device = device;
			_host = host;
			_port = port;
			_captchaKey = captchaKey;
			_telegramSolverBotToken = telegramSolverBotToken;
			_telegramSolverChatId = telegramSolverChatId;
			_proxySettings = proxySettings;

			_username = credentials.Username;

			_ogamedProcess = ExecuteOgamedExecutable(credentials, device, host, port, captchaKey, proxySettings, telegramSolverBotToken, telegramSolverChatId, manualModeTimeout);

			_client = new HttpClient() {
				BaseAddress = new Uri($"http://{host}:{port}/"),
				// Ceiling only: each ogamed request gets its own random deadline between httpClientTimeoutSeconds and twice that (SendWithRandomTimeoutAsync).
				Timeout = TimeSpan.FromSeconds(httpClientTimeoutSeconds * 2)
			};
			_timeoutMinSeconds = Math.Max(1, httpClientTimeoutSeconds);
			if (credentials.BasicAuthUsername != "" && credentials.BasicAuthPassword != "") {
				_client.DefaultRequestHeaders.Authorization =
					new AuthenticationHeaderValue("Basic",
					Convert.ToBase64String(ASCIIEncoding.ASCII.GetBytes($"{credentials.BasicAuthUsername}:{credentials.BasicAuthPassword}")));
			}
		}

		public bool ValidatePrerequisites() {
			if (!File.Exists(Path.Combine(Path.GetFullPath(AppContext.BaseDirectory), GetExecutableName()))) {
				_logger.WriteLog(LogLevel.Error, LogSender.Main, $"\"{GetExecutableName()}\" not found. Cannot proceed...");
				return false;
			}
			return true;
		}

		public bool IsPortAvailable(string host, int port = 8080) {
			try {
				// Host is not needed. We need to bind locally
				IPAddress localAddr = IPAddress.Parse("127.0.0.1");
				var server = new TcpListener(localAddr, port);

				server.Start(); // Should raise exception if not available

				server.Stop();

				return true;
			} catch (Exception e) {
				_logger.WriteLog(LogLevel.Information, LogSender.OGameD, $"PortAvailable({port} Error: {e.Message}");
				return false;
			}
		}

		public string GetExecutableName() {
			return (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) ? "ogamed.exe" : "ogamed";
		}

		internal Process ExecuteOgamedExecutable(Credentials credentials, Device device, string host = "localhost", int port = 8080, string captchaKey = "", ProxySettings proxySettings = null, string telegramSolverBotToken = "", long telegramSolverChatId = 0, int manualModeTimeout = 30) {
			Process? ogameProc = null;
			try {
				// Pass credentials via environment variables, not CLI args, since process arguments
				// are visible to any other process/user on the machine.
				var envVars = new System.Collections.Generic.Dictionary<string, string> {
					["OGAMED_USERNAME"] = credentials.Username,
					["OGAMED_PASSWORD"] = credentials.Password,
				};

				string args = $"--universe=\"{credentials.Universe}\" --device-name={device.Name} --language={credentials.Language} --auto-login=false --port={port} --host=0.0.0.0 --manual-mode-timeout={manualModeTimeout}";
				if (captchaKey != "")
					args += $" --nja-api-key={captchaKey}";
				if (telegramSolverBotToken != "" && telegramSolverChatId != 0) {
					envVars["OGAMED_TELEGRAM_SOLVER_BOT_TOKEN"] = telegramSolverBotToken;
					args += $" --telegram-solver-chat-id={telegramSolverChatId}";
				}
				if (proxySettings.Enabled) {
					if (proxySettings.Type == "socks5" || proxySettings.Type == "http") {
						args += $" --proxy={proxySettings.Address}";
						args += $" --proxy-type={proxySettings.Type}";
						if (proxySettings.Username != "")
							envVars["OGAMED_PROXY_USERNAME"] = proxySettings.Username;
						if (proxySettings.Password != "")
							envVars["OGAMED_PROXY_PASSWORD"] = proxySettings.Password;
						if (proxySettings.LoginOnly)
							args += " --proxy-login-only=true";
					}
				}
				if (credentials.IsLobbyPioneers)
					args += " --lobby=lobby-pioneers";
				if (credentials.BasicAuthUsername != "" && credentials.BasicAuthPassword != "") {
					envVars["OGAMED_AUTH_USERNAME"] = credentials.BasicAuthUsername;
					envVars["OGAMED_AUTH_PASSWORD"] = credentials.BasicAuthPassword;
				}

				if (device.System != "") {
					args += $" --device-system={device.System}";
				}
				if (device.Browser != "") {
					args += $" --device-browser={device.Browser}";
				}
				if (device.UserAgent != "") {
					args += $" --device-user-agent=\"{device.UserAgent}\"";
				}
				if (device.Memory > 0) {
					args += $" --device-memory={device.Memory}";
				}
				if (device.Concurrency > 0) {
					args += $" --device-concurrency={device.Concurrency}";
				}
				if (device.Color > 0) {
					args += $" --device-color={device.Color}";
				}
				if (device.Width > 0) {
					args += $" --device-width={device.Width}";
				}
				if (device.Height > 0) {
					args += $" --device-height={device.Height}";
				}
				if (device.Timezone != "") {
					args += $" --device-timezone={device.Timezone}";
				}
				if (device.Lang != "") {
					args += $" --device-lang={device.Lang}";
				}

				ogameProc = new Process();
				ogameProc.StartInfo.FileName = GetExecutableName();
				ogameProc.StartInfo.Arguments = args;
				foreach (var kv in envVars) {
					ogameProc.StartInfo.Environment[kv.Key] = kv.Value;
				}
				ogameProc.EnableRaisingEvents = true;
				ogameProc.StartInfo.RedirectStandardOutput = true;
				ogameProc.StartInfo.RedirectStandardError = true;
				ogameProc.StartInfo.RedirectStandardInput = true;
				ogameProc.Exited += handle_ogamedProcess_Exited;
				ogameProc.OutputDataReceived += handle_ogamedProcess_OutputDataReceived;
				ogameProc.ErrorDataReceived += handle_ogamedProcess_ErrorDataReceived;

				ogameProc.Start();
				ogameProc.BeginErrorReadLine();
				ogameProc.BeginOutputReadLine();

				_logger.WriteLog(LogLevel.Information, LogSender.OGameD, $"OgameD Started with PID {ogameProc.Id}");   // This would raise an exception
				_mustKill = false;
			} catch (Exception ex) {
				_logger.WriteLog(LogLevel.Error, LogSender.OGameD, $"Error executing ogamed instance: {ex.Message}");
				Environment.Exit(0);
			}
			return ogameProc;
		}

		private void handle_ogamedProcess_ErrorDataReceived(object sender, DataReceivedEventArgs e) {
			if (!string.IsNullOrEmpty(e.Data))
				dump_ogamedProcess_Log(true, e.Data);
		}

		private void handle_ogamedProcess_OutputDataReceived(object sender, DataReceivedEventArgs e) {
			if (!string.IsNullOrEmpty(e.Data))
				dump_ogamedProcess_Log(false, e.Data);
		}

		private void dump_ogamedProcess_Log(bool isErr, string? payload) {
			string label = _username;
			// ogamed writes everything through Go's log package, i.e. to stderr; "Manual Mode Expired!" is routine, not a failure.
			bool routine = payload != null && payload.Contains("Manual Mode Expired!", StringComparison.Ordinal);
			_logger.WriteLog(isErr && !routine ? LogLevel.Error : LogLevel.Information, LogSender.OGameD, $"[{label}] \"{payload}\"");
		}

		private void handle_ogamedProcess_Exited(object? sender, EventArgs e) {
			// A deliberate kill (shutdown) must neither restart ogamed nor touch the process Kill() already disposed.
			if (_mustKill) {
				_ogamedProcess?.Dispose();
				_ogamedProcess = null;
				return;
			}
			var totalRunTime = Math.Round((_ogamedProcess.ExitTime - _ogamedProcess.StartTime).TotalMilliseconds);
			_logger.WriteLog(LogLevel.Information, LogSender.OGameD, $"OgameD Exited {_ogamedProcess.ExitCode}" +
				$" TotalTime(ms) {totalRunTime}");

			// If total run time is very low, then OGameD encountered a serious problem
			if (_mustKill == false) {
				if (totalRunTime > 500) {
					Task.Delay(1000).Wait();
					RerunOgamed();
				} else {
					_ogamedProcess.Dispose();
					_ogamedProcess = null;
					if (OnError != null) {
						OnError(this, EventArgs.Empty);
					}
				}
			} else {
				_ogamedProcess.Dispose();
				_ogamedProcess = null;
			}
		}
		public void RerunOgamed() {
			ExecuteOgamedExecutable(_credentials, _device, _host, _port, _captchaKey, _proxySettings);
		}

		public void KillOgamedExecutable(CancellationToken ct = default) {
			if (_ogamedProcess != null) {
				_mustKill = true;
				_ogamedProcess.Kill();
				_ogamedProcess.Dispose();
				_ogamedProcess = null;
			}
		}

		private async Task<T> ManageResponse<T>(HttpResponseMessage response) {
			OgamedResponse result = null;
			try {
				var jsonResponseContent = await response.Content.ReadAsStringAsync();
				if (jsonResponseContent != null) {
					result = JsonConvert.DeserializeObject<OgamedResponse>(jsonResponseContent, new JsonSerializerSettings {
						DateTimeZoneHandling = DateTimeZoneHandling.Local,
						NullValueHandling = NullValueHandling.Ignore
					});
				}
				else {
					response.EnsureSuccessStatusCode();
				}
			}
			catch {
				response.EnsureSuccessStatusCode();
			}
			if (result != null) {
				if (result.Status == null) {
					throw new OgamedException("An error has occurred");
				}
				else if (result.Status != "ok") {
					throw new OgamedException($"An error has occurred: Status Code: {response.StatusCode} Status: {result?.Status} - Message: {result?.Message}");
				} else {
					if (result.Result is JObject) {
						var jObject = result.Result as JObject;
						return jObject.ToObject<T>();
					} else if (result.Result is JArray) {
						var jArray = result.Result as JArray;
						return jArray.ToObject<T>();
					}
				}
			}
			else {
				response.EnsureSuccessStatusCode();
			}
			return (T) result.Result;
		}

		private AsyncRetryPolicy<HttpResponseMessage> GetRetryPolicy() {
			return HttpPolicyExtensions.HandleTransientHttpError()
				.OrResult(r => r.StatusCode == System.Net.HttpStatusCode.RequestTimeout)
				.WaitAndRetryAsync(
					retryCount: 5,
					sleepDurationProvider: attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)) + TimeSpan.FromMilliseconds(new Random().Next(0, 500)));
		}

		private int _timeoutMinSeconds = 60;

		// Same-length timeouts make every call that stalls at once (e.g. right after a restart) fail at the same moment; a random
		// deadline between the configured value and twice that spreads them and gives a slow ogamed time to answer.
		private async Task<HttpResponseMessage> SendWithRandomTimeoutAsync(HttpRequestMessage request) {
			using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(Random.Shared.Next(_timeoutMinSeconds, _timeoutMinSeconds * 2 + 1)));
			return await _client.SendAsync(request, cts.Token);
		}

		private async Task<T> GetAsync<T>(string resource, bool ensureSuccess = true) {
			var response = await GetRetryPolicy()
				.ExecuteAsync(async () => {
					var request = new HttpRequestMessage() {
						Method = HttpMethod.Get,
						RequestUri = new Uri(resource, UriKind.Relative)
					};
					var response = await SendWithRandomTimeoutAsync(request);
					return response;
				});
			return await ManageResponse<T>(response);
		}

		private async Task<T> PostAsync<T>(string resource, params KeyValuePair<string, string>[] parameters) {
			var response = await GetRetryPolicy().ExecuteAsync(() => SendPostAsync(resource, parameters));
			return await ManageResponse<T>(response);
		}

		// A fleet launched before a timeout or 5xx reply would be launched twice by a retry, so sends go out exactly once.
		private async Task<T> PostOnceAsync<T>(string resource, params KeyValuePair<string, string>[] parameters) {
			return await ManageResponse<T>(await SendPostAsync(resource, parameters));
		}
	}
}
