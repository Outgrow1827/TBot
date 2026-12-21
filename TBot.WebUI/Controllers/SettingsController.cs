using Microsoft.AspNetCore.Mvc;
using TBot.WebUI.Models;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using System.Dynamic;
using Tbot.Common.Settings;
using Newtonsoft.Json.Linq;
using System.Text;
using TBot.WebUI.Services;

namespace TBot.WebUI.Controllers {
	public class SettingsController : Controller {
		private string GetCurrentDirectory() {
			return AppDomain.CurrentDomain.BaseDirectory;
		}
		public static bool DoesPropertyExist(dynamic settings, string name) {
			if (settings is ExpandoObject)
				return ((IDictionary<string, object>) settings).ContainsKey(name);

			return settings.GetType().GetProperty(name) != null;
		}
		private async Task<List<string>> GetFileNames() {
			var fileNames = new List<string>() { new FileInfo(SettingsService.GlobalSettingsPath).Name };
			var settingsFile = await SettingsService.GetSettings(SettingsService.GlobalSettingsPath);

			if (!SettingsService.IsSettingSet(settingsFile, "Instances")) {
				return fileNames;
			}

			foreach (var instance in settingsFile.Instances) {
				fileNames.Add(instance.Settings);
			}

			return fileNames;
		}

		[HttpGet]
		public async Task<IActionResult> Index() {
			var settingsModel = new SettingsModel();
			settingsModel.SettingsFiles = await GetFileNames();
			return View(settingsModel);
		}

		[HttpGet]
		public async Task<IActionResult> GetFileContent(string fileName) {
			if (!SettingsGuard.IsAllowedFile(fileName, await GetFileNames()))
				return BadRequest("File is not one of the configured settings files.");

			string fileContents = await SettingsService.GetSettingsFileContents(Path.Combine(GetCurrentDirectory(), fileName));
			var json = JToken.Parse(fileContents);
			SettingsGuard.MaskSecrets(json);
			return Json(new { data = json.ToString(Formatting.Indented) });
		}

		[HttpPost]
		public async Task<IActionResult> SaveFileContent(string fileName, string content) {
			// The page's own jQuery call always sends this header; a form posted from another site cannot.
			if (Request.Headers["X-Requested-With"] != "XMLHttpRequest")
				return BadRequest("Settings can only be saved from the Settings page.");
			if (!SettingsGuard.IsAllowedFile(fileName, await GetFileNames()))
				return BadRequest("File is not one of the configured settings files.");
			try {
				//Validate Json, if incorrect, exception is thrown and message will be sent to the user.
				var edited = JToken.Parse(content);
				var path = Path.Combine(GetCurrentDirectory(), fileName);
				SettingsGuard.RestoreSecrets(edited, JToken.Parse(await SettingsService.GetSettingsFileContents(path)));
				string jsonFormatted = edited.ToString(Formatting.Indented);
				await SettingsService.WriteSettings(path, jsonFormatted);
				return Json(new { success = true });
			} catch (Exception ex) {
				return Json(new { success = false, error = ex.Message });
			}
		}
	}
}
