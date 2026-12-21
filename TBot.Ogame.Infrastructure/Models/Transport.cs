using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using TBot.Ogame.Infrastructure.Enums;
using System.Reflection;
using System.Runtime.InteropServices;

namespace TBot.Ogame.Infrastructure.Models {
	public class TransportSettings {
		public TransportSettings(bool active = false, Buildables cargoType = Buildables.SmallCargo, long deutToLeave = 0, bool roundResources = true, int roundTo = 1000, bool sendToTheMoonIfPossible = true, Celestial origin = null, long maxSlots = 0, bool checkMoonOrPlanetFirst = false, bool multipleTransports = false, MultipleOrigins multipleOrigins = null, bool stockpileForRoundTrip = false, long deutToLeaveOnPlanets = 0) {
            Active = active;
            CargoType = cargoType;
            DeutToLeave = deutToLeave;
            RoundResources = roundResources;
            RoundTo = roundTo;
            SendToTheMoonIfPossible = sendToTheMoonIfPossible;
            Origin = origin ?? new();
            MaxSlots = maxSlots;
            CheckMoonOrPlanetFirst = checkMoonOrPlanetFirst;
            DoMultipleTransportIsNotEnoughShipButSamePosition = multipleTransports;
            MultipleOrigin = multipleOrigins ?? new();
            StockpileForRoundTrip = stockpileForRoundTrip;
            DeutToLeaveOnPlanets = deutToLeaveOnPlanets;
        }
		public bool Active { get; set; }
        public Buildables CargoType { get; set; }
        public long DeutToLeave { get; set; }
        public long DeutToLeaveOnPlanets { get; set; }
        public long DeutToLeaveFor(Celestial celestial) => celestial.Coordinate.Type == Celestials.Moon ? DeutToLeave : DeutToLeaveOnPlanets;
        public bool RoundResources { get; set; }
        public int RoundTo { get; set; }
        public bool SendToTheMoonIfPossible { get; set; }
        public Celestial Origin { get; set; }
        public long MaxSlots { get; set; }
        public bool CheckMoonOrPlanetFirst { get; set; }
        public bool DoMultipleTransportIsNotEnoughShipButSamePosition { get; set; }
        public MultipleOrigins MultipleOrigin { get; set; }
        // Sizes the payload for every construction the destination runs during the round trip, not just the next one.
        public bool StockpileForRoundTrip { get; set; }
	}

    public class MultipleOrigins {
        public MultipleOrigins(bool active = false, bool onlyFromMoons = true, long minimumResourcesToSend = 0, bool priorityToP = true, List<Celestial> exclude = null) {
            Active = active;
            OnlyFromMoons = onlyFromMoons;
            MinimumResourcesToSend = minimumResourcesToSend;
            PriorityToProximityOverQuantity = priorityToP;
            Exclude = exclude ?? new();
        }
        public bool Active { get; set; }
        public bool OnlyFromMoons { get; set; }
        public long MinimumResourcesToSend { get; set; }
        public bool PriorityToProximityOverQuantity { get; set; }
        public List<Celestial> Exclude { get; set; }
    }

}