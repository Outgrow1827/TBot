using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TBot.Common.Logging;
using Tbot.Includes;
using TBot.Ogame.Infrastructure.Enums;
using Tbot.Services;
using System.Threading;
using Microsoft.Extensions.Logging;
using Tbot.Helpers;
using TBot.Model;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure;
using Tbot.Common.Settings;

namespace Tbot.Workers {
	// Slot priority of the AutoFarm cycle: how many slots AutoFarm may use next to the other features, taken out of Execute unchanged.
	public partial class AutoFarmWorker {
		private int CalcAutoFarmMaxSlots(Buildables configuredCargoType) {
		List<RankSlotsPriority> rankSlotsPriority = new() {
			new RankSlotsPriority(Feature.BrainAutoMine,
				(int) _tbotInstance.InstanceSettings.General.SlotPriorityLevel.Brain,
				((bool) _tbotInstance.InstanceSettings.Brain.Active && (bool) _tbotInstance.InstanceSettings.Brain.Transports.Active && ((bool) _tbotInstance.InstanceSettings.Brain.AutoMine.Active || (bool) _tbotInstance.InstanceSettings.Brain.AutoResearch.Active || (bool) _tbotInstance.InstanceSettings.Brain.LifeformAutoMine.Active || (bool) _tbotInstance.InstanceSettings.Brain.LifeformAutoResearch.Active)),
				(int) _tbotInstance.InstanceSettings.Brain.Transports.MaxSlots,
				(int) _tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Transport)),
			new RankSlotsPriority(Feature.Expeditions,
				(int) _tbotInstance.InstanceSettings.General.SlotPriorityLevel.Expeditions,
				(bool) _tbotInstance.InstanceSettings.Expeditions.Active,
				(int) _tbotInstance.UserData.slots.ExpTotal,
				(int)_tbotInstance.UserData.slots.ExpInUse),
			new RankSlotsPriority(Feature.AutoFarm,
				(int) _tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoFarm,
				(bool) _tbotInstance.InstanceSettings.AutoFarm.Active,
				(int) _tbotInstance.InstanceSettings.AutoFarm.MaxSlots,
				(int) _tbotInstance.UserData.fleets.Count(f => AutoFarmSlotPlanner.IsOwnedFleet(f, configuredCargoType))),
			new RankSlotsPriority(Feature.Colonize,
				(int) _tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoColonize,
				(bool) _tbotInstance.InstanceSettings.AutoColonize.Active,
				(bool) _tbotInstance.InstanceSettings.AutoColonize.IntensiveResearch.Active ?
					(int) _tbotInstance.InstanceSettings.AutoColonize.IntensiveResearch.MaxSlots :
					1,
				(int) _tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Colonize)),
			new RankSlotsPriority(Feature.AutoDiscovery,
				(int) _tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoDiscovery,
				(bool) _tbotInstance.InstanceSettings.AutoDiscovery.Active,
				(int) _tbotInstance.InstanceSettings.AutoDiscovery.MaxSlots,
				(int) _tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Discovery)),
			new RankSlotsPriority(Feature.Harvest,
				(int) _tbotInstance.InstanceSettings.General.SlotPriorityLevel.AutoHarvest,
				(bool) _tbotInstance.InstanceSettings.AutoHarvest.Active,
				(int) _tbotInstance.InstanceSettings.AutoHarvest.MaxSlots,
				(int) _tbotInstance.UserData.fleets.Count(f => f.Mission == Missions.Harvest))
		};
		return _calculationService.CalcSlotsPriority(Feature.AutoFarm, rankSlotsPriority, _tbotInstance.UserData.slots, _tbotInstance.UserData.fleets, (int) _tbotInstance.InstanceSettings.General.SlotsToLeaveFree);
		}
	}
}
