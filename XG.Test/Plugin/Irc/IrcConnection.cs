//
//  IrcConnection.cs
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

using System.Threading;
using NUnit.Framework;
using XG.Plugin.Irc.Parser;


using System;
using System.Reflection;
using NUnit.Framework;

namespace XG.Test.Plugin.Irc
{
	[TestFixture]
	public class IrcConnection
	{
		[Test]
		public void TriggerBeforeTheClientExistsTest()
		{
			// the plugin's timer can run before the connection's thread has created its client
			var connection = new XG.Plugin.Irc.IrcConnection();
			Assert.DoesNotThrow(connection.TriggerTimerRun);
		}

		[Test]
		public void PackListsOnlyWhenAskedTest()
		{
			var connection = new XG.Plugin.Irc.IrcConnection();
			var requests = (XG.Plugin.Irc.TimedList<string>) typeof(XG.Plugin.Irc.IrcConnection)
				.GetField("_latestXdccListRequests", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(connection);

			Assert.IsFalse(connection.AskedForXdccList("SomeBot"), "nobody asked yet");

			requests.Add("SomeBot@XDCC LIST", DateTime.Now.AddHours(1));
			Assert.IsTrue(connection.AskedForXdccList("SomeBot"));
			Assert.IsTrue(connection.AskedForXdccList("somebot"), "nicks are case insensitive");
			Assert.IsFalse(connection.AskedForXdccList("Some"), "only the exact nick");
			Assert.IsFalse(connection.AskedForXdccList("Stranger"));

			requests.Add("OldBot@XDCC LIST", DateTime.Now.AddSeconds(-1));
			Assert.IsFalse(connection.AskedForXdccList("OldBot"), "an old request does not count");
		}

		[Test]
		public void NoRequestWhilePausedTest()
		{
			var server = new XG.Model.Domain.Server { Name = "irc.test" };
			var channel = new XG.Model.Domain.Channel { Name = "#test" };
			server.AddChannel(channel);
			var bot = new XG.Model.Domain.Bot { Name = "Bot" };
			channel.AddBot(bot);
			var packet = new XG.Model.Domain.Packet { Id = 1, Name = "Some.Show.S01E04.mkv", Size = 100 };
			bot.AddPacket(packet);
			packet.Enabled = true;
			var connection = new XG.Plugin.Irc.IrcConnection { Server = server };
			var queue = (XG.Plugin.Irc.TimedList<XG.Model.Domain.Bot>) typeof(XG.Plugin.Irc.IrcConnection)
				.GetField("_botQueue", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(connection);
			var request = typeof(XG.Plugin.Irc.IrcConnection).GetMethod("RequestFromBot", BindingFlags.NonPublic | BindingFlags.Instance);
			XG.Model.Domain.Notification requested = null;
			connection.OnNotificationAdded += (s, e) => requested = e.Value1;
			var oldFiles = XG.Business.Helper.FileActions.Files;
			XG.Business.Helper.FileActions.Files = new XG.Model.Domain.Files();
			var disks = new XG.Test.Business.Helper.FakeDisks().Install().Pause();
			try
			{
				request.Invoke(connection, new object[] { bot });
				Assert.IsNull(requested, "nothing asked for");
				// asked again at the next run of the queue, which goes on at once on resume
				Assert.IsTrue(queue.Contains(bot));
				Assert.LessOrEqual(queue.GetMissingSeconds(bot), 1);
			}
			finally
			{
				disks.Uninstall();
				XG.Business.Helper.FileActions.Files = oldFiles;
			}
		}

		[Test]
		public void AChannelMessageGoesOutAsOneLineOnlyTest()
		{
			Assert.IsTrue(XG.Plugin.Irc.IrcConnection.CanSend("!rules"));
			Assert.IsTrue(XG.Plugin.Irc.IrcConnection.CanSend("ciao à tutti"));
			// a second IRC command, CTCP, mIRC colours, a C1 line break
			Assert.IsFalse(XG.Plugin.Irc.IrcConnection.CanSend("a\r\nQUIT"));
			Assert.IsFalse(XG.Plugin.Irc.IrcConnection.CanSend("a\nQUIT"));
			Assert.IsFalse(XG.Plugin.Irc.IrcConnection.CanSend("\u0001VERSION\u0001"));
			Assert.IsFalse(XG.Plugin.Irc.IrcConnection.CanSend("\u00034red"));
			Assert.IsFalse(XG.Plugin.Irc.IrcConnection.CanSend("a\u0085QUIT"));
			// cleared
			Assert.IsFalse(XG.Plugin.Irc.IrcConnection.CanSend(null));
			Assert.IsFalse(XG.Plugin.Irc.IrcConnection.CanSend("  "));
		}
	}
}
