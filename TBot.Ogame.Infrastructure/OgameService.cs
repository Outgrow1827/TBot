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

	public partial class OgameService : IOgameService {

		private readonly ILoggerService<OgameService> _logger;
		private HttpClient _client;
		private Process? _ogamedProcess;
		private string _username;

		private Credentials _credentials;
		private Device _device;
		private string _host;
		private int _port;
		private string _captchaKey;
		private string _telegramSolverBotToken;
		private long _telegramSolverChatId;
		private ProxySettings _proxySettings;
		private string _cookiesPath;

		public event EventHandler OnError;

		bool _mustKill = false;	// used whenever we want to actually kill ogamed

		public OgameService(ILoggerService<OgameService> logger) {
			_logger = logger;
		}

	}
}
