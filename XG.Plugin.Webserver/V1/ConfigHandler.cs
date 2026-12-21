//
//  ConfigHandler.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using XG.Config.Properties;
using XG.Plugin.Webserver.Compat.Sabnzbd;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.Http;
using XG.Business.Helper;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The settings and the file handlers. The security settings take effect at once, the host
	/// settings (bind address, port, URL base, instance name) at the next start.
	/// </summary>
	public class ConfigHandler : V1Handler
	{
		readonly Func<TimeSpan, Task> _delay;

		public ConfigHandler(WebState aState, Func<TimeSpan, Task> aDelay = null) : base(aState)
		{
			_delay = aDelay ?? (d => Task.CompletedTask);
		}

		public const string FileHandlerPasswordNeeded = "The web password is needed to change the file handlers";
		public const string FileHandlerPasswordWrong = PasswordWrong;

		ConfigResource Resource(HttpRequestData aRequest)
		{
			var policy = State.Security;
			// who asks, as the policy in effect sees it: the host's decision, or the same one made here
			var caller = aRequest.Caller ?? (aRequest.RemoteIp != null ? policy.Resolve(aRequest.RemoteIp, aRequest.ForwardedFor) : null);
			var resource = ConfigResource.From(State.Settings, policy, caller, State.SecurityEnvironment);
			var credentials = State.Credentials;
			resource.Username = credentials != null ? credentials.Username : null;
			return resource;
		}

		public HttpResponseData GetConfig(HttpRequestData aRequest)
		{
			return Ok(Resource(aRequest));
		}

		public HttpResponseData UpdateConfig(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var update = ConfigUpdate.Parse(body, errors);
			var current = State.Security;
			var environment = State.SecurityEnvironment;
			if (errors.Count == 0)
			{
				update.CheckEnvironment(current, environment, errors);
				update.CheckDownloads(State.Settings, errors);
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var next = update.SecurityOf(current);
			var certificates = CertificateValidation.Mode;
			bool certificatesChange = update.CertificateValidation.HasValue && update.CertificateValidation.Value != certificates;
			// what could lock the caller out, or opens XG wider, waits for confirm: true
			var warnings = next != null
				? SecurityChange.Warnings(current, next, aRequest.RemoteIp, aRequest.ForwardedFor, aRequest.Header("Host"))
				: new List<string>();
			if (certificatesChange)
			{
				warnings.AddRange(SecurityChange.CertificateWarnings(certificates, update.CertificateValidation.Value));
			}
			if (warnings.Count > 0 && !update.Confirm)
			{
				return Ok(new JObject
				{
					{ "message", "Confirm these changes with confirm: true: " + string.Join(" ", warnings) },
					{ "confirmationRequired", true },
					{ "changes", new JArray(warnings) }
				}, HttpStatus.BadRequest);
			}

			var settings = State.Settings;
			// what the folders were, to make them only when they change
			string readyPath = settings.ReadyPath, categoryFolders = settings.CategoryFolders;
			update.ApplyTo(settings);
			if (next != null)
			{
				SecuritySettings.ApplyTo(next, settings, environment);
			}
			settings.SaveOrUndo();
			if (update.ChangesLogging)
			{
				// at once, as Sonarr's
				FileLogging.Apply(FileLogging.EnvironmentLevel ?? ConfigResource.SavedLogLevel(settings), settings.LogSizeLimit, settings.LogRotate);
			}
			ApplyDownloads(update, settings, readyPath != settings.ReadyPath || categoryFolders != settings.CategoryFolders);
			if (certificatesChange)
			{
				// in effect from the next TLS handshake on
				CertificateValidation.Mode = update.CertificateValidation.Value;
				Log.Warn("UpdateConfig() " + aRequest.RemoteAddress + " changed Certificate Validation to " + CertificateValidation.Label(update.CertificateValidation.Value));
			}
			if (next != null)
			{
				// in effect from the next request on
				State.Security = next;
				Log.Warn("UpdateConfig() " + aRequest.RemoteAddress + " changed the security settings: authentication " + next.Method +
					", required " + next.Required + ", trusted networks " + (next.TrustedNetworks.Count > 0 ? IpNetwork.Join(next.TrustedNetworks) : "none") +
					", allowed hosts " + (Security.AllowedHosts.AllowsAny(next.AllowedHosts) ? "any" : string.Join(",", next.AllowedHosts)));
			}
			else if (!certificatesChange)
			{
				Log.Info("UpdateConfig() saved the settings");
			}
			return Ok(Resource(aRequest));
		}

		/// <summary>
		/// Settings › Downloads, at once: the next finished file goes to its category's folder, the
		/// next passive offer uses the new ports and address.
		/// </summary>
		/// <param name="aFoldersChanged">the Download Folder or the rows changed: XG makes the folders</param>
		void ApplyDownloads(ConfigUpdate aUpdate, Settings aSettings, bool aFoldersChanged)
		{
			var folders = aUpdate.ChangesCategoryFolders || aFoldersChanged ? CategoryFolders.Effective(aSettings) : null;
			var tracker = State.CompatJobTracker;
			if (tracker != null && aUpdate.ChangesCategoryFolders)
			{
				tracker.Folders = folders;
			}
			if (aFoldersChanged)
			{
				// XG makes them, for the *Arr's Remote Path Mapping to find them before the first download
				foreach (var row in folders.Folders.Where(f => f.Folder != null))
				{
					try
					{
						if (CategoryFolders.PlaceError(row.Folder, aSettings.ReadyPath) == null)
						{
							Directory.CreateDirectory(Path.Combine(aSettings.ReadyPath, row.Folder));
						}
					}
					catch (Exception ex)
					{
						Log.Error("ApplyDownloads() can not create the folder of " + row.Category + ": " + ex.Message);
					}
				}
			}
			if (aUpdate.ChangesPassiveDcc)
			{
				PassiveDcc.Apply(PassiveDcc.SavedIn(aSettings));
				// the address of the new settings, before the next passive offer
				PassiveDcc.Prepare();
			}
		}

		/// <summary>
		/// A file handler runs a command line after every download: changing them asks the web password
		/// again, also of a logged in browser and of a client the login is skipped for (a local address,
		/// External). The one place XG asks more than Sonarr, which has no such commands.
		/// </summary>
		public async Task<HttpResponseData> UpdateFileHandlers(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var handlers = errors.Count == 0 ? FileHandlerUpdate.Parse(body, errors) : null;
			string password = body != null ? new BodyReader(body, errors).String("password", PasswordChange.MaxLength) : null;
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var denied = await PasswordDenied(aRequest, password, _delay, "UpdateFileHandlers", FileHandlerPasswordNeeded, "the file handlers stay");
			if (denied != null)
			{
				return denied;
			}
			var settings = State.Settings;
			settings.SetFileHandlers(handlers);
			settings.SaveOrUndo();
			// who changed what XG runs, for the owner to find later
			Log.Warn("UpdateFileHandlers() " + aRequest.RemoteAddress + " saved " + handlers.Count + " file handlers");
			return Ok(Resource(aRequest));
		}
	}
}
