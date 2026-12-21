using Microsoft.VisualStudio.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Text;
using Tbot.Common.Extensions;

namespace Tbot.Common.Settings {
	public static class SettingsService {
		public static string GlobalSettingsPath { get; set; }
		public static string LogsPath { get; set; }

		private static SettingsSemaphoreManager _settingsSemaphoreManager = new SettingsSemaphoreManager();

		public static async Task WriteSettings(string settingsPath, string content) {
			var semaphore = _settingsSemaphoreManager.GetSemaphore(settingsPath);
			using (await semaphore.WriteLockAsync()) {
				await File.WriteAllTextAsync(settingsPath, content, Encoding.Default);
			}
		}

		public static async Task<dynamic> GetSettings(string settingsPath) {
			string file = await GetSettingsFileContents(settingsPath);
			dynamic settings = JsonConvert.DeserializeObject<ExpandoObject>(file, new ExpandoObjectConverter());
			settings = ConfigObject.FromExpando(JsonNetAdapter.Transform(settings));
			return settings;
		}

		public static async Task<string> GetSettingsFileContents(string settingsPath) {
			if (File.Exists(settingsPath) == false) {
				throw new Exception($"{settingsPath} does not exist.");
			}
			var semaphore = _settingsSemaphoreManager.GetSemaphore(settingsPath);
			using (await semaphore.ReadLockAsync()) {
				// ReadWrite sharing, so an editor holding the file open doesn't make the read fail.
				using var stream = new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
				using var reader = new StreamReader(stream);
				return await reader.ReadToEndAsync();
			}
		}

		public static async Task<dynamic> GetMergedSettings(string baseSettingsPath, List<string> overlaySettingsPath) {
            string baseJson = await GetSettingsFileContents(baseSettingsPath);
			List<string> overlayJson = new();
			foreach (var overlay in overlaySettingsPath) {
				overlayJson.Add(await GetSettingsFileContents(overlay));
			}
            return GetMergedSettingsFromContents(baseJson, overlayJson);
        }

        public static dynamic GetMergedSettingsFromContents(string baseJson, List<string> overlayJson) {
            var baseObj = JsonConvert.DeserializeObject<JObject>(baseJson) ?? new JObject();
			var overlayObj = JsonConvert.DeserializeObject<JObject>(overlayJson.First()) ?? new JObject();
			foreach (var overlay in overlayJson.Skip(1)) {
				var nextOverlayObj = JsonConvert.DeserializeObject<JObject>(overlay) ?? new JObject();
				overlayObj.Merge(nextOverlayObj, new JsonMergeSettings {
					MergeArrayHandling = MergeArrayHandling.Replace,
					MergeNullValueHandling = MergeNullValueHandling.Ignore
				});
			}

            baseObj.Merge(overlayObj, new JsonMergeSettings {
                MergeArrayHandling = MergeArrayHandling.Replace,
                MergeNullValueHandling = MergeNullValueHandling.Ignore
            });

            string mergedJson = baseObj.ToString(Formatting.None);
            dynamic settings = JsonConvert.DeserializeObject<ExpandoObject>(mergedJson, new ExpandoObjectConverter());
            settings = ConfigObject.FromExpando(JsonNetAdapter.Transform(settings));
            return settings;
        }

		public static bool IsSettingSet(dynamic setting, string property) {
			try {
				var x = setting[property];
				if (x != null)
					return true;
				else
					return false;
			} catch {
				return false;
			}
		}

		public static T GetSetting<T>(dynamic setting, string property, T defValue) {
			if (IsSettingSet(setting, property))
				return (T) setting[property];
			else
				return defValue;
		}

		private class SettingsSemaphoreManager {
			// ConcurrentDictionary: the old Dictionary was read (ContainsKey + indexer) outside the lock
			// while another thread could be adding to it, which is undefined for Dictionary
			private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<AsyncReaderWriterLock>> _settingsSemaphores = new();

			public AsyncReaderWriterLock GetSemaphore(string settingsPath) {
				// Lazy so two racing callers can never end up holding two different locks for the same file
				return _settingsSemaphores.GetOrAdd(settingsPath, _ => new Lazy<AsyncReaderWriterLock>(() => new AsyncReaderWriterLock())).Value;
			}
		}

	}

}
