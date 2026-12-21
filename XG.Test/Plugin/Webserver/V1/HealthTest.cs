//
//  HealthTest.cs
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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class HealthTest
	{
		List<Server> _servers;
		List<ApiKey> _apiKeys;
		List<KeyValuePair<string, string>> _folders;

		static Server NewServer(string aName, bool aEnabled, bool aConnected)
		{
			// a server that loses its connection disconnects its channels: connected first
			var server = new Server { Name = aName, Enabled = aEnabled };
			server.Connected = aConnected;
			return server;
		}

		static Channel AddChannel(Server aServer, string aName, bool aEnabled, bool aConnected, int aErrorCode = 0)
		{
			var channel = new Channel { Name = aName, Enabled = aEnabled };
			aServer.AddChannel(channel);
			channel.Connected = aConnected;
			channel.ErrorCode = aErrorCode;
			return channel;
		}

		// all is well: a connected server with a joined channel, an enabled key, folders that exist
		[SetUp]
		public void SetUp()
		{
			var server = NewServer("irc.test", true, true);
			AddChannel(server, "#test", true, true);
			_servers = new List<Server> { server };
			_apiKeys = new List<ApiKey> { new ApiKey { Name = "Prowlarr", Enabled = true } };
			_folders = new List<KeyValuePair<string, string>>
			{
				new KeyValuePair<string, string>("Temporary Folder", Path.GetTempPath()),
				new KeyValuePair<string, string>("Download Folder", Path.GetTempPath())
			};
		}

		List<HealthResource> Check()
		{
			return Health.Check(_servers, _apiKeys, _folders);
		}

		static string Describe(IEnumerable<HealthResource> aProblems)
		{
			return string.Join(" | ", aProblems.Select(p => p.Source + " " + p.Type + ": " + p.Message));
		}

		[Test]
		public void DownloadsPausedForFreeSpace()
		{
			var disks = new XG.Test.Business.Helper.FakeDisks().Install().Pause();
			try
			{
				var problem = Check().Single();
				Assert.AreEqual(Health.FreeSpaceCheck, problem.Source);
				Assert.AreEqual(Health.Warning, problem.Type);
				Assert.AreEqual("Downloads paused: less than 100 MB free on /fake/tmp/", problem.Message);
			}
			finally
			{
				disks.Uninstall();
			}
			CollectionAssert.IsEmpty(Check());
		}

		[Test]
		public void NothingWrong()
		{
			CollectionAssert.IsEmpty(Check(), Describe(Check()));
		}

		[Test]
		public void Servers()
		{
			// a disabled server is no problem
			_servers.Add(NewServer("irc.off", false, false));
			CollectionAssert.IsEmpty(Check());

			var down = NewServer("irc.down", true, false);
			down.ErrorCode = SocketErrorCode.ConnectionRefused;
			_servers.Add(down);
			Assert.AreEqual("ServerCheck warning: Servers not connected: irc.down (connectionRefused)", Describe(Check()));

			// none connected: XG can do nothing
			_servers[0].Connected = false;
			Assert.AreEqual("ServerCheck error: No server is connected: irc.test, irc.down (connectionRefused)", Describe(Check()));

			_servers.RemoveAll(s => s.Name != "irc.off");
			Assert.AreEqual("ServerCheck warning: No server is enabled: XG neither searches nor downloads", Describe(Check()));
		}

		[Test]
		public void ChannelsThatRefusedTheJoin()
		{
			var server = _servers[0];
			AddChannel(server, "#vip", true, false, 474);
			AddChannel(server, "#new", true, false, 999);
			// not a refusal: disabled, or not joined yet
			AddChannel(server, "#off", false, false, 473);
			AddChannel(server, "#later", true, false);
			// the channels of a disabled server are not joined anyway
			var off = NewServer("irc.off", false, false);
			AddChannel(off, "#banned", true, false, 474);
			_servers.Add(off);

			Assert.AreEqual(
				"ChannelCheck warning: Channels that refused the join: #vip on irc.test (banned), #new on irc.test (IRC error 999)",
				Describe(Check()));
		}

		[Test]
		public void ApiKeys()
		{
			_apiKeys[0].Enabled = false;
			_apiKeys.Add(new ApiKey { Name = "Sonarr" });
			Assert.AreEqual("ApiKeyCheck warning: No API key is enabled: Prowlarr, Sonarr and Radarr cannot log in", Describe(Check()));

			_apiKeys.Clear();
			Assert.AreEqual(1, Check().Count);
		}

		[Test]
		public void ANoticeIsNotToldToAConnection()
		{
			// a reset token set in the environment: a notice of the status page, no issue of a connection
			_servers[0].Enabled = false;
			var problems = Health.Check(_servers, _apiKeys, _folders, null, XG.Plugin.Webserver.Security.PasswordReset.Configured.Set);
			Assert.IsTrue(problems.Any(p => p.Type == Health.Notice));
			var told = Health.ForConnect(problems);
			Assert.AreEqual(1, told.Count);
			Assert.AreEqual(Health.ServerCheck, told[0].Key);
			Assert.AreEqual("warning", told[0].Value.Item1);
		}

		[Test]
		public void Folders()
		{
			string missing = Path.Combine(Path.GetTempPath(), "xg-health-test-missing");
			_folders[1] = new KeyValuePair<string, string>("Download Folder", missing);
			Assert.AreEqual("FolderCheck error: The download folder " + missing + " does not exist", Describe(Check()));
		}
	}
}
