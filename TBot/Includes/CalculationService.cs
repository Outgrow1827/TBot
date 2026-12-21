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

	public partial class CalculationService : ICalculationService {
		private readonly ILoggerService<CalculationService> _logger;
		private readonly IOgameService _ogameService;

		public CalculationService(ILoggerService<CalculationService> logger,
			IOgameService ogameService) {
			_logger = logger;
			_ogameService = ogameService;
		}

	}
}
