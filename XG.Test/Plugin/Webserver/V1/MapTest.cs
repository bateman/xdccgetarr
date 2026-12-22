//
//  MapTest.cs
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
using NUnit.Framework;
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Sabnzbd;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class MapTest
	{
		Bot _bot;
		Packet _packet;
		File _file;
		List<CompatJob> _jobs;

		[SetUp]
		public void SetUp()
		{
			var server = new Server { Name = "irc.test" };
			var channel = new Channel { Name = "#test" };
			server.AddChannel(channel);
			_bot = new Bot { Name = "[XG]Bot", Connected = true };
			channel.AddBot(_bot);
			_packet = new Packet { Id = 7, Name = "Some.Show.S01E01.720p.mkv", Size = 1000, Enabled = true };
			_bot.AddPacket(_packet);

			_file = new File("Some.Show.S01E01.720p.mkv", 1000);
			_file.CurrentSize = 250;
			_file.Speed = 100;
			_file.Packet = _packet;
			_packet.File = _file;

			_jobs = new List<CompatJob>
			{
				new CompatJob { Id = "XG_done", PacketGuid = _packet.Guid, Category = "tv", State = CompatJobState.Completed },
				new CompatJob { Id = "XG_1", PacketGuid = _packet.Guid, Category = "tv", Client = "Sonarr", State = CompatJobState.Active },
				new CompatJob { Id = "XG_2", PacketGuid = Guid.NewGuid(), Category = "movies", Client = "Radarr", State = CompatJobState.Active }
			};
		}

		[Test]
		public void ArrJobOfAPacket()
		{
			var job = Map.ArrJob(_packet.Guid, _jobs);
			Assert.AreEqual("XG_1", job.NzoId);
			Assert.AreEqual("tv", job.Category);
			Assert.AreEqual("Sonarr", job.Client);
			Assert.AreEqual("{\"nzoId\":\"XG_1\",\"category\":\"tv\",\"client\":\"Sonarr\"}", Json.Serialize(job));

			Assert.IsNull(Map.ArrJob(Guid.NewGuid(), _jobs));
			Assert.IsNull(Map.ArrJob(Guid.Empty, _jobs));
			Assert.IsNull(Map.ArrJob(_packet.Guid, null));
			// a finished job does not own the download any more
			_jobs.RemoveAt(1);
			Assert.IsNull(Map.ArrJob(_packet.Guid, _jobs));
		}

		[Test]
		public void FileOfADownload()
		{
			var file = Map.File(_file, _jobs);
			Assert.AreEqual("downloading", file.State);
			Assert.AreEqual(_packet.Guid, file.PacketGuid);
			Assert.AreEqual("[XG]Bot", file.BotName);
			Assert.AreEqual(250, file.CurrentSize);
			Assert.AreEqual("XG_1", file.ArrJob.NzoId);

			// the part kept when the transfer stopped still belongs to the job
			_file.Packet = null;
			_packet.File = null;
			file = Map.File(_file, _jobs);
			Assert.AreEqual("incomplete", file.State);
			Assert.IsNull(file.PacketGuid);
			Assert.IsNull(file.BotName);
			Assert.AreEqual("XG_1", file.ArrJob.NzoId);

			StringAssert.Contains("\"arrJob\":null", Json.Serialize(Map.File(_file, new List<CompatJob>())));
		}

		[Test]
		public void PacketAndBot()
		{
			var packet = Map.Packet(_packet);
			Assert.AreEqual(_bot.Guid, packet.BotGuid);
			Assert.AreEqual("[XG]Bot", packet.BotName);
			Assert.AreEqual("#test", packet.ChannelName);
			Assert.AreEqual("irc.test", packet.ServerName);
			Assert.AreEqual(7, packet.Id);
			Assert.IsTrue(packet.Downloading);
			Assert.AreEqual(25.0, packet.Progress);
			Assert.IsNull(packet.LastMentioned);

			var bot = Map.Bot(_bot, new[] { _file });
			Assert.AreEqual(1, bot.PacketCount);
			Assert.AreEqual(100, bot.Speed);
			Assert.AreEqual(0, Map.Bot(_bot, null).Speed);
			Assert.AreEqual(_bot.ParentGuid, bot.ChannelGuid);

			_packet.File = null;
			Assert.IsFalse(Map.Packet(_packet).Downloading);
			Assert.AreEqual(0, Map.Packet(_packet).Progress);
			Assert.AreEqual(0, Map.Progress(5, 0));
			Assert.AreEqual(100, Map.Progress(1200, 1000));
		}

		[Test]
		public void ApiKeyShowsTheKey()
		{
			var apiKey = new ApiKey { Name = "arr", Enabled = true };
			var resource = Map.ApiKey(apiKey);
			Assert.AreEqual(apiKey.Guid.ToString("D"), resource.Key);
			// the id names the key in URLs without giving it away
			Assert.AreEqual(16, resource.Id.Length);
			Assert.AreEqual(Map.ApiKeyId(apiKey.Guid), resource.Id);
			StringAssert.DoesNotContain(resource.Id, resource.Key.Replace("-", ""));
			Assert.AreNotEqual(resource.Id, Map.ApiKeyId(Guid.NewGuid()));
			Assert.AreEqual("arr", resource.Name);
			Assert.IsTrue(resource.Enabled);
		}

		[Test]
		public void NetworkWithoutPassword()
		{
			var network = Map.Network(new NetworkSummary { Id = "lab", File = "lab.json", Host = "irc.lab", Port = 6697, Channels = new List<string> { "#lab" }, XdccEu = true, Showcases = new List<string> { "#lab ^Vetrina$" } }, true);
			CollectionAssert.AreEqual(new[] { "#lab ^Vetrina$" }, network.Showcases);
			Assert.AreEqual("lab", network.Name);
			Assert.IsTrue(network.Tls);
			Assert.IsTrue(network.XdccEu);
			Assert.IsFalse(network.Search);
			Assert.IsTrue(network.HasNickServPassword);
			Assert.IsFalse(Map.Network(new NetworkSummary { Id = "plain", Host = "irc.lab", Port = 6667 }, false).Tls);
		}

		[Test]
		public void ReleaseAge()
		{
			var now = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
			_packet.LastUpdated = now.AddHours(-2).ToLocalTime();
			var release = Map.Release(_packet, now);
			Assert.AreEqual(7200, release.Age);
			Assert.AreEqual(7, release.PacketId);
			Assert.AreEqual("Some.Show.S01E01.720p.mkv", release.Title);
			Assert.AreEqual("irc.test", release.ServerName);

			_packet.LastUpdated = DateTime.MinValue;
			Assert.IsNull(Map.Release(_packet, now).Age);
		}

		[Test]
		public void ErrorCodeIsNullWithoutError()
		{
			var channel = _bot.Parent;
			var server = channel.Parent;
			Assert.IsNull(Map.Server(server).ErrorCode);
			Assert.IsNull(Map.Channel(channel).ErrorCode);
			Assert.AreEqual(1, Map.Server(server).ChannelCount);
			Assert.AreEqual(1, Map.Channel(channel).BotCount);

			server.ErrorCode = SocketErrorCode.ConnectionRefused;
			channel.ErrorCode = 474;
			Assert.AreEqual(SocketErrorCode.ConnectionRefused, Map.Server(server).ErrorCode);
			Assert.AreEqual(474, Map.Channel(channel).ErrorCode);
		}

		[Test]
		public void ClientFromUserAgent()
		{
			Assert.AreEqual("Sonarr", CompatJob.ClientFromUserAgent("Sonarr/4.0.11.2680 (ubuntu 22.04)"));
			Assert.AreEqual("Radarr", CompatJob.ClientFromUserAgent("Radarr/5.16.3"));
			Assert.AreEqual("Prowlarr", CompatJob.ClientFromUserAgent(" Prowlarr "));
			Assert.AreEqual("script", CompatJob.ClientFromUserAgent("<script>/1"));
			Assert.AreEqual(32, CompatJob.ClientFromUserAgent(new string('a', 100)).Length);
			Assert.IsNull(CompatJob.ClientFromUserAgent(null));
			Assert.IsNull(CompatJob.ClientFromUserAgent(" "));
			Assert.IsNull(CompatJob.ClientFromUserAgent("/1.0"));
		}
	}
}
