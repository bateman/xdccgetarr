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
using XG.Business.Helper;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// System → Backup, as Sonarr's BackupController: the backups, Backup Now, a backup's zip,
	/// Delete, and Restore from one of them or from an upload, after which XG restarts.
	/// </summary>
	public class BackupHandler : V1Handler
	{
		public BackupHandler(WebState aState) : base(aState) {}

		public const string UploadPath = "/system/backup/restore/upload";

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

		public HttpResponseData RestoreBackup(HttpRequestData aRequest)
		{
			var file = Find(aRequest);
			if (file == null)
			{
				return Error(HttpStatus.NotFound, "no such backup");
			}
			return Restore(aRequest, file.Path, file.Name);
		}

		/// <summary>the zip as the body: the host writes a large one to UploadPath</summary>
		public HttpResponseData RestoreUpload(HttpRequestData aRequest)
		{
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
		/// <summary>manual, scheduled or update</summary>
		public string Type { get; set; }
		public long Size { get; set; }
		public DateTime Time { get; set; }
	}

	public class RestoreResource
	{
		public bool RestartRequired { get; set; }
	}
}
