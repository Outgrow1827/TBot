using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using TBot.Ogame.Infrastructure.Models;
using TBot.Ogame.Infrastructure.Enums;

namespace TBot.Model {
	// Shared farm state: cross-process mutex, save and reload of the shared file.
	public partial class SharedFarmState {
		private static Mutex CreateNamedMutex()
		{
			try
			{
				return new Mutex(false, MUTEX_GLOBAL_NAME);
			}
			catch
			{
				return new Mutex(false, MUTEX_LOCAL_NAME);
			}
		}

		private static bool WithCrossProcessMutex(TimeSpan timeout, Action action)
		{
			using (var mutex = CreateNamedMutex())
			{
				try
				{
					if (!mutex.WaitOne(timeout))
						return false;

					try
					{
						action();
						return true;
					}
					finally
					{
						try { mutex.ReleaseMutex(); } catch { }
					}
				}
				catch (AbandonedMutexException)
				{
					try
					{
						action();
						return true;
					}
					finally
					{
						try { mutex.ReleaseMutex(); } catch { }
					}
				}
				catch
				{
					return false;
				}
			}
		}

		public void Save()
		{
			if (string.IsNullOrEmpty(_filePath))
				return;

			WithCrossProcessMutex(TimeSpan.FromSeconds(5), () =>
			{
				SaveNoMutex();
			});
		}

		private void SaveNoMutex()
		{
			lock (_globalLock)
			{
				LastUpdated = DateTime.UtcNow;
				CleanupExpiredEntries();

				string tempPath = _filePath + ".tmp";
				string backupPath = _filePath + ".bak";

				try
				{
					string json = JsonConvert.SerializeObject(this, Formatting.Indented);
					File.WriteAllText(tempPath, json);

					try
					{
						if (File.Exists(_filePath))
							File.Replace(tempPath, _filePath, backupPath, ignoreMetadataErrors: true);
						else
							File.Move(tempPath, _filePath);
					}
					catch
					{
						if (File.Exists(_filePath))
							File.Delete(_filePath);

						File.Move(tempPath, _filePath);
					}
				}
				catch
				{
					if (File.Exists(tempPath))
					{
						try { File.Delete(tempPath); } catch { }
					}
				}
			}
		}

		public void Reload()
		{
			if (string.IsNullOrEmpty(_filePath))
				return;

			var fresh = LoadFromFile(_filePath);
			fresh._filePath = _filePath;

			Version = fresh.Version;
			LastUpdated = fresh.LastUpdated;
			Instances = fresh.Instances;
			ScannedTargets = fresh.ScannedTargets;
			ClaimedAttacks = fresh.ClaimedAttacks;
		}
	}
}
