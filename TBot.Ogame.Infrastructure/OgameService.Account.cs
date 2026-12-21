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
	// Account status and staff part of OgameService; moved out without changing the logic.
	public partial class OgameService {
		public async Task<bool> IsUnderAttack() {
			return await GetAsync<bool>("/bot/is-under-attack");
		}

		private class OgamedState {
			public bool Locked { get; set; }
			public string State { get; set; }
		}

		public async Task SetLoginPause(DateTime? untilUtc) {
			await PostAsync<object>("/bot/login-pause", new KeyValuePair<string, string>("until", untilUtc.HasValue ? untilUtc.Value.ToUniversalTime().ToString("o") : ""));
		}

		public async Task<bool> IsManualMode() {
			var state = await GetAsync<OgamedState>("/bot/state");
			return state != null && state.Locked && state.State == "manual mode";
		}

		public async Task<bool> ConsumeAlarmSilence() {
			return await GetAsync<bool>("/bot/silence-alarm");
		}

		public async Task<bool> IsVacationMode() {
			return await GetAsync<bool>("/bot/is-vacation-mode");
		}

		public async Task<bool> HasCommander() {
			return await GetAsync<bool>("/bot/has-commander");
		}

		public async Task<bool> HasAdmiral() {
			return await GetAsync<bool>("/bot/has-admiral");
		}

		public async Task<bool> HasEngineer() {
			return await GetAsync<bool>("/bot/has-engineer");
		}

		public async Task<bool> HasGeologist() {
			return await GetAsync<bool>("/bot/has-geologist");
		}

		public async Task<bool> HasTechnocrat() {
			return await GetAsync<bool>("/bot/has-technocrat");
		}

		public async Task<AllianceClass> GetAllianceClass() {
			return await GetAsync<AllianceClass>("/bot/alliance-class");
		}

		public async Task<Staff> GetStaff() {
			try {
				return new() {
					Commander = await HasCommander(),
					Admiral = await HasAdmiral(),
					Engineer = await HasEngineer(),
					Geologist = await HasGeologist(),
					Technocrat = await HasTechnocrat()
				};
			} catch {
				return new();
			}
		}

		public async Task<OfferOfTheDayStatus> BuyOfferOfTheDay() {
			OfferOfTheDayStatus sts = OfferOfTheDayStatus.OfferOfTheDayUnknown;
			// 200 means it has been bought
			// 400 {"Status":"error","Code":400,"Message":"Offer already accepted","Result":null}
			try {
				await GetAsync<object>("/bot/buy-offer-of-the-day");
				sts = OfferOfTheDayStatus.OfferOfTheDayBougth;
			} catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.BadRequest) {
				sts = OfferOfTheDayStatus.OfferOfTheDayAlreadyBought;
			} catch {
				// Unknown!
			}
			return sts;
		}
	}
}
