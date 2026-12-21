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
	// Server, session and user queries part of OgameService; moved out without changing the logic.
	public partial class OgameService {
		private async Task<HttpResponseMessage> SendPostAsync(string resource, KeyValuePair<string, string>[] parameters) {
			var request = new HttpRequestMessage() {
				Method = HttpMethod.Post,
				RequestUri = new Uri(resource, UriKind.Relative)
			};
			request.Content = new FormUrlEncodedContent(parameters);
			return await SendWithRandomTimeoutAsync(request);
		}

		public async Task SetUserAgent(string userAgent) {
			await PostAsync<object>("/bot/set-user-agent", new KeyValuePair<string, string>("userAgent", userAgent));
		}

		public async Task Login() {
			await GetAsync<object>("/bot/login");
		}

		public async Task Logout() {
			await GetAsync<object>("/bot/logout");
		}

		public async Task<CaptchaChallenge> GetCaptchaChallenge() {
			try {
				return await GetAsync<CaptchaChallenge>("/bot/captcha/challenge");
			} catch {
				return new CaptchaChallenge();
			}
		}

		public async Task SolveCaptcha(string challengeID, int answer) {
			await PostAsync<object>($"/bot/captcha/solve",
				new KeyValuePair<string, string>("challenge_id", challengeID),
				new KeyValuePair<string, string>("answer", answer.ToString()));
		}

		public async Task<string> GetOgamedIP() {
			try {
				return await GetAsync<string>("/bot/ip");
			} catch {
				return "";
			}
		}

		public async Task<string> GetTbotIP() {
			var result = await GetAsync<dynamic>("https://jsonip.com");
			return result.ip;
		}

		public async Task<Server> GetServerInfo() {
			return await GetAsync<Server>("/bot/server");
		}

		public async Task<ServerData> GetServerData() {
			return await GetAsync<ServerData>("/bot/server-data");
		}

		public async Task<string> GetServerUrl() {
			return await GetAsync<string>("/bot/server-url");
		}

		// Raw XML endpoint (category 1=Player/2=Alliance, type 0=Total..7=Honor), so it skips the JSON envelope handling.
		public async Task<string> GetHighscoreXml(int category, int type) {
			var response = await GetRetryPolicy()
				.ExecuteAsync(async () => await _client.GetAsync($"api/highscore.xml?category={category}&type={type}"));
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}

		// Raw XML endpoint giving per-player status flags (a/v/i/I/b/o), finer-grained than Planet.Inactive.
		public async Task<string> GetPlayersXml() {
			var response = await GetRetryPolicy()
				.ExecuteAsync(async () => await _client.GetAsync("api/players.xml"));
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}

		public async Task<string> GetServerLanguage() {
			return await GetAsync<string>("/bot/language");
		}

		public async Task<string> GetServerName() {
			return await GetAsync<string>("/bot/universe-name");
		}

		public async Task<int> GetServerSpeed() {
			return await GetAsync<int>("/bot/server/speed");
		}

		public async Task<int> GetServerFleetSpeed() {
			return await GetAsync<int>("/bot/server/speed-fleet");
		}

		public async Task<string> GetServerVersion() {
			return await GetAsync<string>("/bot/server/version");
		}

		public async Task<DateTime> GetServerTime() {
			return await GetAsync<DateTime>("/bot/server/time");
		}

		public async Task<CombatReportSummary> GetCombatReportSummaryForFleet(int fleetId) {
			return await GetAsync<CombatReportSummary>($"/bot/combat-report/fleet/{fleetId}");
		}

		public async Task<DiscoveryCooldown> GetDiscoveryCooldown(Celestial celestial) {
			return await GetAsync<DiscoveryCooldown>($"/bot/planets/{celestial.ID}/discovery-cooldown");
		}

		public async Task<List<ExpeditionMessage>> GetExpeditionMessages() {
			return await GetAsync<List<ExpeditionMessage>>("/bot/expedition-messages");
		}

		public async Task<string> GetUsername() {
			return await GetAsync<string>("/bot/username");
		}

		public async Task<UserInfo> GetUserInfo() {
			return await GetAsync<UserInfo>("/bot/user-infos");
		}

		public async Task<CharacterClass> GetUserClass() {
			return await GetAsync<CharacterClass>("/bot/character-class");
		}
	}
}
