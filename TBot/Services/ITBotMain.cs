using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Tbot.Includes;
using TBot.Common.Logging;
using TBot.Ogame.Infrastructure;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Models;

namespace Tbot.Services {
	public interface ITBotMain {
		event EventHandler OnError;
		Task Init(string settingPath,
			string alias,
			ITelegramMessenger telegramHandler,
			string telegramSolverBotToken = "",
			long telegramSolverChatId = 0);

		IEnumerable<Tbot.Workers.ITBotWorker> GetAllWorkers();

		ValueTask DisposeAsync();

		/// <summary>True while ogamed is in manual mode; false when unknown, so a failed check never stops the bot.</summary>
		Task<bool> IsOgamedInManualMode();

		dynamic InstanceSettings { get; }
		string InstanceAlias { get; }
		string InstanceSettingsPath { get; }
		UserData UserData { get; set; }
		TelegramUserData TelegramUserData { get; }
		long SleepDuration { get; set; }
		DateTime NextWakeUpTime { get; set;}
		void log(LogLevel logLevel, LogSender sender, string format);
		Task InitializeFeature(Feature feat);
		Task StopFeature(Feature feat);
		bool IsFeatureRunning(Feature feat);
		Task SendTelegramMessage(string fmt);
		Task<bool> TelegramSwitch(decimal speed, Celestial attacked = null, bool fromTelegram = false);
		Task SleepNow(DateTime WakeUpTime);
		Task ListProfiles();
		Task LoadProfile(List<string> profileName);
		Task ResetProfile();
	}
}
