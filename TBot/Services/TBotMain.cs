using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Newtonsoft.Json.Linq;
using Tbot.Common.Extensions;
using Tbot.Common.Settings;
using Tbot.Exceptions;
using Tbot.Helpers;
using Tbot.Includes;
using Tbot.Workers;
using Tbot.Workers.Brain;
using TBot.Common.Logging;
using TBot.Model;
using TBot.Ogame.Infrastructure;
using TBot.Ogame.Infrastructure.Enums;
using TBot.Ogame.Infrastructure.Exceptions;
using TBot.Ogame.Infrastructure.Models;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using static System.Reflection.Metadata.BlobBuilder;

namespace Tbot.Services {
	public partial class TBotMain : IEquatable<TBotMain>, IAsyncDisposable, ITBotMain {
		private static readonly ConcurrentDictionary<string, bool> _anonymizeByInstance = new();
		private readonly IOgameService _ogameService;
		private readonly IFleetScheduler _fleetScheduler;
		private readonly ILoggerService<TBotMain> _logger;
		private readonly ICalculationService _helpersService;
		private readonly IWorkerFactory _workerFactory;
		private readonly ITBotOgamedBridge _tbotOgameBridge;
		private readonly SemaphoreSlim _settingsReloadSemaphore = new SemaphoreSlim(1, 1);

		private ITelegramMessenger telegramMessenger;

		private bool loggedIn = false;
		private Dictionary<string, Timer> timers = new();
		private ConcurrentDictionary<Feature, ITBotWorker> workers = new();
		private CancellationTokenSource cts = new();
		private string _telegramSolverBotToken = "";
		private long _telegramSolverChatId = 0;

	}
}
