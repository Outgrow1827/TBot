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
	// Galaxy, building, auction, messages, espionage and special actions part of OgameService; moved out without changing the logic.
	public partial class OgameService {
		public async Task<GalaxyInfo> GetGalaxyInfo(Coordinate coordinate) {
			return await GetAsync<GalaxyInfo>($"/bot/galaxy-infos/{coordinate.Galaxy}/{coordinate.System}");
		}

		public async Task<GalaxyInfo> GetGalaxyInfo(int galaxy, int system) {
			Coordinate coordinate = new() { Galaxy = galaxy, System = system };
			return await GetGalaxyInfo(coordinate);
		}

		public async Task BuildCancelable(Celestial celestial, Buildables buildable) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/cancelable/{(int) buildable}");
		}

		public async Task BuildCancelable(Celestial celestial, LFBuildables buildable) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/cancelable/{(int) buildable}");
		}

		public async Task BuildCancelable(Celestial celestial, LFTechno buildable) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/cancelable/{(int) buildable}");
		}

		public async Task BuildConstruction(Celestial celestial, Buildables buildable) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/building/{(int) buildable}");
		}

		public async Task BuildTechnology(Celestial celestial, Buildables buildable) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/technology/{(int) buildable}");
		}

		public async Task BuildMilitary(Celestial celestial, Buildables buildable, long quantity) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/production/{(int) buildable}/{quantity}");
		}

		public async Task BuildShips(Celestial celestial, Buildables buildable, long quantity) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/ships/{(int) buildable}/{quantity}");
		}

		public async Task BuildDefences(Celestial celestial, Buildables buildable, long quantity) {
			await PostAsync<object>($"/bot/planets/{celestial.ID}/build/defence/{(int) buildable}/{quantity}");
		}

		public async Task<Resources> GetPrice(Buildables buildable, long levelOrQuantity) {
			return await GetAsync<Resources>($"/bot/price/{(int) buildable}/{levelOrQuantity}");
		}

		public async Task<Resources> GetPrice(LFBuildables buildable, long levelOrQuantity) {
			return await GetAsync<Resources>($"/bot/price/{(int) buildable}/{levelOrQuantity}");
		}

		public async Task<Resources> GetPrice(LFTechno buildable, long levelOrQuantity) {
			return await GetAsync<Resources>($"/bot/price/{(int) buildable}/{levelOrQuantity}");
		}

		public async Task<Auction> GetCurrentAuction() {
			return await GetAsync<Auction>("/bot/get-auction");
		}

		public async Task DoAuction(Celestial celestial, Resources resources) {
			await PostAsync<object>("/bot/do-auction",
				new KeyValuePair<string, string>($"{celestial.ID}", $"{resources.Metal}:{resources.Crystal}:{resources.Deuterium}"));
		}

		public async Task SendMessage(int playerID, string message) {
			await PostAsync<object>("/bot/send-message",
				new KeyValuePair<string, string>("playerID", playerID.ToString()),
				new KeyValuePair<string, string>("message", message));
		}

		public async Task DeleteReport(int reportID) {
			await PostAsync<object>($"/bot/delete-report/{reportID}");
		}

		public async Task DeleteAllEspionageReports() {
			await PostAsync<object>("/bot/delete-all-espionage-reports");
		}

		public async Task<List<EspionageReportSummary>> GetEspionageReports() {
			return await GetAsync<List<EspionageReportSummary>>("/bot/espionage-report");
		}

		public async Task<EspionageReport> GetEspionageReport(Coordinate coordinate) {
			return await GetAsync<EspionageReport>($"/bot/espionage-report/{coordinate.Galaxy}/{coordinate.System}/{coordinate.Position}");
		}

		public async Task<EspionageReport> GetEspionageReport(int msgId) {
			return await GetAsync<EspionageReport>($"/bot/espionage-report/{msgId}");
		}

		public async Task<JumpGateResult> JumpGate(Celestial origin, Celestial destination, Ships ships) {
			List<KeyValuePair<string, string>> parameters = new List<KeyValuePair<string, string>>();

			parameters.Add(new KeyValuePair<string, string>("moonDestination", destination.ID.ToString()));

			foreach (PropertyInfo prop in ships.GetType().GetProperties()) {
				long qty = (long) prop.GetValue(ships, null);
				if (qty == 0)
					continue;

				if (Enum.TryParse(prop.Name, out Buildables buildable)) {
					parameters.Add(new KeyValuePair<string, string>("ships", $"{(int) buildable},{prop.GetValue(ships, null)}"));
				}
			}

			try {
				var result = await PostAsync<JumpGateResult>($"/bot/moons/{origin.ID}/jump-gate", parameters.ToArray());
				return result;
			} catch (HttpRequestException ex) {
				return new JumpGateResult { Success = false, RechargeCountdown = 0, Error = ex.Message };
			} catch (OgamedException ex) {
				return new JumpGateResult { Success = false, RechargeCountdown = 0, Error = ex.Message };
			} catch (Exception ex) {
				return new JumpGateResult { Success = false, RechargeCountdown = 0, Error = ex.Message };
			}
		}

		public async Task<List<Fleet>> Phalanx(Celestial origin, Coordinate coords) {
			List<Fleet> phalanxedFleets = new();
			try {
				phalanxedFleets = await GetAsync<List<Fleet>>($"/bot/moons/{origin.ID}/phalanx/{coords.Galaxy}/{coords.System}/{coords.Position}");
			} catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.BadRequest) {
				// Means not fleet or can't phalanx. Got to check better with ogamed
			}
			return phalanxedFleets;
		}
		public async Task<bool> SendDiscovery(Celestial origin, Coordinate coords) {
			bool success = false;
			try {
				List<KeyValuePair<string, string>> parameters = new List<KeyValuePair<string, string>>();
				parameters.Add(new KeyValuePair<string, string>("galaxy", coords.Galaxy.ToString()));
				parameters.Add(new KeyValuePair<string, string>("system", coords.System.ToString()));
				parameters.Add(new KeyValuePair<string, string>("position", coords.Position.ToString()));
				try {
					success = await PostOnceAsync<bool>($"/bot/planets/{origin.ID}/send-discovery", parameters.ToArray());
				} finally {
					FleetsChanged();
				}
			} catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.BadRequest) {
				success = false;
			} catch (OgamedException e) {
				success = false;
			} catch (Exception e) {
				success = false;
			}
			return success;
		}

		public async Task<List<DiscoveryPosition>> GetDiscoveryPositions(Celestial celestial, Coordinate coordinate) {
			var parameters = new List<KeyValuePair<string, string>> {
				new("galaxy", coordinate.Galaxy.ToString()),
				new("system", coordinate.System.ToString())
			};
			return await PostAsync<List<DiscoveryPosition>>($"/bot/planets/{celestial.ID}/get-system-discovery-positions", parameters.ToArray());
		}

		        public async Task<List<Coordinate>> GetPositionsAvailableForDiscoveryFleet(Celestial celestial, Coordinate coordinate) {
            List<KeyValuePair<string, string>> parameters = new List<KeyValuePair<string, string>>();
            parameters.Add(new KeyValuePair<string, string>("galaxy", coordinate.Galaxy.ToString()));
            parameters.Add(new KeyValuePair<string, string>("system", coordinate.System.ToString()));
            parameters.Add(new KeyValuePair<string, string>("position", coordinate.Position.ToString()));
            return await PostAsync<List<Coordinate>>($"/bot/planets/{celestial.ID}/get-system-available-discovery", parameters.ToArray());
        }

        public async Task<int> GetAvailableDiscoveries(Celestial celestial) {
            return await GetAsync<int>($"/bot/planets/{celestial.ID}/get-available-discoveries");
        }

        public async Task<bool> AbandonCelestial(Celestial celestial) {
			bool success = false;
			try {
				Abandon result = await GetAsync<Abandon>($"/bot/celestials/{celestial.ID}/abandon");
				if (result.Result == "succeed") {
					success = true;
				} else {
					success = false;
				}
			} catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.BadRequest) {
				success = false;
			} catch (OgamedException e) {
				success = false;
			} catch (Exception e) {
				success = false;
			}
			return success;
		}
	}
}
