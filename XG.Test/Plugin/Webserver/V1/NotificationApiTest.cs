//
//  NotificationApiTest.cs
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

using System.Linq;
using System.Net;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Plugin.Webserver.Connect;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.V1;
using XG.Test.Plugin.Webserver.Connect;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class NotificationApiTest : V1RouterFixture
	{
		RecordingHandler _handler;

		[SetUp]
		public void StartConnect()
		{
			_handler = new RecordingHandler();
			State.Connect = new ConnectService(() => new ConnectContext { InstanceName = "Den" }, _handler);
		}

		[TearDown]
		public void StopConnect()
		{
			State.Connect.Dispose();
			LogSecrets.Reset();
		}

		// the web password of V1RouterFixture
		const string Pw = "\"password\":\"xgisgreat\",";
		const string Discord = "{" + Pw + "\"name\":\"Discord\",\"implementation\":\"Discord\",\"onGrab\":true,\"onDownload\":true,\"onFailure\":true," +
			"\"fields\":[{\"name\":\"webHookUrl\",\"value\":\"https://discord.example/api/webhooks/1/tok\"},{\"name\":\"username\",\"value\":\"XG\"}]}";

		static string Field(JToken aResource, string aName)
		{
			return (string) aResource["fields"].First(f => (string) f["name"] == aName)["value"];
		}

		[Test]
		public void AddsListsChangesAndDeletes()
		{
			Assert.AreEqual(0, JArray.Parse(Send(Request("GET", "/api/v1/notification")).BodyText()).Count);

			var added = Send(Request("POST", "/api/v1/notification", Discord));
			Assert.AreEqual(HttpStatus.Created, added.StatusCode, added.BodyText());
			var resource = JObject.Parse(added.BodyText());
			Assert.AreEqual(1, (int) resource["id"]);
			Assert.AreEqual("https://discord.example/********", Field(resource, "webHookUrl"), "the token is never answered");
			StringAssert.Contains("\"OnGrab\":true", State.Settings.Connections);
			Assert.AreEqual(1, State.Connect.Connections.Count);

			// sent back masked: the token stays
			var changed = resource.DeepClone();
			changed["password"] = "xgisgreat";
			changed["name"] = "Team";
			changed["onGrab"] = false;
			Assert.AreEqual(HttpStatus.OK, Send(Request("PUT", "/api/v1/notification/1", changed.ToString())).StatusCode);
			var stored = State.Connect.Connections.Single();
			Assert.AreEqual("Team", stored.Name);
			Assert.IsFalse(stored.OnGrab);
			Assert.AreEqual("https://discord.example/api/webhooks/1/tok", stored.Field("webHookUrl"));

			// a new value replaces it
			changed["fields"].First(f => (string) f["name"] == "webHookUrl")["value"] = "https://discord.example/api/webhooks/2/new";
			Send(Request("PUT", "/api/v1/notification/1", changed.ToString()));
			Assert.AreEqual("https://discord.example/api/webhooks/2/new", State.Connect.Connections.Single().Field("webHookUrl"));

			Assert.AreEqual(HttpStatus.NoContent, Send(Request("DELETE", "/api/v1/notification/1", "{\"password\":\"xgisgreat\"}")).StatusCode);
			Assert.AreEqual(0, State.Connect.Connections.Count);
			Assert.AreEqual(HttpStatus.NotFound, Send(Request("DELETE", "/api/v1/notification/1", "{\"password\":\"xgisgreat\"}")).StatusCode);
		}

		[Test]
		public void TheSchemaHasBothProviders()
		{
			var schema = JArray.Parse(Send(Request("GET", "/api/v1/notification/schema")).BodyText());
			CollectionAssert.AreEqual(new[] { "Discord", "Webhook" }, schema.Select(s => (string) s["implementation"]).ToArray());
			var webhook = schema[1];
			Assert.AreEqual("POST", Field(webhook, "method"));
			Assert.AreEqual("password", (string) webhook["fields"].First(f => (string) f["name"] == "password")["type"]);
		}

		[Test]
		public void RefusesWhatIsWrong()
		{
			var noName = Send(Request("POST", "/api/v1/notification", Discord.Replace("\"name\":\"Discord\"", "\"name\":\" \"")));
			Assert.AreEqual(HttpStatus.BadRequest, noName.StatusCode);
			StringAssert.Contains("name is required", noName.BodyText());
			var file = Send(Request("POST", "/api/v1/notification", Discord.Replace("https://discord.example/api/webhooks/1/tok", "file:///etc/passwd")));
			StringAssert.Contains("must be an http or https URL", file.BodyText());
			var unknown = Send(Request("POST", "/api/v1/notification", Discord.Replace("\"implementation\":\"Discord\"", "\"implementation\":\"Slack\"")));
			StringAssert.Contains("implementation must be one of Discord, Webhook", unknown.BodyText());
			Send(Request("POST", "/api/v1/notification", Discord));
			StringAssert.Contains("a connection with this name already", Send(Request("POST", "/api/v1/notification", Discord)).BodyText());
			// behind the login, as every setting
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("GET", "/api/v1/notification", aLoggedIn: false)).StatusCode);
		}

		[Test]
		public void TheTestSendsAMessage()
		{
			var ok = Send(Request("POST", "/api/v1/notification/test", Discord));
			Assert.AreEqual(HttpStatus.OK, ok.StatusCode, ok.BodyText());
			Assert.AreEqual("Test message", (string) _handler.Body(0)["embeds"][0]["title"]);
			Assert.AreEqual(0, State.Connect.Connections.Count, "a test saves nothing");

			_handler.Status = HttpStatusCode.NotFound;
			var failed = Send(Request("POST", "/api/v1/notification/test", Discord));
			Assert.AreEqual(HttpStatus.BadRequest, failed.StatusCode);
			StringAssert.Contains("404", failed.BodyText());

			// a saved one, tested with its masked token: the real one is used
			_handler.Status = HttpStatusCode.NoContent;
			var resource = JObject.Parse(Send(Request("POST", "/api/v1/notification", Discord)).BodyText());
			resource["password"] = "xgisgreat";
			Assert.AreEqual(HttpStatus.OK, Send(Request("POST", "/api/v1/notification/test", resource.ToString())).StatusCode);
			Assert.AreEqual("https://discord.example/api/webhooks/1/tok", _handler.Sent.Last().Item2);
		}
	
		const string Hook = "{" + Pw + "\"name\":\"Hook\",\"implementation\":\"Webhook\",\"onGrab\":true," +
			"\"fields\":[{\"name\":\"url\",\"value\":\"https://hook.example/in\"},{\"name\":\"method\",\"value\":\"POST\"}," +
			"{\"name\":\"username\",\"value\":\"u\"},{\"name\":\"password\",\"value\":\"s3cret\"}]}";

		[Test]
		public void ASavedPasswordGoesOnlyToItsOwnServer()
		{
			var resource = JObject.Parse(Send(Request("POST", "/api/v1/notification", Hook)).BodyText());
			Assert.AreEqual(ConnectProvider.Mask, Field(resource, "password"));

			// the same server: the masked password keeps the saved one
			resource["password"] = "xgisgreat";
			var same = resource.DeepClone();
			same["fields"].First(f => (string) f["name"] == "url")["value"] = "https://hook.example/other-path";
			Assert.AreEqual(HttpStatus.OK, Send(Request("PUT", "/api/v1/notification/1", same.ToString())).StatusCode);
			Assert.AreEqual("s3cret", State.Connect.Connections.Single().Field("password"));

			// another server with the mask: refused, for the update and the test
			var evil = resource.DeepClone();
			evil["fields"].First(f => (string) f["name"] == "url")["value"] = "https://evil.example/in";
			var refused = Send(Request("PUT", "/api/v1/notification/1", evil.ToString()));
			Assert.AreEqual(HttpStatus.BadRequest, refused.StatusCode);
			StringAssert.Contains("enter the Password again", refused.BodyText());
			Assert.AreEqual(HttpStatus.BadRequest, Send(Request("POST", "/api/v1/notification/test", evil.ToString())).StatusCode);
			Assert.IsFalse(_handler.Sent.Any(s => s.Item2.Contains("evil.example")), "nothing was sent there");
			Assert.AreEqual("https://hook.example/other-path", State.Connect.Connections.Single().Field("url"));

			// another server with a new password: fine
			evil["fields"].First(f => (string) f["name"] == "password")["value"] = "new-one";
			Assert.AreEqual(HttpStatus.OK, Send(Request("PUT", "/api/v1/notification/1", evil.ToString())).StatusCode);
			Assert.AreEqual("new-one", State.Connect.Connections.Single().Field("password"));
		}
	
		[Test]
		public void ChangingAConnectionAsksTheWebPasswordEveryTime()
		{
			string noPassword = Discord.Replace(Pw, "");
			// the cookie alone is not enough
			var refused = Send(Request("POST", "/api/v1/notification", noPassword));
			Assert.AreEqual(HttpStatus.Unauthorized, refused.StatusCode);
			StringAssert.Contains("\"passwordRequired\":true", refused.BodyText());
			StringAssert.Contains("The web password is needed to change the connections", refused.BodyText());
			CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, Delays, "slow, as a wrong login");
			var wrong = Send(Request("POST", "/api/v1/notification", Discord.Replace("xgisgreat", "guess")));
			Assert.AreEqual(HttpStatus.Unauthorized, wrong.StatusCode);
			StringAssert.Contains("The password is wrong", wrong.BodyText());
			Assert.AreEqual(0, State.Connect.Connections.Count, "nothing added");

			var resource = JObject.Parse(Send(Request("POST", "/api/v1/notification", Discord)).BodyText());
			resource["name"] = "Changed";
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("PUT", "/api/v1/notification/1", resource.ToString())).StatusCode);
			resource["password"] = "guess";
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("PUT", "/api/v1/notification/1", resource.ToString())).StatusCode);
			Assert.AreEqual("Discord", State.Connect.Connections.Single().Name, "nothing changed");

			// a test of the saved one uses its token: the password too
			resource.Remove("password");
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("POST", "/api/v1/notification/test", resource.ToString())).StatusCode);
			resource["password"] = "guess";
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("POST", "/api/v1/notification/test", resource.ToString())).StatusCode);
			Assert.AreEqual(0, _handler.Sent.Count, "nothing sent");
			resource["password"] = "xgisgreat";
			Assert.AreEqual(HttpStatus.OK, Send(Request("POST", "/api/v1/notification/test", resource.ToString())).StatusCode);
			Assert.AreEqual(1, _handler.Sent.Count, "sent with the saved token");
			// a test of a new one, everything in it typed: none
			Assert.AreEqual(HttpStatus.OK, Send(Request("POST", "/api/v1/notification/test", noPassword)).StatusCode);

			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("DELETE", "/api/v1/notification/1")).StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("DELETE", "/api/v1/notification/1", "{\"password\":\"guess\"}")).StatusCode);
			Assert.AreEqual(1, State.Connect.Connections.Count, "nothing deleted");
			Assert.AreEqual(HttpStatus.NoContent, Send(Request("DELETE", "/api/v1/notification/1", "{\"password\":\"xgisgreat\"}")).StatusCode);
		}
	}
}
