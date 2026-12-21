//
//  BackupApiTest.cs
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
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.DB;
using XG.Plugin.Webserver.Http;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class BackupApiTest : V1RouterFixture
	{
		string _dir;
		SqliteStore _store;
		List<string> _restarts;

		[SetUp]
		public void SetUpBackups()
		{
			_dir = Path.Combine(Path.GetTempPath(), "xg-backup-api-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(_dir);
			File.WriteAllText(_dir + Backups.ConfigFile, "<configuration><userSettings><XG.Config.Properties.Settings /></userSettings></configuration>");
			_store = new SqliteStore(_dir + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1));
			State.Backups = new Backups(_dir, () => "Backups", "4.0.0.0", _store, () => {});
			_restarts = new List<string>();
			State.Restart = aReason => _restarts.Add(aReason);
		}

		[TearDown]
		public void TearDownBackups()
		{
			_store.Dispose();
			try
			{
				Directory.Delete(_dir, true);
			}
			catch (IOException) {}
		}

		[Test]
		public void BackupNowListDownloadDelete()
		{
			Assert.AreEqual("[]", Send(Request("GET", "/api/v1/system/backup")).BodyText());

			var created = Send(Request("POST", "/api/v1/system/backup"));
			Assert.AreEqual(HttpStatus.Created, created.StatusCode);
			var backup = JObject.Parse(created.BodyText());
			Assert.AreEqual("manual", (string) backup["type"]);
			Assert.Greater((long) backup["size"], 0);
			int id = (int) backup["id"];
			Assert.AreEqual("/system/backup/" + id + "/file", (string) backup["path"]);

			var list = JArray.Parse(Send(Request("GET", "/api/v1/system/backup")).BodyText());
			Assert.AreEqual(id, (int) list[0]["id"], "the same id in every answer");

			var file = Send(Request("GET", "/api/v1/system/backup/" + id + "/file"));
			Assert.AreEqual(HttpStatus.OK, file.StatusCode);
			Assert.AreEqual("application/zip", file.ContentType);
			StringAssert.EndsWith((string) backup["name"], file.FilePath);
			StringAssert.Contains("attachment", file.Header("Content-Disposition"));

			Assert.AreEqual(HttpStatus.NoContent, Send(Request("DELETE", "/api/v1/system/backup/" + id)).StatusCode);
			Assert.AreEqual(HttpStatus.NotFound, Send(Request("DELETE", "/api/v1/system/backup/" + id)).StatusCode);
			Assert.AreEqual(HttpStatus.NotFound, Send(Request("GET", "/api/v1/system/backup/x/file")).StatusCode);
		}

		[Test]
		public void ARestoreRestartsXg()
		{
			int id = (int) JObject.Parse(Send(Request("POST", "/api/v1/system/backup")).BodyText())["id"];
			var restore = Send(Request("POST", "/api/v1/system/backup/restore/" + id));
			Assert.AreEqual(HttpStatus.OK, restore.StatusCode);
			Assert.AreEqual(true, (bool) JObject.Parse(restore.BodyText())["restartRequired"]);
			CollectionAssert.AreEqual(new[] { "the restore of a backup" }, _restarts);
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.RestoreSuffix));
		}

		[Test]
		public void AnUploadThatIsNoBackupIsRefused()
		{
			var request = Request("POST", "/api/v1/system/backup/restore/upload");
			request.Body = Encoding.ASCII.GetBytes("no zip");
			var answer = Send(request);
			Assert.AreEqual(HttpStatus.BadRequest, answer.StatusCode);
			StringAssert.Contains("It is no zip file", answer.BodyText());
			Assert.IsEmpty(_restarts);
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"));
		}

		[Test]
		public void TheBackupSettings()
		{
			var config = JObject.Parse(Send(Request("GET", "/api/v1/config")).BodyText());
			Assert.AreEqual("Backups", (string) config["backupFolder"]);
			Assert.AreEqual(7, (int) config["backupInterval"]);
			Assert.AreEqual(28, (int) config["backupRetention"]);

			// Sonarr's ranges
			Assert.AreEqual(HttpStatus.BadRequest, Send(Request("PUT", "/api/v1/config", "{\"backupInterval\":8}")).StatusCode);
			Assert.AreEqual(HttpStatus.BadRequest, Send(Request("PUT", "/api/v1/config", "{\"backupRetention\":0}")).StatusCode);
			Assert.AreEqual(HttpStatus.BadRequest, Send(Request("PUT", "/api/v1/config", "{\"backupFolder\":\" \"}")).StatusCode);

			var saved = Send(Request("PUT", "/api/v1/config", "{\"backupFolder\":\" /backups \",\"backupInterval\":1,\"backupRetention\":90}"));
			Assert.AreEqual(HttpStatus.OK, saved.StatusCode, saved.BodyText());
			Assert.AreEqual("/backups", State.Settings.BackupFolder);
			Assert.AreEqual(1, State.Settings.BackupInterval);
			Assert.AreEqual(90, State.Settings.BackupRetention);
		}

		[Test]
		public void BehindTheLogin()
		{
			foreach (var route in new[] { "GET /api/v1/system/backup", "POST /api/v1/system/backup", "GET /api/v1/system/backup/1/file",
				"DELETE /api/v1/system/backup/1", "POST /api/v1/system/backup/restore/1", "POST /api/v1/system/backup/restore/upload" })
			{
				var parts = route.Split(' ');
				Assert.AreEqual(HttpStatus.Unauthorized, Send(Request(parts[0], parts[1], aLoggedIn: false)).StatusCode, route);
			}
			// a write without the header of the interface
			Assert.AreEqual(HttpStatus.Forbidden, Send(Request("POST", "/api/v1/system/backup/restore/upload", aRequestedWith: false)).StatusCode);
			Assert.IsNotNull(Router.Denied(Request("POST", "/api/v1/system/backup/restore/upload", aLoggedIn: false)));
			Assert.IsNull(Router.Denied(Request("POST", "/api/v1/system/backup/restore/upload")));
		}
	}
}
