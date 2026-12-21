using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Numerics;
using Tbot.Services;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TBot.Common.Logging;
using TBot.Model;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Operations;
using System.Reflection.Emit;
using System.Data;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Tbot.Includes {
	// Calculation service: expedition fleet composition.
	public partial class CalculationService {
		public Ships CalcIdealExpeditionShips(Buildables buildable, int hyperspaceTech, float expeditionResourcesBonus, Dictionary<int, LFBonusesShip> shipBonus, ServerData serverData, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			var fleet = new Ships();

			int ecoSpeed = serverData.Speed;
			float topOnePoints = serverData.TopScore;
			float buildableCargoBonus = 0;
			if (shipBonus != null && shipBonus.Count > 0 && shipBonus.ContainsKey((int) buildable)) {
				buildableCargoBonus = shipBonus.GetValueOrDefault((int) buildable).CargoCapacity;
			}
			int freightCap;
			if (topOnePoints < 10000)
				freightCap = 40000;
			else if (topOnePoints < 100000)
				freightCap = 500000;
			else if (topOnePoints < 1000000)
				freightCap = 1200000;
			else if (topOnePoints < 5000000)
				freightCap = 1800000;
			else if (topOnePoints < 25000000)
				freightCap = 2400000;
			else if (topOnePoints < 50000000)
				freightCap = 3000000;
			else if (topOnePoints < 75000000)
				freightCap = 3600000;
			else if (topOnePoints < 100000000)
				freightCap = 4200000;
			else
				freightCap = 5000000;

			if (playerClass == CharacterClass.Discoverer)
				freightCap = freightCap * ecoSpeed * 3;
			else
				freightCap *= 2;

			if(expeditionResourcesBonus > 0)
				freightCap += (int) Math.Round((float) freightCap * expeditionResourcesBonus, MidpointRounding.ToPositiveInfinity);

			int oneCargoCapacity = CalcShipCapacity(buildable, hyperspaceTech, serverData, buildableCargoBonus, playerClass, probeCargo);
			int cargoNumber = (int) Math.Round((float) freightCap / (float) oneCargoCapacity, MidpointRounding.ToPositiveInfinity);

			fleet = fleet.Add(buildable, cargoNumber);

			return fleet;
		}

		public Buildables CalcMilitaryShipForExpedition(Ships fleet, int expeditionsNumber) {
			if (fleet.Reaper >= expeditionsNumber)
				return Buildables.Reaper;
			else if (fleet.Destroyer >= expeditionsNumber)
				return Buildables.Destroyer;
			else if (fleet.Bomber >= expeditionsNumber)
				return Buildables.Bomber;
			else if (fleet.Battlecruiser >= expeditionsNumber)
				return Buildables.Battlecruiser;
			else if (fleet.Battleship >= expeditionsNumber)
				return Buildables.Battleship;
			else if (fleet.Pathfinder >= expeditionsNumber)
				return Buildables.Pathfinder;
			else if (fleet.Cruiser >= expeditionsNumber)
				return Buildables.Cruiser;
			else if (fleet.HeavyFighter >= expeditionsNumber)
				return Buildables.HeavyFighter;
			else if (fleet.LightFighter >= expeditionsNumber)
				return Buildables.LightFighter;
			else
				return Buildables.Null;
		}

		public Ships CalcExpeditionShips(Ships fleet, Buildables primaryShip, int expeditionsNumber, int hyperspaceTech, float expeditionsResourcesBonus, Dictionary<int, LFBonusesShip> shipsBonus, ServerData serverData, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			Ships ideal = CalcIdealExpeditionShips(primaryShip, hyperspaceTech, expeditionsResourcesBonus, shipsBonus, serverData, playerClass, probeCargo);
			foreach (PropertyInfo prop in fleet.GetType().GetProperties()) {
				if (prop.Name == primaryShip.ToString()) {
					long availableVal = (long) prop.GetValue(fleet);
					long idealVal = (long) prop.GetValue(ideal);
					if (availableVal < idealVal * expeditionsNumber) {
						//long realVal = (long) Math.Round(((float) availableVal / (float) expeditionsNumber), MidpointRounding.AwayFromZero);
						long realVal = (long) Math.Floor(((float) availableVal / (float) expeditionsNumber));
						prop.SetValue(ideal, realVal);
					}
				}
			}
			return ideal;
		}

		public Ships CalcExpeditionShips(Ships fleet, Buildables primaryShip, int expeditionsNumber, ServerData serverdata, Researches researches, LFBonuses LFBonuses, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			return CalcExpeditionShips(fleet, primaryShip, expeditionsNumber, researches.HyperspaceTechnology, LFBonuses.LfResourceBonuses.ResourcesExpedition, LFBonuses.LfShipBonusesInt, serverdata, playerClass, probeCargo);
		}

		public bool MayAddShipToExpedition(Ships fleet, Buildables buildable, int expeditionsNumber) {
			foreach (PropertyInfo prop in fleet.GetType().GetProperties()) {
				if (prop.Name == buildable.ToString()) {
					long availableVal = (long) prop.GetValue(fleet);
					if (availableVal >= expeditionsNumber)
						return true;
				}
			}
			return false;
		}

		public Ships CalcFullExpeditionShips(Ships fleet, Buildables primaryShip, int expeditionsNumber, ServerData serverdata, Researches researches, LFBonuses LFBonuses, CharacterClass playerClass = CharacterClass.NoClass, int probeCargo = 0) {
			Ships oneExpeditionFleet = CalcExpeditionShips(fleet, primaryShip, expeditionsNumber, serverdata, researches, LFBonuses, playerClass, probeCargo);

			if (MayAddShipToExpedition(fleet, Buildables.EspionageProbe, expeditionsNumber))
				oneExpeditionFleet.Add(Buildables.EspionageProbe, 1);

			Buildables militaryShip = CalcMilitaryShipForExpedition(fleet, expeditionsNumber);
			if (MayAddShipToExpedition(fleet, militaryShip, expeditionsNumber))
				oneExpeditionFleet.Add(militaryShip, 1);

			if (MayAddShipToExpedition(fleet, Buildables.Pathfinder, expeditionsNumber))
				if (oneExpeditionFleet.Pathfinder == 0)
					oneExpeditionFleet.Add(Buildables.Pathfinder, 1);

			return oneExpeditionFleet;
		}
	}
}
