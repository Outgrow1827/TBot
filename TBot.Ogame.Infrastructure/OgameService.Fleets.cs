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
	// Fleets, productions and constructions queries part of OgameService; moved out without changing the logic.
	public partial class OgameService {
		public async Task<List<AttackerFleet>> GetAttacks() {
			return await GetAsync<List<AttackerFleet>>("/bot/attacks");
		}

		// Workers poll fleets and slots at the same moments; a 4 s share keeps that to one request. Anything that sends or recalls a fleet invalidates both.
		private readonly ShortCache<List<Fleet>> _fleetsCache = new(TimeSpan.FromSeconds(4));
		private readonly ShortCache<Slots> _slotsCache = new(TimeSpan.FromSeconds(4));
		private readonly ShortCache<LFBonuses> _accountLfBonusesCache = new(TimeSpan.FromMinutes(5));
		private readonly ShortCacheByKey<int, LFBonuses> _celestialLfBonusesCache = new(TimeSpan.FromMinutes(5));

		private void FleetsChanged() {
			_fleetsCache.Invalidate();
			_slotsCache.Invalidate();
		}

		public async Task<List<Fleet>> GetFleets() {
			var fleets = await _fleetsCache.Get(() => GetAsync<List<Fleet>>("/bot/fleets"));
			return new List<Fleet>(fleets);
		}

		public async Task<Slots> GetSlots() {
			return await _slotsCache.Get(() => GetAsync<Slots>("/bot/fleets/slots"));
		}

		public async Task<Researches> GetResearches() {
			return await GetAsync<Researches>("/bot/get-research");
		}

		public async Task<List<Production>> GetProductions(Celestial celestial) {
			return await GetAsync<List<Production>>($"/bot/planets/{celestial.ID}/production");
		}

		public async Task<ResourceSettings> GetResourceSettings(Planet planet) {
			return await GetAsync<ResourceSettings>($"/bot/planets/{planet.ID}/resource-settings");
		}

		public async Task<ResourcesProduction> GetResourcesProduction(Planet planet) {
			return await GetAsync<ResourcesProduction>($"/bot/planets/{planet.ID}/resources-details");
		}

		public async Task<Constructions> GetConstructions(Celestial celestial) {
			return await GetAsync<Constructions>($"/bot/planets/{celestial.ID}/constructions");
		}

		public async Task CancelConstruction(Celestial celestial) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/cancel-building");
		}

		public async Task CancelResearch(Celestial celestial) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/cancel-research");
		}

		public async Task<Fleet> SendFleet(Celestial origin, Ships ships, Coordinate destination, Missions mission, decimal speed, Resources payload) {
			try {
				List<KeyValuePair<string, string>> parameters = new List<KeyValuePair<string, string>>();
				parameters.Add(new KeyValuePair<string, string>("galaxy", destination.Galaxy.ToString()));
				parameters.Add(new KeyValuePair<string, string>("system", destination.System.ToString()));
				parameters.Add(new KeyValuePair<string, string>("position", destination.Position.ToString()));
				parameters.Add(new KeyValuePair<string, string>("type", ((int)destination.Type).ToString()));

				var request = new RestRequest {
					Resource = $"/bot/planets/{origin.ID}/send-fleet",
					Method = Method.Post,
				};
				foreach (PropertyInfo prop in ships.GetType().GetProperties()) {
					long qty = (long) prop.GetValue(ships, null);
					if (qty == 0)
						continue;
					if (Enum.TryParse<Buildables>(prop.Name, out Buildables buildable)) {
						parameters.Add(new KeyValuePair<string, string>("ships", (int) buildable + "," + prop.GetValue(ships, null)));
					}
				}
				parameters.Add(new KeyValuePair<string, string>("mission", ((int) mission).ToString()));

				//if (mission == Missions.Expedition && duration > 0)
				//	parameters.Add(new KeyValuePair<string, string>("duration", duration.ToString()));

				parameters.Add(new KeyValuePair<string, string>("speed", speed.ToString()));
				parameters.Add(new KeyValuePair<string, string>("metal", payload.Metal.ToString()));
				parameters.Add(new KeyValuePair<string, string>("crystal", payload.Crystal.ToString()));
				parameters.Add(new KeyValuePair<string, string>("deuterium", payload.Deuterium.ToString()));
				parameters.Add(new KeyValuePair<string, string>("food", payload.Food.ToString()));

				try {
					return await PostOnceAsync<Fleet>($"/bot/planets/{origin.ID}/send-fleet", parameters.ToArray());
				} finally {
					FleetsChanged();
				}
			} catch (OgamedException e) when (e.Message.Contains("no ships to send")) {
				return null;
			}
		}

		public async Task CancelFleet(Fleet fleet) {
			try {
				await PostAsync<object>($"/bot/fleets/{fleet.ID}/cancel");
			} finally {
				FleetsChanged();
			}
		}
	}
}
