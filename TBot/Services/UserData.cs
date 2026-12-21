using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TBot.Model;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Services {

	// Data required by TBotMain instances
	public class UserData {
		public Server serverInfo = new();
		public ServerData serverData;
		public UserInfo userInfo;
		public AllianceClass allianceClass;
		public List<Celestial> celestials;
		public List<Fleet> fleets;
		// IDs of every fleet this bot sent; an outgoing Attack/Spy fleet missing here was sent by hand (see AutoFarm manual activity log).
		public System.Collections.Concurrent.ConcurrentDictionary<int, byte> BotSentFleetIds = new();
		public List<AttackerFleet> attacks;
		public Slots slots;
		public Researches researches;

		public List<FleetSchedule> scheduledFleets;
		public List<FarmTarget> farmTargets;
		public Dictionary<Coordinate, DateTime> discoveryBlackList;
		public List<string> runningProfiles;
		public float lastDOIR;
		public float nextDOIR;
		public Staff staff;
		public bool isSleeping = false;

        public int autoFarmLastGalaxy = 0;
        public int autoFarmLastSystem = 0;
		public int autoFarmLastRangeIndex = 0;
		public bool autoFarmFullScanCompleted = false;
	}

	// Data used by TelegramMessenger binded to TBotMain
	public class TelegramUserData {
        public Celestial CurrentCelestial;
        public Celestial CurrentCelestialToSave;
		public Missions Mission = Missions.None;
	}
}