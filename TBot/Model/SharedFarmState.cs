using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;

namespace TBot.Model
{

	public class FarmBotInstance
	{
		public string Name { get; set; }
		public DateTime LastHeartbeat { get; set; }
		public bool IsActive { get; set; }

		public bool IsAlive(TimeSpan timeout)
		{
			return (DateTime.UtcNow - LastHeartbeat) < timeout;
		}
	}

	public class ScannedTarget
	{
		public string Coord { get; set; }
		public string ScannedBy { get; set; }
		public DateTime ScannedAt { get; set; }
		public DateTime ExpiresAt { get; set; }
		public long TotalResources { get; set; }
		public bool HasFleet { get; set; }
		public bool HasDefense { get; set; }

		public bool IsExpired()
		{
			return DateTime.UtcNow >= ExpiresAt;
		}

		public Coordinate GetCoordinate()
		{
			if (string.IsNullOrWhiteSpace(Coord))
				return null;

			var parts = Coord.Split(':');
			if (parts.Length != 3)
				return null;

			if (!int.TryParse(parts[0], out var g)) return null;
			if (!int.TryParse(parts[1], out var s)) return null;
			if (!int.TryParse(parts[2], out var p)) return null;

			return new Coordinate
			{
				Galaxy = g,
				System = s,
				Position = p,
				Type = Celestials.Planet
			};
		}
	}

	public class ClaimedAttack
	{
		public string Coord { get; set; }
		public string ClaimedBy { get; set; }
		public DateTime ClaimedAt { get; set; }
		public DateTime? AttackSentAt { get; set; }
		public DateTime ReturnsAt { get; set; }

		public bool IsExpired()
		{
			if (DateTime.UtcNow >= ReturnsAt)
				return true;

			if (!AttackSentAt.HasValue && (DateTime.UtcNow - ClaimedAt).TotalHours > 2)
				return true;

			return false;
		}

		public Coordinate GetCoordinate()
		{
			if (string.IsNullOrWhiteSpace(Coord))
				return null;

			var parts = Coord.Split(':');
			if (parts.Length != 3)
				return null;

			if (!int.TryParse(parts[0], out var g)) return null;
			if (!int.TryParse(parts[1], out var s)) return null;
			if (!int.TryParse(parts[2], out var p)) return null;

			return new Coordinate
			{
				Galaxy = g,
				System = s,
				Position = p,
				Type = Celestials.Planet
			};
		}
	}

	public partial class SharedFarmState
	{
		private const string DEFAULT_FILENAME = "shared_farm_state.json";
		private const int MAX_RETRY_ATTEMPTS = 5;
		private const int RETRY_DELAY_MS = 100;
		private const string MUTEX_GLOBAL_NAME = @"Global\TBot_SharedFarmState_Mutex";
		private const string MUTEX_LOCAL_NAME = @"Local\TBot_SharedFarmState_Mutex";

		public string Version { get; set; } = "1.1";
		public DateTime LastUpdated { get; set; }
		public List<FarmBotInstance> Instances { get; set; }
		public List<ScannedTarget> ScannedTargets { get; set; }
		public List<ClaimedAttack> ClaimedAttacks { get; set; }

		private static readonly object _globalLock = new object();
		private string _filePath;

		public SharedFarmState()
		{
			Instances = new List<FarmBotInstance>();
			ScannedTargets = new List<ScannedTarget>();
			ClaimedAttacks = new List<ClaimedAttack>();
			LastUpdated = DateTime.UtcNow;
		}

		public static SharedFarmState Initialize(string instanceName = null)
		{
			string dataFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
			if (!Directory.Exists(dataFolder))
				Directory.CreateDirectory(dataFolder);

			string filePath = Path.Combine(dataFolder, DEFAULT_FILENAME);
			var state = LoadFromFile(filePath);
			state._filePath = filePath;

			if (!string.IsNullOrEmpty(instanceName))
			{
				state.UpdateInstanceHeartbeat(instanceName);
				state.Save();
			}

			return state;
		}

		private static SharedFarmState LoadFromFile(string filePath)
		{
			lock (_globalLock)
			{
				if (!File.Exists(filePath))
					return new SharedFarmState();

				for (int attempt = 0; attempt < MAX_RETRY_ATTEMPTS; attempt++)
				{
					try
					{
						string json = File.ReadAllText(filePath);
						var state = JsonConvert.DeserializeObject<SharedFarmState>(json);

						if (state != null)
						{
							state._filePath = filePath;
							state.CleanupExpiredEntries();
							return state;
						}
					}
					catch (IOException) when (attempt < MAX_RETRY_ATTEMPTS - 1)
					{
						Thread.Sleep(RETRY_DELAY_MS * (attempt + 1));
					}
					catch (JsonException)
					{
						try
						{
							string backupPath = filePath + ".corrupt." + DateTime.UtcNow.Ticks;
							File.Move(filePath, backupPath);
						}
						catch {}
						return new SharedFarmState();
					}
					catch
					{
						return new SharedFarmState();
					}
				}

				return new SharedFarmState();
			}
		}

		public void UpdateInstanceHeartbeat(string instanceName)
		{
			var instance = Instances.FirstOrDefault(i => i.Name == instanceName);
			if (instance == null)
			{
				instance = new FarmBotInstance
				{
					Name = instanceName,
					IsActive = true
				};
				Instances.Add(instance);
			}

			instance.LastHeartbeat = DateTime.UtcNow;
			instance.IsActive = true;
		}

		public List<FarmBotInstance> GetActiveBots()
		{
			return Instances.Where(i => i.IsAlive(TimeSpan.FromMinutes(5))).ToList();
		}

		private void CleanupExpiredEntries()
		{
			ScannedTargets.RemoveAll(s => s.IsExpired());
			ClaimedAttacks.RemoveAll(c => c.IsExpired());

			foreach (var instance in Instances)
			{
				if (!instance.IsAlive(TimeSpan.FromMinutes(5)))
					instance.IsActive = false;
			}
		}

		public string GetStats()
		{
			CleanupExpiredEntries();
			return $"Instances: {Instances.Count(i => i.IsActive)} active, " +
			       $"Scanned: {ScannedTargets.Count}, " +
			       $"Claims: {ClaimedAttacks.Count}";
		}

	}
}
