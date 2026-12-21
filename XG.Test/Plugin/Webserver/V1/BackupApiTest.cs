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

			var file = Send(Download(id, Password));
			Assert.AreEqual(HttpStatus.OK, file.StatusCode);
			Assert.AreEqual("application/zip", file.ContentType);
			StringAssert.EndsWith((string) backup["name"], file.FilePath);
			StringAssert.Contains("attachment", file.Header("Content-Disposition"));

			Assert.AreEqual(HttpStatus.NoContent, Send(Request("DELETE", "/api/v1/system/backup/" + id)).StatusCode);
			Assert.AreEqual(HttpStatus.NotFound, Send(Request("DELETE", "/api/v1/system/backup/" + id)).StatusCode);
			Assert.AreEqual(HttpStatus.NotFound, Send(Download(null, Password)).StatusCode);
		}

		// the web password of the fixture
		const string Password = "xgisgreat";

		static HttpRequestData Download(int? aId, string aPassword, string aQuery = "", bool aLoggedIn = true)
		{
			var request = Request("GET", "/api/v1/system/backup/" + (aId.HasValue ? aId.ToString() : "x") + "/file" + aQuery, aLoggedIn: aLoggedIn);
			if (aPassword != null)
			{
				request.Headers["X-XG-Password"] = Uri.EscapeDataString(aPassword);
			}
			return request;
		}

		static void AssertNothingServed(HttpResponseData aAnswer, string aMessage)
		{
			Assert.AreEqual(HttpStatus.Unauthorized, aAnswer.StatusCode);
			Assert.IsNull(aAnswer.FilePath, "no zip");
			Assert.AreNotEqual("application/zip", aAnswer.ContentType);
			var body = JObject.Parse(aAnswer.BodyText());
			Assert.AreEqual(true, (bool) body["passwordRequired"]);
			Assert.AreEqual(aMessage, (string) body["message"]);
		}

		[Test]
		public void ADownloadAsksForTheWebPassword()
		{
			int id = (int) JObject.Parse(Send(Request("POST", "/api/v1/system/backup")).BodyText())["id"];

			// the login cookie alone is not enough
			AssertNothingServed(Send(Download(id, null)), "The web password is needed to download a backup");
			AssertNothingServed(Send(Download(id, "")), "The web password is needed to download a backup");
			AssertNothingServed(Send(Download(id, "wrong")), "The password is wrong");
			// a password in the query is not read
			AssertNothingServed(Send(Download(id, null, "?password=" + Password)), "The web password is needed to download a backup");
			AssertNothingServed(Send(Download(id, null, "?X-XG-Password=" + Password)), "The web password is needed to download a backup");
			// a malformed percent-encoding is a wrong password, not an error
			foreach (string malformed in new[] { "%zz", "%C3", "%" })
			{
				var request = Download(id, null);
				request.Headers["X-XG-Password"] = malformed;
				AssertNothingServed(Send(request), "The password is wrong");
			}
			Assert.AreEqual(8, Delays.Count, "each refusal waits as a wrong login");
			// nor does the password say whether a backup is there
			AssertNothingServed(Send(Download(null, "wrong")), "The password is wrong");

			// and no password without the login
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Download(id, Password, aLoggedIn: false)).StatusCode);
			Assert.IsNull(Send(Download(id, Password, aLoggedIn: false)).FilePath);

			var file = Send(Download(id, Password));
			Assert.AreEqual(HttpStatus.OK, file.StatusCode);
			Assert.AreEqual("application/zip", file.ContentType);
			Assert.IsTrue(File.Exists(file.FilePath));
		}

		void AssertPasswordRequired(HttpResponseData aAnswer, string aMessage)
		{
			Assert.AreEqual(HttpStatus.Unauthorized, aAnswer.StatusCode);
			var body = JObject.Parse(aAnswer.BodyText());
			Assert.AreEqual(true, (bool) body["passwordRequired"]);
			Assert.AreEqual(aMessage, (string) body["message"]);
			Assert.IsEmpty(_restarts);
			Assert.IsEmpty(Directory.GetFiles(_dir, "*.restore"), "nothing is staged");
		}

		[Test]
		public void ARestoreAsksForTheWebPassword()
		{
			int id = (int) JObject.Parse(Send(Request("POST", "/api/v1/system/backup")).BodyText())["id"];
			string path = "/api/v1/system/backup/restore/" + id;

			// the login cookie alone is not enough
			AssertPasswordRequired(Send(Request("POST", path)), "The web password is needed to restore a backup");
			AssertPasswordRequired(Send(Request("POST", path, "{\"password\":\"\"}")), "The web password is needed to restore a backup");
			AssertPasswordRequired(Send(Request("POST", path, "{\"password\":\"wrong\"}")), "The password is wrong");
			Assert.AreEqual(3, Delays.Count, "each refusal waits as a wrong login");
			Assert.AreEqual(HttpStatus.BadRequest, Send(Request("POST", path, "{\"password\":5}")).StatusCode);

			// and no password without the login
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("POST", path, "{\"password\":\"" + Password + "\"}", aLoggedIn: false)).StatusCode);
			Assert.IsEmpty(_restarts);

			Assert.AreEqual(HttpStatus.OK, Send(Request("POST", path, "{\"password\":\"" + Password + "\"}")).StatusCode);
			CollectionAssert.AreEqual(new[] { "the restore of a backup" }, _restarts);
		}

		HttpRequestData Upload(string aPassword, byte[] aBody, bool aLoggedIn = true)
		{
			var request = Request("POST", "/api/v1/system/backup/restore/upload", aLoggedIn: aLoggedIn);
			if (aPassword != null)
			{
				request.Headers["X-XG-Password"] = Uri.EscapeDataString(aPassword);
			}
			request.Body = aBody;
			return request;
		}

		[Test]
		public void AnUploadAsksForTheWebPasswordBeforeItsBody()
		{
			string name = (string) JObject.Parse(Send(Request("POST", "/api/v1/system/backup")).BodyText())["name"];
			var zip = File.ReadAllBytes(Path.Combine(_dir, "Backups", "manual", name));

			AssertPasswordRequired(Send(Upload(null, zip)), "The web password is needed to restore a backup");
			AssertPasswordRequired(Send(Upload("wrong", zip)), "The password is wrong");
			// what the host asks before it reads the body
			Assert.AreEqual(HttpStatus.Unauthorized, Router.UploadDenied(Upload(null, null, aLoggedIn: false)).Result.StatusCode);
			Assert.AreEqual(true, (bool) JObject.Parse(Router.UploadDenied(Upload("wrong", null)).Result.BodyText())["passwordRequired"]);
			Assert.IsNull(Router.UploadDenied(Upload(Password, null)).Result);
			// a password in the query is not read
			var query = Request("POST", "/api/v1/system/backup/restore/upload?password=" + Password);
			query.Body = zip;
			AssertPasswordRequired(Send(query), "The web password is needed to restore a backup");

			Assert.AreEqual(HttpStatus.OK, Send(Upload(Password, zip)).StatusCode);
			CollectionAssert.AreEqual(new[] { "the restore of a backup" }, _restarts);
		}

		[Test]
		public void ARestoreRestartsXg()
		{
			int id = (int) JObject.Parse(Send(Request("POST", "/api/v1/system/backup")).BodyText())["id"];
			var restore = Send(Request("POST", "/api/v1/system/backup/restore/" + id, "{\"password\":\"" + Password + "\"}"));
			Assert.AreEqual(HttpStatus.OK, restore.StatusCode);
			Assert.AreEqual(true, (bool) JObject.Parse(restore.BodyText())["restartRequired"]);
			CollectionAssert.AreEqual(new[] { "the restore of a backup" }, _restarts);
			Assert.IsTrue(File.Exists(_dir + Backups.DatabaseFile + Backups.RestoreSuffix));
		}

		[Test]
		public void AnUploadThatIsNoBackupIsRefused()
		{
			var answer = Send(Upload(Password, Encoding.ASCII.GetBytes("no zip")));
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
			// never where the UI's files are served without the login
			foreach (string folder in new[] { "ui", "ui/manual" })
			{
				string full = new JValue(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, folder)).ToString(Newtonsoft.Json.Formatting.None);
				var refused = Send(Request("PUT", "/api/v1/config", "{\"backupFolder\":" + full + "}"));
				Assert.AreEqual(HttpStatus.BadRequest, refused.StatusCode, folder);
				StringAssert.Contains("inside XG's ui folder", refused.BodyText());
			}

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
			Assert.AreEqual(HttpStatus.Forbidden, Router.UploadDenied(Request("POST", "/api/v1/system/backup/restore/upload", aRequestedWith: false)).Result.StatusCode);
		}
	}
}
