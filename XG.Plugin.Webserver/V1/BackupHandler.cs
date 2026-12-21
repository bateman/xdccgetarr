//
//  BackupHandler.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  This program is free software; you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation; either version 2 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program; if not, write to the Free Software
//  Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA 02111-1307 USA
//

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using XG.Business.Helper;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// System → Backup, as Sonarr's BackupController: the backups, Backup Now, a backup's zip,
	/// Delete, and Restore from one of them or from an upload, after which XG restarts. A restore
	/// replaces xg.config, its file handlers too, which run command lines: it asks for the web
	/// password every time, as changing the file handlers does, also of a logged in browser and of
	/// a client the login is skipped for.
	/// </summary>
	public class BackupHandler : V1Handler
	{
		readonly Func<TimeSpan, Task> _delay;

		public BackupHandler(WebState aState, Func<TimeSpan, Task> aDelay = null) : base(aState)
		{
			_delay = aDelay ?? (d => Task.CompletedTask);
		}

		public const string UploadPath = "/system/backup/restore/upload";

		/// <summary>the web password of an upload, whose body is the zip: percent-encoded (a header is Latin-1), never in the query, which proxies log</summary>
		public const string PasswordHeader = "X-XG-Password";

		public const string RestorePasswordNeeded = "The web password is needed to restore a backup";
		public const string RestorePasswordWrong = "The password is wrong";

		/// <summary>
		/// null when aPassword is XG's web password; else the 401 with passwordRequired, after the
		/// delay of a wrong login, and one WARN without the password.
		/// </summary>
		async Task<HttpResponseData> PasswordDenied(HttpRequestData aRequest, string aPassword)
		{
			if (!string.IsNullOrEmpty(aPassword) && Auth.FixedTimeEquals(Auth.HashPassword(State.Salt, aPassword), State.PasswortHash))
			{
				return null;
			}
			Log.Warn("Restore() " + (string.IsNullOrEmpty(aPassword) ? "no" : "a wrong") + " password from " + aRequest.RemoteAddress + ": nothing is restored");
			// slow, as a wrong login; passwordRequired: the browser stays logged in
			await _delay(Auth.FailedLoginDelay);
			return Ok(new JObject
			{
				{ "message", string.IsNullOrEmpty(aPassword) ? RestorePasswordNeeded : RestorePasswordWrong },
				{ "passwordRequired", true }
			}, HttpStatus.Unauthorized);
		}

		static string HeaderPassword(HttpRequestData aRequest)
		{
			string value = aRequest.Header(PasswordHeader);
			if (string.IsNullOrEmpty(value) || value.Length > 3 * PasswordChange.MaxLength)
			{
				return null;
			}
			try
			{
				return Uri.UnescapeDataString(value);
			}
			catch (UriFormatException)
			{
				return null;
			}
		}

		/// <summary>
		/// The password check of an upload, before the host reads its body: null when it may go on.
		/// </summary>
		public Task<HttpResponseData> UploadDenied(HttpRequestData aRequest)
		{
			return PasswordDenied(aRequest, HeaderPassword(aRequest));
		}

		Backups Backups
		{
			get { return State.Backups; }
		}

		/// <summary>a backup's id: the same for its type and name in every run, as the page keeps it</summary>
		public static int IdOf(BackupFile aFile)
		{
			byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(aFile.Type + "/" + aFile.Name));
			return BitConverter.ToInt32(hash, 0) & int.MaxValue;
		}

		static BackupResource ToResource(BackupFile aFile)
		{
			int id = IdOf(aFile);
			return new BackupResource
			{
				Id = id,
				Name = aFile.Name,
				Path = "/system/backup/" + id + "/file",
				Type = aFile.Type.ToString().ToLowerInvariant(),
				Size = aFile.Size,
				Time = aFile.Time
			};
		}

		IList<BackupFile> All()
		{
			return Backups != null ? Backups.List() : new List<BackupFile>();
		}

		BackupFile Find(HttpRequestData aRequest)
		{
			int id;
			if (!int.TryParse(aRequest.RouteValue("id"), out id))
			{
				return null;
			}
			return All().FirstOrDefault(f => IdOf(f) == id);
		}

		public HttpResponseData ListBackups(HttpRequestData aRequest)
		{
			return Ok(All().Select(ToResource).ToList());
		}

		public HttpResponseData CreateBackup(HttpRequestData aRequest)
		{
			if (Backups == null)
			{
				return Error(HttpStatus.InternalServerError, "XG has no store to back up");
			}
			var file = Backups.Create(BackupType.Manual);
			Log.Info("CreateBackup() " + aRequest.RemoteAddress + " made " + file.Name);
			return Ok(ToResource(file), HttpStatus.Created);
		}

		public HttpResponseData DeleteBackup(HttpRequestData aRequest)
		{
			var file = Find(aRequest);
			if (file == null)
			{
				return Error(HttpStatus.NotFound, "no such backup");
			}
			Backups.Remove(file);
			return NoContent();
		}

		public HttpResponseData GetBackupFile(HttpRequestData aRequest)
		{
			var file = Find(aRequest);
			if (file == null)
			{
				return Error(HttpStatus.NotFound, "no such backup");
			}
			var response = new HttpResponseData(HttpStatus.OK) { ContentType = "application/zip", FilePath = file.Path };
			response.Headers["Content-Disposition"] = "attachment; filename=\"" + file.Name + "\"";
			response.Headers["Cache-Control"] = "no-store";
			return response;
		}

		/// <summary>the body is {password}</summary>
		public async Task<HttpResponseData> RestoreBackup(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			string password = null;
			JToken token;
			if (body != null && body.TryGetValue("password", out token))
			{
				if (token.Type == JTokenType.String && ((string) token).Length <= PasswordChange.MaxLength)
				{
					password = (string) token;
				}
				else
				{
					errors.Add("password must be a string of at most " + PasswordChange.MaxLength + " characters");
				}
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var denied = await PasswordDenied(aRequest, password);
			if (denied != null)
			{
				return denied;
			}
			var file = Find(aRequest);
			if (file == null)
			{
				return Error(HttpStatus.NotFound, "no such backup");
			}
			return Restore(aRequest, file.Path, file.Name);
		}

		/// <summary>the zip as the body, the password in PasswordHeader: the host checks it before it writes the body to UploadPath</summary>
		public async Task<HttpResponseData> RestoreUpload(HttpRequestData aRequest)
		{
			var denied = await UploadDenied(aRequest);
			if (denied != null)
			{
				return denied;
			}
			if (Backups == null)
			{
				return Error(HttpStatus.InternalServerError, "XG has no store to restore");
			}
			if (aRequest.UploadPath != null)
			{
				return Restore(aRequest, aRequest.UploadPath, "an upload");
			}
			if (aRequest.Body == null || aRequest.Body.Length == 0)
			{
				return Error(HttpStatus.BadRequest, "The body must be the zip of a backup");
			}
			string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-upload-" + Guid.NewGuid().ToString("N") + ".zip");
			try
			{
				File.WriteAllBytes(path, aRequest.Body);
				return Restore(aRequest, path, "an upload");
			}
			finally
			{
				File.Delete(path);
			}
		}

		HttpResponseData Restore(HttpRequestData aRequest, string aZip, string aName)
		{
			try
			{
				Backups.PrepareRestore(aZip);
			}
			catch (BackupException ex)
			{
				Log.Warn("Restore() " + aRequest.RemoteAddress + " " + aName + ": " + ex.Message);
				return Error(HttpStatus.BadRequest, ex.Message);
			}
			Log.Warn("Restore() " + aRequest.RemoteAddress + " restored " + aName + ": XG restarts");
			var restart = State.Restart;
			if (restart != null)
			{
				restart("the restore of a backup");
			}
			return Ok(new RestoreResource { RestartRequired = true });
		}
	}

	public class BackupResource
	{
		public int Id { get; set; }
		public string Name { get; set; }
		/// <summary>the zip, below /api/v1</summary>
		public string Path { get; set; }
		/// <summary>manual or scheduled</summary>
		public string Type { get; set; }
		public long Size { get; set; }
		public DateTime Time { get; set; }
	}

	public class RestoreResource
	{
		public bool RestartRequired { get; set; }
	}
}
