//
//  V1HandlersTest.cs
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
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// A few routes of each area of the web API v1, through the router.
	/// </summary>
	[TestFixture]
	public class V1HandlersTest : V1RouterFixture
	{
		string AddServer(string aName)
		{
			var response = Send("POST", "/api/v1/servers", "{\"name\":\"" + aName + "\"}");
			Assert.AreEqual(HttpStatus.Created, response.StatusCode, response.BodyText());
			return (string)Body(response)["guid"];
		}

		[Test]
		public void ServersAreAddedChangedAndDeleted()
		{
			string guid = AddServer(" irc.test ");
			var server = State.Servers.All.Single();
			Assert.AreEqual("irc.test", server.Name);
			Assert.AreEqual(6667, server.Port);
			Assert.AreEqual(server.Guid.ToString(), guid);

			var list = (JArray)Body(Send("GET", "/api/v1/servers"));
			Assert.AreEqual(1, list.Count);
			Assert.AreEqual("irc.test", (string)list[0]["name"]);

			AssertError(Send("POST", "/api/v1/servers", "{\"name\":\"irc.test\"}"), HttpStatus.BadRequest, "There is a server with this name already");
			AssertError(Send("POST", "/api/v1/servers", "{\"name\":\"irc test\"}"), HttpStatus.BadRequest, "name is required, without spaces");
			AssertError(Send("POST", "/api/v1/servers", "{\"name\":\"irc.other\",\"port\":0}"), HttpStatus.BadRequest, "port must be a whole number from 1 to 65535");

			var updated = Send("PUT", "/api/v1/servers/" + guid, "{\"enabled\":false}");
			Assert.AreEqual(HttpStatus.OK, updated.StatusCode);
			Assert.IsFalse((bool)Body(updated)["enabled"]);
			Assert.IsFalse(server.Enabled);
			AssertError(Send("PUT", "/api/v1/servers/" + guid, ""), HttpStatus.BadRequest, "enabled is required");
			AssertError(Send("PUT", "/api/v1/servers/" + guid, "{\"enabled\":\"no\"}"), HttpStatus.BadRequest, "enabled must be true or false");
			AssertError(Send("PUT", "/api/v1/servers/not-a-guid", "{\"enabled\":true}"), HttpStatus.BadRequest, "Invalid guid");
			AssertError(Send("DELETE", "/api/v1/servers/" + Guid.NewGuid()), HttpStatus.NotFound, "Unknown guid");

			var deleted = Send("DELETE", "/api/v1/servers/" + guid.ToUpperInvariant());
			Assert.AreEqual(HttpStatus.NoContent, deleted.StatusCode);
			Assert.IsNull(deleted.Body);
			CollectionAssert.IsEmpty(State.Servers.All);
		}

		[Test]
		public void TlsServersDefaultTo6697()
		{
			AddServer("ircs://irc.test");
			Assert.AreEqual(6697, State.Servers.All.Single().Port);
		}

		[Test]
		public void ChannelsAreAddedChangedAndDeleted()
		{
			string serverGuid = AddServer("irc.test");
			var added = Send("POST", "/api/v1/channels", "{\"serverGuid\":\"" + serverGuid + "\",\"name\":\"test\"}");
			Assert.AreEqual(HttpStatus.Created, added.StatusCode, added.BodyText());
			Assert.AreEqual("#test", (string)Body(added)["name"]);
			string guid = (string)Body(added)["guid"];

			AssertError(Send("POST", "/api/v1/channels", "{\"serverGuid\":\"" + serverGuid + "\",\"name\":\"#test\"}"), HttpStatus.BadRequest, "The server has this channel already");
			AssertError(Send("POST", "/api/v1/channels", "{\"name\":\"#test\"}"), HttpStatus.BadRequest, "serverGuid is required");
			AssertError(Send("POST", "/api/v1/channels", "{\"serverGuid\":\"" + Guid.NewGuid() + "\",\"name\":\"#test\"}"), HttpStatus.NotFound, "Unknown server");

			Assert.AreEqual(1, ((JArray)Body(Send("GET", "/api/v1/channels?server=" + serverGuid))).Count);
			Assert.AreEqual(1, ((JArray)Body(Send("GET", "/api/v1/channels"))).Count);
			AssertError(Send("GET", "/api/v1/channels?server=" + Guid.NewGuid()), HttpStatus.NotFound, "Unknown guid");

			var updated = Send("PUT", "/api/v1/channels/" + guid, "{\"askForVersion\":true}");
			Assert.AreEqual(HttpStatus.OK, updated.StatusCode, updated.BodyText());
			Assert.IsTrue((bool)Body(updated)["askForVersion"]);
			AssertError(Send("PUT", "/api/v1/channels/" + guid, "{}"), HttpStatus.BadRequest, "enabled, askForVersion or messageAfterConnect is required");

			CollectionAssert.IsEmpty((JArray)Body(Send("GET", "/api/v1/bots")));

			Assert.AreEqual(HttpStatus.NoContent, Send("DELETE", "/api/v1/channels/" + guid).StatusCode);
			CollectionAssert.IsEmpty(State.Servers.All.Single().Channels);
		}

		[Test]
		public void SearchesAreAddedChangedAndDeleted()
		{
			var added = Send("POST", "/api/v1/searches", "{\"name\":\"alice\",\"size\":100}");
			Assert.AreEqual(HttpStatus.Created, added.StatusCode, added.BodyText());
			string guid = (string)Body(added)["guid"];
			// the same search again is the one there
			var again = Send("POST", "/api/v1/searches", "{\"name\":\"alice\",\"size\":100}");
			Assert.AreEqual(HttpStatus.OK, again.StatusCode);
			Assert.AreEqual(guid, (string)Body(again)["guid"]);
			Assert.AreEqual(1, ((JArray)Body(Send("GET", "/api/v1/searches"))).Count);

			var updated = Send("PUT", "/api/v1/searches/" + guid, "{\"name\":\"bob\"}");
			Assert.AreEqual(HttpStatus.OK, updated.StatusCode, updated.BodyText());
			Assert.AreEqual("bob", (string)Body(updated)["name"]);
			AssertError(Send("POST", "/api/v1/searches", "{}"), HttpStatus.BadRequest, "name is required");
			AssertError(Send("PUT", "/api/v1/searches/" + guid, "{}"), HttpStatus.BadRequest, "name or size is required");

			Assert.AreEqual(HttpStatus.NoContent, Send("DELETE", "/api/v1/searches/" + guid).StatusCode);
			CollectionAssert.IsEmpty(State.Searches.All);
		}

		[Test]
		public void ApiKeysAreAddedChangedAndDeleted()
		{
			var added = Send("POST", "/api/v1/apikeys", "{\"name\":\" Sonarr \"}");
			Assert.AreEqual(HttpStatus.Created, added.StatusCode, added.BodyText());
			var apiKey = State.ApiKeys.All.Single();
			Assert.AreEqual("Sonarr", apiKey.Name);
			// a new key starts disabled
			Assert.IsFalse((bool)Body(added)["enabled"]);
			string id = (string)Body(added)["id"];
			Assert.AreEqual(Map.ApiKeyId(apiKey.Guid), id);

			AssertError(Send("POST", "/api/v1/apikeys", "{\"name\":\"Sonarr\"}"), HttpStatus.BadRequest, "There is an api key with this name already");
			AssertError(Send("POST", "/api/v1/apikeys", "{\"name\":\" \"}"), HttpStatus.BadRequest, "name is required");

			// by its id, never by the key
			AssertError(Send("PUT", "/api/v1/apikeys/" + apiKey.Guid, "{\"enabled\":true}"), HttpStatus.NotFound, "Unknown api key");
			Assert.IsTrue((bool)Body(Send("PUT", "/api/v1/apikeys/" + id.ToUpperInvariant(), "{\"enabled\":true}"))["enabled"]);
			Assert.IsTrue(apiKey.Enabled);

			Assert.AreEqual(HttpStatus.NoContent, Send("DELETE", "/api/v1/apikeys/" + id).StatusCode);
			CollectionAssert.IsEmpty(State.ApiKeys.All);
		}

		[Test]
		public void FilesHistoryAndPackets()
		{
			// without the job tracker, as while XG starts
			CollectionAssert.IsEmpty((JArray)Body(Send("GET", "/api/v1/files")));
			AssertError(Send("DELETE", "/api/v1/files/" + Guid.NewGuid()), HttpStatus.NotFound, "Unknown guid");
			Assert.AreEqual(0, (int)Body(Send("GET", "/api/v1/history"))["totalRecords"]);
			AssertError(Send("GET", "/api/v1/history?filter=some"), HttpStatus.BadRequest, "filter must be one of all, completed, failed, manual");
			Assert.AreEqual(HttpStatus.NoContent, Send("DELETE", "/api/v1/history").StatusCode);

			AssertError(Send("GET", "/api/v1/packets?sortKey=speed"), HttpStatus.BadRequest, "sortKey must be one of name, id, size, lastUpdated, lastMentioned");
			AssertError(Send("GET", "/api/v1/packets?offline=maybe"), HttpStatus.BadRequest, "offline must be true or false");
			AssertError(Send("GET", "/api/v1/packets?page=0"), HttpStatus.BadRequest, "page must be a number from 1");
			AssertError(Send("GET", "/api/v1/packets?bot=" + Guid.NewGuid()), HttpStatus.NotFound, "Unknown guid");
			AssertError(Send("GET", "/api/v1/packets?term=a%0Ab"), HttpStatus.BadRequest, "term must not contain control characters");

			AssertError(Send("GET", "/api/v1/release?ep=1"), HttpStatus.BadRequest, "ep needs season");
			AssertError(Send("POST", "/api/v1/release", "{}"), HttpStatus.BadRequest, "guid is required");
		}

		[Test]
		public void HistoryIsReadAndCleared()
		{
			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-history-" + Guid.NewGuid().ToString("N"));
			System.IO.Directory.CreateDirectory(dir);
			try
			{
				using (var store = new global::XG.DB.SqliteStore(System.IO.Path.Combine(dir, "xgobjects.sqlite"), "test"))
				{
					State.History = new DownloadHistory(store, () => State.Settings.HistoryMaxAge);
					var now = DateTime.UtcNow;
					State.History.Add(new global::XG.DB.DownloadRecord { NzoId = "XG_1", Name = "a.mkv", Client = "Sonarr", Category = "tv", Bot = "bot", Network = "irc.test", Size = 10, Started = now.AddMinutes(-5), Finished = now, Completed = true, Path = "/dl/a.mkv" });
					State.History.Add(new global::XG.DB.DownloadRecord { Name = "b.mkv", Manual = true, Size = 20, Finished = now.AddDays(-20), Message = "why" });

					var page = Body(Send("GET", "/api/v1/history?sortKey=size&sortDirection=ascending&pageSize=1"));
					Assert.AreEqual(2, (int)page["totalRecords"]);
					var record = page["records"].Single();
					Assert.AreEqual("completed", (string)record["status"]);
					Assert.AreEqual("bot", (string)record["bot"]);
					Assert.AreEqual("irc.test", (string)record["network"]);
					Assert.AreEqual("Sonarr", (string)record["client"]);
					Assert.IsFalse((bool)record["manual"]);
					Assert.AreEqual(300, (int)record["duration"]);

					record = Body(Send("GET", "/api/v1/history?filter=manual"))["records"].Single();
					Assert.AreEqual("failed", (string)record["status"]);
					Assert.AreEqual("why", (string)record["failMessage"]);
					Assert.IsTrue((bool)record["manual"]);
					Assert.AreEqual(JTokenType.Null, record["duration"].Type);

					// the maximum age: at once
					AssertError(Send("PUT", "/api/v1/config", "{\"historyMaxAge\":-1}"), HttpStatus.BadRequest, "historyMaxAge must be a whole number from 0 to 3650");
					Assert.AreEqual(365, (int)Body(Send("GET", "/api/v1/config"))["historyMaxAge"]);
					Assert.AreEqual(HttpStatus.OK, Send("PUT", "/api/v1/config", "{\"historyMaxAge\":10}").StatusCode);
					Assert.AreEqual(1, (int)Body(Send("GET", "/api/v1/history"))["totalRecords"]);

					Assert.AreEqual(HttpStatus.NoContent, Send("DELETE", "/api/v1/history").StatusCode);
					Assert.AreEqual(0, (int)Body(Send("GET", "/api/v1/history"))["totalRecords"]);
				}
			}
			finally
			{
				System.IO.Directory.Delete(dir, true);
			}
		}

		[Test]
		public void SystemAndNotifications()
		{
			var status = Body(Send("GET", "/api/v1/system/status"));
			Assert.AreEqual(State.Settings.XgVersion, (string)status["version"]);
			Assert.IsNotNull(status["runtime"]);
			// Sonarr's About
			Assert.IsTrue((bool)status["isNetCore"]);
			Assert.AreEqual(".NET", (string)status["runtimeName"]);
			Assert.AreEqual(Environment.Version.ToString(), (string)status["runtimeVersion"]);
			Assert.AreEqual(Container.IsDocker, (bool)status["isDocker"]);
			Assert.AreEqual(Container.IsContainerized, (bool)status["isContainerized"]);
			Assert.AreEqual("sqLite", (string)status["databaseType"]);
			StringAssert.StartsWith("3.", (string)status["databaseVersion"]);
			Assert.AreEqual(global::XG.DB.SqliteStore.SchemaVersion, (int)status["migrationVersion"]);
			Assert.AreEqual(AppContext.BaseDirectory.TrimEnd('/', '\\'), (string)status["startupPath"]);
			Assert.AreEqual(State.Settings.GetAppDataPath(), (string)status["appData"]);

			Assert.AreEqual(HttpStatus.OK, Send("GET", "/api/v1/stats").StatusCode);
			AssertError(Send("GET", "/api/v1/stats?from=yesterday"), HttpStatus.BadRequest, "from must be unix seconds or an ISO 8601 date");

			Assert.AreEqual(0, (int)Body(Send("GET", "/api/v1/notifications"))["totalRecords"]);
			AssertError(Send("GET", "/api/v1/notifications?level=debug"), HttpStatus.BadRequest, "level must be one of " + string.Join(", ", Lists.NotificationLevels));
			Assert.AreEqual(HttpStatus.NoContent, Send("DELETE", "/api/v1/notifications").StatusCode);
		}

		[Test]
		public void AnEventAnswersItsReasonMaskedAsTheLog()
		{
			const int max = global::XG.Model.Domain.Notification.MaxReasonLength;
			var server = new global::XG.Model.Domain.Server { Name = "irc.example.org" };
			State.Notifications.Add(new global::XG.Model.Domain.Notification(global::XG.Model.Domain.Notification.Types.ServerConnected, server));
			string head = "Could not connect to irc.example.org:6667 as xg/s3cret-pass, see https://irc.example.org/?pass=hunter22 ";
			// a secret across the length answered: masked before the reason is cut, not half shown
			string raw = head + new string('x', max - 5 - head.Length) + "s3cret-pass " + new string('x', 5000);
			State.Notifications.Add(new global::XG.Model.Domain.Notification(global::XG.Model.Domain.Notification.Types.ServerConnectFailed, server, null, raw));
			try
			{
				LogSecrets.Set("nickserv", new[] { "s3cret-pass" });
				var records = (JArray)Body(Send("GET", "/api/v1/notifications?sortDirection=ascending"))["records"];

				Assert.IsNull((string)records[0]["reason"], "an event that says it all has none");
				string reason = (string)records[1]["reason"];
				StringAssert.StartsWith("Could not connect to irc.example.org:6667 as xg/[redacted], see https://irc.example.org/?pass=[redacted] xxx", reason);
				Assert.AreEqual(max, reason.Length);
				StringAssert.EndsWith("…", reason);
				StringAssert.DoesNotContain("s3cr", reason);
				// kept in memory with the newest 1,000 events: bounded too
				Assert.AreEqual(2 * max, State.Notifications.All.Last().Reason.Length);
			}
			finally
			{
				LogSecrets.Reset();
			}
		}

		[Test]
		public void ConfigIsReadAndChecked()
		{
			var config = Body(Send("GET", "/api/v1/config"));
			Assert.IsNotNull(config["webserverPort"]);
			Assert.IsNull(config["password"]);
			AssertError(Send("PUT", "/api/v1/config", "[]"), HttpStatus.BadRequest, "The body must be a JSON object");
			AssertError(Send("PUT", "/api/v1/config/filehandlers", "{\"name\":"), HttpStatus.BadRequest, "The body is not valid JSON");
		}

		[Test]
		public void FileHandlersAskTheWebPasswordOfALoggedInBrowserToo()
		{
			const string handler = "{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":\"/bin/echo\",\"arguments\":\"%PATH%\",\"next\":null}}]";

			// the cookie alone is not enough
			var refused = Send(Request("PUT", "/api/v1/config/filehandlers", handler + "}"));
			Assert.AreEqual(HttpStatus.Unauthorized, refused.StatusCode);
			StringAssert.Contains("\"passwordRequired\":true", refused.BodyText());
			CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, Delays, "slow, as a wrong login");
			Assert.IsFalse(State.Settings.GetFileHandlers().Any(h => h.Process.Command == "/bin/echo"), "unchanged");

			var wrong = Send(Request("PUT", "/api/v1/config/filehandlers", handler + ",\"password\":\"xgisgreat \"}"));
			Assert.AreEqual(HttpStatus.Unauthorized, wrong.StatusCode);
			StringAssert.Contains("The password is wrong", wrong.BodyText());

			var notText = Send(Request("PUT", "/api/v1/config/filehandlers", handler + ",\"password\":1}"));
			Assert.AreEqual(HttpStatus.BadRequest, notText.StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("PUT", "/api/v1/config/filehandlers", handler + ",\"password\":null}")).StatusCode);

			var saved = Send(Request("PUT", "/api/v1/config/filehandlers", handler + ",\"password\":\"xgisgreat\"}"));
			Assert.AreEqual(HttpStatus.OK, saved.StatusCode, saved.BodyText());
			Assert.AreEqual("/bin/echo", State.Settings.GetFileHandlers().Single().Process.Command);
		}
}
}
