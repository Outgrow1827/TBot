using System.Collections.Generic;
using System.Threading.Tasks;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Ogame.Infrastructure {
	public partial class OgameService {
		public async Task<List<OrionMission>> GetOrionMissions() {
			return await GetAsync<List<OrionMission>>("/bot/orion/missions");
		}

		public async Task<List<OrionScanResult>> GetOrionScanResults() {
			return await GetAsync<List<OrionScanResult>>("/bot/orion/scan-results");
		}

		public async Task<OrionScannerInfo> GetOrionScannerInfo() {
			return await GetAsync<OrionScannerInfo>("/bot/orion/scanner");
		}

		public async Task<List<OrionTechnology>> GetOrionTechnologies(int planetId) {
			return await GetAsync<List<OrionTechnology>>($"/bot/orion/technologies?planetID={planetId}");
		}

		// Spends resources of the planet, so a failed reply is never retried.
		public async Task<OrionActionResult> OrionUpgradeTechnology(int planetId, int technologyId) {
			return await PostOnceAsync<OrionActionResult>("/bot/orion/research",
				new KeyValuePair<string, string>("planetID", planetId.ToString()),
				new KeyValuePair<string, string>("technologyID", technologyId.ToString()));
		}

		public async Task<OrionLithium> GetOrionLithium() {
			return await GetAsync<OrionLithium>("/bot/orion/lithium");
		}

		// Starts/stops Lithium conversion on a planet (form: lithiumConvertingResource, lithiumConvertingWorkload, token).
		// The conversion spends Lithium, so a failed reply is never retried.
		public async Task<bool> OrionStartLithiumConversion(string resource, int workload, string token) {
			return await PostOnceAsync<bool>("/bot/orion/lithium/start",
				new KeyValuePair<string, string>("lithiumConvertingResource", resource),
				new KeyValuePair<string, string>("lithiumConvertingWorkload", workload.ToString()),
				new KeyValuePair<string, string>("token", token));
		}

		public async Task<bool> OrionStopLithiumConversion(string spaceObjectId, string token) {
			return await PostOnceAsync<bool>("/bot/orion/lithium/stop",
				new KeyValuePair<string, string>("spaceObjectId", spaceObjectId.ToString()),
				new KeyValuePair<string, string>("token", token));
		}

		// The three actions below spend Lithium or change the mission list, so a failed reply is never retried.
		public async Task SetOrionPlanet(int planetId) {
			await PostOnceAsync<object>("/bot/orion/planet", new KeyValuePair<string, string>("planetID", planetId.ToString()));
		}

		public async Task<OrionActionResult> OrionPerformScan(int anomalyQuantity, int range, int planetId = 0) {
			return await PostOnceAsync<OrionActionResult>("/bot/orion/scan",
				new KeyValuePair<string, string>("anomalyQuantity", anomalyQuantity.ToString()),
				new KeyValuePair<string, string>("range", range.ToString()),
				new KeyValuePair<string, string>("planetID", planetId.ToString()));
		}

		public async Task<OrionActionResult> OrionActivateMission(long anomalyMissionId) {
			return await PostOnceAsync<OrionActionResult>("/bot/orion/activate",
				new KeyValuePair<string, string>("anomalyMissionId", anomalyMissionId.ToString()));
		}

		public async Task<OrionActionResult> OrionCollectRewards(long spaceObjectId) {
			return await PostOnceAsync<OrionActionResult>("/bot/orion/collect",
				new KeyValuePair<string, string>("spaceObjectId", spaceObjectId.ToString()));
		}
	}
}
