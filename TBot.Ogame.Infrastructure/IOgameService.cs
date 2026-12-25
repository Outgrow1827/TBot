using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace TBot.Ogame.Infrastructure {
	public interface IOgameService {
		event EventHandler OnError;
		void Initialize(Credentials credentials,
				Device device,
				ProxySettings proxySettings,
				string host = "127.0.0.1",
				int port = 8080,
				string captchaKey = "",
				string telegramSolverBotToken = "",
				long telegramSolverChatId = 0,
				int manualModeTimeout = 30,
				int httpClientTimeoutSeconds = 60);
		string GetExecutableName();
		bool ValidatePrerequisites();
		Task BuildCancelable(Celestial celestial, Buildables buildable);
		Task BuildCancelable(Celestial celestial, LFBuildables buildable);
		Task BuildCancelable(Celestial celestial, LFTechno buildable);
		Task BuildConstruction(Celestial celestial, Buildables buildable);
		Task BuildDefences(Celestial celestial, Buildables buildable, long quantity);
		Task BuildMilitary(Celestial celestial, Buildables buildable, long quantity);
		Task BuildShips(Celestial celestial, Buildables buildable, long quantity);
		Task BuildTechnology(Celestial celestial, Buildables buildable);
		Task<OfferOfTheDayStatus> BuyOfferOfTheDay();
		Task CancelConstruction(Celestial celestial);
		Task CancelFleet(Fleet fleet);
		Task CancelResearch(Celestial celestial);
		Task DeleteAllEspionageReports();
		Task DeleteReport(int reportID);
		Task DoAuction(Celestial celestial, Resources resources);
		Task<List<AttackerFleet>> GetAttacks();
		Task<Buildings> GetBuildings(Celestial celestial);
		Task<CaptchaChallenge> GetCaptchaChallenge();
		Task<Celestial> GetCelestial(Celestial celestial);
		Task<List<Celestial>> GetCelestials();
		Task<Constructions> GetConstructions(Celestial celestial);
		Task<Auction> GetCurrentAuction();
		Task<Defences> GetDefences(Celestial celestial);
		Task<EspionageReport> GetEspionageReport(Coordinate coordinate);
		Task<EspionageReport> GetEspionageReport(int msgId);
		Task<List<EspionageReportSummary>> GetEspionageReports();
		Task<List<ExpeditionMessage>> GetExpeditionMessages();
		Task<CombatReportSummary> GetCombatReportSummaryForFleet(int fleetId);
		Task<DiscoveryCooldown> GetDiscoveryCooldown(Celestial celestial);
		Task<Facilities> GetFacilities(Celestial celestial);
		Task<List<Fleet>> GetFleets();
		Task<GalaxyInfo> GetGalaxyInfo(Coordinate coordinate);
		Task<GalaxyInfo> GetGalaxyInfo(int galaxy, int system);
		Task<LFBuildings> GetLFBuildings(Celestial celestial);
		Task<LFTechs> GetLFTechs(Celestial celestial);
		Task<ArtifactInventory> GetArtifactInventory(Celestial celestial);
		Task<LFBonuses> GetLFBonuses();
		Task<LFBonuses> GetLFBonuses(Celestial celestial);
		Task<ArtifactsInfo> GetArtifacts(Celestial celestial);
		Task<Moon> GetMoon(Moon moon);
		Task<List<Moon>> GetMoons();
		Task<string> GetOgamedIP();
		Task<Planet> GetPlanet(Planet planet);
		Task<List<Planet>> GetPlanets();
		Task<Resources> GetPrice(Buildables buildable, long levelOrQuantity);
		Task<Resources> GetPrice(LFBuildables buildable, long levelOrQuantity);
		Task<Resources> GetPrice(LFTechno buildable, long levelOrQuantity);
		Task<List<Production>> GetProductions(Celestial celestial);
		Task<Researches> GetResearches();
		Task<Resources> GetResources(Celestial celestial);
		Task<ResourceSettings> GetResourceSettings(Planet planet);
		Task<ResourcesProduction> GetResourcesProduction(Planet planet);
		Task<ServerData> GetServerData();
		Task<int> GetServerFleetSpeed();
		Task<Server> GetServerInfo();
		Task<string> GetServerLanguage();
		Task<string> GetServerName();
		Task<int> GetServerSpeed();
		Task<DateTime> GetServerTime();
		Task<string> GetServerUrl();
		Task<string> GetHighscoreXml(int category, int type);
		Task<string> GetPlayersXml();
		Task<string> GetServerVersion();
		Task<Ships> GetShips(Celestial celestial);
		Task<Slots> GetSlots();
		Task<Staff> GetStaff();
		Task<string> GetTbotIP();
		Task<Techs> GetTechs(Celestial celestial);
		Task<CharacterClass> GetUserClass();
		Task<List<Celestial>> GetEmpirePlanets();
		Task<List<Celestial>> GetEmpireMoons();
		Task<UserInfo> GetUserInfo();
		Task<string> GetUsername();
		Task<bool> HasAdmiral();
		Task<bool> HasCommander();
		Task<bool> HasEngineer();
		Task<bool> HasGeologist();
		Task<bool> HasTechnocrat();
		Task<AllianceClass> GetAllianceClass();
		bool IsPortAvailable(string host, int port = 8080);
		Task<bool> IsUnderAttack();
		/// <summary>True once per click of the in-game mute button; reading clears it.</summary>
		Task<bool> ConsumeAlarmSilence();
		/// <summary>True while the user has taken over the game through the ogamed manual mode.</summary>
		Task<bool> IsManualMode();
		/// <summary>Stops every login path of ogamed until the given moment; null clears the pause.</summary>
		Task SetLoginPause(DateTime? untilUtc);
		/// <summary>Anomaly (Orion) panel: active missions, scanned anomalies and the three actions (scan, activate, collect).</summary>
		Task<List<OrionMission>> GetOrionMissions();
		Task<List<OrionScanResult>> GetOrionScanResults();
		Task<OrionActionResult> OrionPerformScan(int anomalyQuantity, int range, int planetId = 0);
		Task SetOrionPlanet(int planetId);
		Task<OrionActionResult> OrionActivateMission(long anomalyMissionId);
		Task<OrionActionResult> OrionCollectRewards(long spaceObjectId);
		Task<OrionLithium> GetOrionLithium();
	Task<OrionActionResult> OrionStartLithiumConversion(int planetId, string resource, int workload);
	Task<OrionActionResult> OrionStopLithiumConversion(string spaceObjectId);
		Task<OrionScannerInfo> GetOrionScannerInfo();
		Task<List<OrionTechnology>> GetOrionTechnologies(int planetId);
		Task<OrionActionResult> OrionUpgradeTechnology(int planetId, int technologyId);
		Task<bool> IsVacationMode();
		Task<JumpGateResult> JumpGate(Celestial origin, Celestial destination, Ships ships);
		Task<bool> SendDiscovery(Celestial origin, Coordinate coords);
		void KillOgamedExecutable(CancellationToken ct = default);
		Task Login();
		Task Logout();
		Task<List<Fleet>> Phalanx(Celestial origin, Coordinate coords);
		void RerunOgamed();
		Task<Fleet> SendFleet(Celestial origin, Ships ships, Coordinate destination, Missions mission, decimal speed, Resources payload);
		Task SendMessage(int playerID, string message);
		Task SetUserAgent(string userAgent);
		Task SolveCaptcha(string challengeID, int answer);
		        Task<bool> AbandonCelestial(Celestial celestial);
                Task<List<DiscoveryPosition>> GetDiscoveryPositions(Celestial celestial, Coordinate coordinate);
                Task<List<Coordinate>> GetPositionsAvailableForDiscoveryFleet(Celestial celestial, Coordinate coordinate);
        Task<int> GetAvailableDiscoveries(Celestial celestial);
	}
}
