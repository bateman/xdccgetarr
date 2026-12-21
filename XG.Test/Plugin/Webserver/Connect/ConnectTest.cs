//
//  ConnectTest.cs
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
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Plugin.Webserver.Connect;

namespace XG.Test.Plugin.Webserver.Connect
{
	/// <summary>What XG would send: no request leaves the test.</summary>
	public class RecordingHandler : HttpMessageHandler
	{
		public readonly List<Tuple<HttpMethod, string, string, string>> Sent = new List<Tuple<HttpMethod, string, string, string>>();
		public HttpStatusCode Status = HttpStatusCode.NoContent;
		public bool Hang;

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
		{
			string body = aRequest.Content != null ? await aRequest.Content.ReadAsStringAsync() : null;
			lock (Sent)
			{
				Sent.Add(Tuple.Create(aRequest.Method, aRequest.RequestUri.ToString(), body,
					aRequest.Headers.Authorization != null ? aRequest.Headers.Authorization.ToString() : null));
			}
			if (Hang)
			{
				await Task.Delay(Timeout.Infinite, aToken);
			}
			return new HttpResponseMessage(Status);
		}

		public JObject Body(int aIndex)
		{
			lock (Sent)
			{
				return JObject.Parse(Sent[aIndex].Item3);
			}
		}
	}

	[TestFixture]
	public class ConnectTest
	{
		RecordingHandler _handler;
		ConnectService _service;

		[SetUp]
		public void SetUp()
		{
			_handler = new RecordingHandler();
			_service = new ConnectService(() => new ConnectContext { InstanceName = "Den" }, _handler);
		}

		[TearDown]
		public void TearDown()
		{
			_service.Dispose();
			LogSecrets.Reset();
		}

		static Connection Discord(bool aAll = true)
		{
			return new Connection
			{
				Id = 1, Name = "Discord", Implementation = "Discord",
				OnGrab = aAll, OnDownload = aAll, OnFailure = aAll, OnHealthIssue = aAll, OnHealthRestored = aAll,
				Fields = new Dictionary<string, string> { { "webHookUrl", "https://discord.example/api/webhooks/123/secret-token" }, { "username", "XG" }, { "author", "" } }
			};
		}

		static Connection Webhook()
		{
			return new Connection
			{
				Id = 2, Name = "Hook", Implementation = "Webhook", OnGrab = true, OnDownload = true, OnFailure = true,
				Fields = new Dictionary<string, string> { { "url", "http://hook.example/in?token=abc123" }, { "method", "PUT" }, { "username", "u" }, { "password", "p4ss" } }
			};
		}

		static ConnectEvent Download()
		{
			return new ConnectEvent { Type = ConnectEventType.Download, Title = "Good.Show.S01E01.mkv", Size = 3145728, Bot = "LAB-GOOD", Channel = "#lab", Network = "irc.lab", Path = "/dl/tv/Good.Show.S01E01.mkv" };
		}

		[Test]
		public void DiscordGetsAnEmbedPerEvent()
		{
			_service.SetConnections(new[] { Discord() });
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Grab, Title = "Good.Show.S01E01.mkv", Size = 3145728, Bot = "LAB-GOOD", Channel = "#lab", Network = "irc.lab" });
			_service.Publish(Download());
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Failure, Title = "Bad.mkv", Message = "The bot sent wrong data" });
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));

			Assert.AreEqual(3, _handler.Sent.Count);
			Assert.AreEqual(HttpMethod.Post, _handler.Sent[0].Item1);
			Assert.AreEqual("https://discord.example/api/webhooks/123/secret-token", _handler.Sent[0].Item2);
			var grab = _handler.Body(0);
			Assert.AreEqual("XG", (string) grab["username"]);
			var embed = grab["embeds"][0];
			Assert.AreEqual("Download Started", (string) embed["description"]);
			Assert.AreEqual("Good.Show.S01E01.mkv", (string) embed["title"]);
			Assert.AreEqual(DiscordProvider.Standard, (int) embed["color"]);
			Assert.AreEqual("Den", (string) embed["author"]["name"], "the instance name without an author");
			CollectionAssert.Contains(embed["fields"].Select(f => (string) f["name"] + "=" + (string) f["value"]).ToList(), "Size=3.0 MiB");
			Assert.AreEqual(DiscordProvider.Success, (int) _handler.Body(1)["embeds"][0]["color"]);
			Assert.AreEqual("Download Completed", (string) _handler.Body(1)["embeds"][0]["description"]);
			var failure = _handler.Body(2)["embeds"][0];
			Assert.AreEqual(DiscordProvider.Danger, (int) failure["color"]);
			CollectionAssert.Contains(failure["fields"].Select(f => (string) f["value"]).ToList(), "The bot sent wrong data");
		}

		[Test]
		public void TheWebhookGetsSonarrsPayload()
		{
			_service.SetConnections(new[] { Webhook() });
			_service.Publish(Download());
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));

			var sent = _handler.Sent.Single();
			Assert.AreEqual(HttpMethod.Put, sent.Item1);
			Assert.AreEqual("http://hook.example/in?token=abc123", sent.Item2);
			Assert.AreEqual("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("u:p4ss")), sent.Item4);
			var body = _handler.Body(0);
			Assert.AreEqual("Download", (string) body["eventType"]);
			Assert.AreEqual("Den", (string) body["instanceName"]);
			Assert.AreEqual("/dl/tv/Good.Show.S01E01.mkv", (string) body["file"]["path"]);
			Assert.AreEqual("LAB-GOOD", (string) body["release"]["bot"]);
			Assert.AreEqual(3145728, (long) body["release"]["size"]);
		}

		[Test]
		public void TheWebhookHasTheApplicationUrlButOnHealth()
		{
			var empty = new ConnectContext { InstanceName = "Den" };
			var set = new ConnectContext { InstanceName = "Den", ApplicationUrl = "https://xg.example.com/xg/" };
			var test = WebhookProvider.Payload(new ConnectEvent { Type = ConnectEventType.Test, Title = "Test" }, empty);
			Assert.AreEqual("", (string) test["applicationUrl"]);
			// right after instanceName, as Sonarr's
			CollectionAssert.AreEqual(new[] { "eventType", "instanceName", "applicationUrl" }, test.Properties().Take(3).Select(p => p.Name));
			foreach (var type in new[] { ConnectEventType.Test, ConnectEventType.Grab, ConnectEventType.Download, ConnectEventType.Failure })
			{
				Assert.AreEqual("https://xg.example.com/xg/", (string) WebhookProvider.Payload(new ConnectEvent { Type = type, Title = "x" }, set)["applicationUrl"], type.ToString());
			}
			foreach (var type in new[] { ConnectEventType.Health, ConnectEventType.HealthRestored })
			{
				Assert.IsNull(WebhookProvider.Payload(new ConnectEvent { Type = type, Title = "ServerCheck", Level = HealthLevels.Error, Message = "m" }, set)["applicationUrl"], type.ToString());
			}
		}

		[Test]
		public void DiscordLinksToThePageOfXgOnlyWithAnApplicationUrl()
		{
			var empty = new ConnectContext { InstanceName = "Den" };
			var set = new ConnectContext { InstanceName = "Den", ApplicationUrl = "https://xg.example.com:5556/xg/" };
			Func<ConnectEventType, ConnectContext, JToken> embed = (t, c) =>
			{
				using (var request = new DiscordProvider().Build(Discord(), new ConnectEvent { Type = t, Title = "x", Level = HealthLevels.Error, Message = "m" }, c))
				{
					return JObject.Parse(request.Content.ReadAsStringAsync().Result)["embeds"][0];
				}
			};
			Assert.IsNull(embed(ConnectEventType.Grab, empty)["url"]);
			Assert.AreEqual("https://xg.example.com:5556/xg/activity/queue", (string) embed(ConnectEventType.Grab, set)["url"]);
			Assert.AreEqual("https://xg.example.com:5556/xg/activity/history", (string) embed(ConnectEventType.Download, set)["url"]);
			Assert.AreEqual("https://xg.example.com:5556/xg/activity/history", (string) embed(ConnectEventType.Failure, set)["url"]);
			Assert.AreEqual("https://xg.example.com:5556/xg/system/status", (string) embed(ConnectEventType.Health, set)["url"]);
			Assert.AreEqual("https://xg.example.com:5556/xg/system/status", (string) embed(ConnectEventType.HealthRestored, set)["url"]);
			Assert.AreEqual("https://xg.example.com:5556/xg/", (string) embed(ConnectEventType.Test, set)["url"]);
			Assert.AreEqual("https://xg.example.com/", (string) embed(ConnectEventType.Test, new ConnectContext { InstanceName = "Den", ApplicationUrl = "https://xg.example.com" })["url"]);
			// a host that is not ASCII goes as punycode
			Assert.AreEqual("https://xn--exmple-cua.com/xg/activity/queue", (string) embed(ConnectEventType.Grab, new ConnectContext { InstanceName = "Den", ApplicationUrl = "https://exämple.com/xg" })["url"]);
		}

		[Test]
		public void TheApplicationUrlIsReadForEachMessage()
		{
			string url = "";
			_service.Dispose();
			_service = new ConnectService(() => new ConnectContext { InstanceName = "Den", ApplicationUrl = url }, _handler);
			_service.SetConnections(new[] { Webhook() });
			_service.Publish(Download());
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			url = "https://xg.example.com";
			_service.Publish(Download());
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			Assert.AreEqual("", (string) _handler.Body(0)["applicationUrl"]);
			Assert.AreEqual("https://xg.example.com", (string) _handler.Body(1)["applicationUrl"]);
		}

		[Test]
		public void AnApplicationUrlOfXgConfigThatIsNoneCountsAsEmpty()
		{
			var settings = new XG.Config.Properties.Settings { InstanceName = "Den", ApplicationUrl = "xg.example.com" };
			Assert.AreEqual("", ConnectContext.From(settings).ApplicationUrl);
			settings.ApplicationUrl = " https://xg.example.com ";
			Assert.AreEqual("https://xg.example.com", ConnectContext.From(settings).ApplicationUrl);
			Assert.AreEqual("Den", ConnectContext.From(settings).InstanceName);
		}

		[Test]
		public void OnlyTheEventsAConnectionWants()
		{
			var discord = Discord(false);
			discord.OnDownload = true;
			_service.SetConnections(new[] { discord });
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Grab, Title = "x" });
			_service.Publish(Download());
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			Assert.AreEqual(1, _handler.Sent.Count);
		}

		[Test]
		public void HealthIssuesComeAndGoWarningsOnlyWhenIncluded()
		{
			var discord = Discord(false);
			discord.OnHealthIssue = true;
			discord.OnHealthRestored = true;
			_service.SetConnections(new[] { discord });
			Func<string, string, string, KeyValuePair<string, Tuple<string, string>>> problem = (s, l, m) => new KeyValuePair<string, Tuple<string, string>>(s, Tuple.Create(l, m));

			// the first check only remembers what is wrong at the start
			_service.Health(new[] { problem("FolderCheck", HealthLevels.Error, "The download folder does not exist") });
			_service.Health(new[] { problem("FolderCheck", HealthLevels.Error, "The download folder does not exist"), problem("ServerCheck", HealthLevels.Error, "No server is connected") });
			_service.Health(new[] { problem("ServerCheck", HealthLevels.Error, "No server is connected"), problem("ChannelCheck", HealthLevels.Warning, "Channels that refused the join") });
			_service.Health(new KeyValuePair<string, Tuple<string, string>>[0]);
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));

			var titles = Enumerable.Range(0, _handler.Sent.Count).Select(i => (string) _handler.Body(i)["embeds"][0]["title"]).ToList();
			// no warning without Include Health Warnings
			CollectionAssert.AreEqual(new[] { "ServerCheck", "Health Issue Resolved: FolderCheck", "Health Issue Resolved: ServerCheck" }, titles);

			discord.IncludeHealthWarnings = true;
			_service.SetConnections(new[] { discord });
			_service.Health(new[] { problem("ChannelCheck", HealthLevels.Warning, "Channels that refused the join") });
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			Assert.AreEqual(DiscordProvider.Warning, (int) _handler.Body(3)["embeds"][0]["color"]);
		}

		[Test]
		public void AFailureOfTheSamePacketIsSentOnce()
		{
			_service.SetConnections(new[] { Discord() });
			var guid = Guid.NewGuid();
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Failure, Title = "x", PacketGuid = guid, Message = "the job" });
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Failure, Title = "x", PacketGuid = guid, Message = "the bot" });
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Failure, Title = "y", PacketGuid = Guid.NewGuid(), Message = "another" });
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			Assert.AreEqual(2, _handler.Sent.Count);
		}

		[Test]
		public void AFailedSendNeitherThrowsNorRetries()
		{
			_handler.Status = HttpStatusCode.InternalServerError;
			_service.SetConnections(new[] { Discord() });
			Assert.DoesNotThrow(() => _service.Publish(Download()));
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			Assert.AreEqual(1, _handler.Sent.Count);
			StringAssert.Contains("500", _service.Test(Discord()));
		}

		[Test]
		public void APublishReturnsAtOnceWhileTheServerHangs()
		{
			_handler.Hang = true;
			_service.SetConnections(new[] { Discord() });
			var started = DateTime.UtcNow;
			_service.Publish(Download());
			Assert.Less(DateTime.UtcNow - started, TimeSpan.FromSeconds(1));
		}

		[Test]
		public void TheSecretsAreMaskedAndKeptFromTheLog()
		{
			_service.SetConnections(new[] { Discord(), Webhook() });
			var discordUrl = new DiscordProvider().Fields.Single(f => f.Name == "webHookUrl");
			Assert.AreEqual("https://discord.example/********", ConnectProvider.Masked(discordUrl, "https://discord.example/api/webhooks/123/secret-token"));
			var hookUrl = new WebhookProvider().Fields.Single(f => f.Name == "url");
			Assert.AreEqual("http://hook.example/in?********", ConnectProvider.Masked(hookUrl, "http://hook.example/in?token=abc123"));
			Assert.AreEqual("http://hook.example/in", ConnectProvider.Masked(hookUrl, "http://hook.example/in"));
			var password = new WebhookProvider().Fields.Single(f => f.Name == "password");
			Assert.AreEqual(ConnectProvider.Mask, ConnectProvider.Masked(password, "p4ss"));

			string line = LogSecrets.Redact("sent to https://discord.example/api/webhooks/123/secret-token and http://hook.example/in?token=abc123 with p4ss");
			StringAssert.DoesNotContain("secret-token", line);
			StringAssert.DoesNotContain("token=abc123", line);
			StringAssert.DoesNotContain("p4ss", line);
		}

		[Test]
		public void OnlyHttpUrls()
		{
			var errors = new List<string>();
			var connection = Webhook();
			connection.Fields["url"] = "file:///etc/passwd";
			new WebhookProvider().Validate(connection, errors);
			CollectionAssert.Contains(errors, "Webhook URL must be an http or https URL");
			errors.Clear();
			connection.Fields["url"] = "";
			new WebhookProvider().Validate(connection, errors);
			CollectionAssert.Contains(errors, "Webhook URL is required");
		}
	
		[Test]
		public void AnOfferBiggerThanTheDiskIsAFailureSentOnce()
		{
			_service.SetConnections(new[] { Discord() });
			var packet = new XG.Model.Domain.Packet { Name = "Huge.Show.S01E01.mkv", Size = 3145728, Id = 1 };
			var failure = XG.Plugin.Webserver.Plugin.FailureOf(new XG.Model.Domain.Notification(XG.Model.Domain.Notification.Types.PacketTooBig, packet, null, "the file needs 50000 MB"));
			Assert.AreEqual(ConnectEventType.Failure, failure.Type);
			Assert.AreEqual("The file does not fit on XG's disk", failure.Message);
			Assert.AreEqual(packet.Guid, failure.PacketGuid);
			Assert.IsNull(XG.Plugin.Webserver.Plugin.FailureOf(new XG.Model.Domain.Notification(XG.Model.Domain.Notification.Types.DownloadsPaused, null, null, "x")));
			// a packet asked for by hand notifies; one of a SABnzbd job too, whose failure is the same
			_service.Publish(failure);
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Failure, Title = "Huge.Show.S01E01.mkv", PacketGuid = packet.Guid, Message = "The file does not fit on XG's disk: the file needs 50000 MB" });
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			Assert.AreEqual(1, _handler.Sent.Count);
		}

		[Test]
		public void AFailedMoveOfAJobsFileIsSentOnce()
		{
			_service.SetConnections(new[] { Discord() });
			var packet = new XG.Model.Domain.Packet { Name = "Good.Show.S01E01.mkv", Size = 3145728, Id = 1 };
			var file = new XG.Model.Domain.File("Good.Show.S01E01.mkv", 3145728);
			// the finish path and the SABnzbd job report the same move
			var finished = XG.Plugin.Webserver.Plugin.FinishedEvent(file, new[] { packet }, "/dl/Good.Show.S01E01.mkv", false);
			Assert.AreEqual(ConnectEventType.Failure, finished.Type);
			Assert.AreEqual(packet.Guid, finished.PacketGuid);
			_service.Publish(finished);
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Failure, Title = "Good.Show.S01E01.mkv", PacketGuid = packet.Guid, Message = "XG could not move the finished file into its download folder" });
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			Assert.AreEqual(1, _handler.Sent.Count);

			var moved = XG.Plugin.Webserver.Plugin.FinishedEvent(file, new[] { packet }, "/dl/Good.Show.S01E01.mkv", true);
			Assert.AreEqual(ConnectEventType.Download, moved.Type);
			Assert.AreEqual("/dl/Good.Show.S01E01.mkv", moved.Path);
		}

		[Test]
		public void APublishAfterTheStopIsDropped()
		{
			_service.SetConnections(new[] { Discord() });
			_service.Dispose();
			Assert.DoesNotThrow(() => _service.Publish(Download()));
			// TearDown disposes again: harmless
			_service = new ConnectService(() => new ConnectContext { InstanceName = "Den" }, _handler);
		}

		[Test]
		public void DiscordKeepsToItsLimitsAndPingsNoOne()
		{
			_service.SetConnections(new[] { Discord() });
			_service.Publish(new ConnectEvent { Type = ConnectEventType.Failure, Title = new string('x', 300) + "@everyone", Message = new string('y', 2000) });
			Assert.IsTrue(_service.WaitIdle(TimeSpan.FromSeconds(10)));
			var body = _handler.Body(0);
			Assert.AreEqual(0, ((JArray) body["allowed_mentions"]["parse"]).Count);
			var embed = body["embeds"][0];
			Assert.AreEqual(256, ((string) embed["title"]).Length);
			Assert.IsTrue(embed["fields"].All(f => ((string) f["value"]).Length <= 1024));
		}

		[Test]
		public void NoUserOrPasswordInAUrl()
		{
			var errors = new List<string>();
			var connection = Webhook();
			connection.Fields["url"] = "https://user:secret@hook.example/in";
			new WebhookProvider().Validate(connection, errors);
			CollectionAssert.Contains(errors, "Webhook URL must not hold a user name or password: use the fields for them");
		}
	}
}
