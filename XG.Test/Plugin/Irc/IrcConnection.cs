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
		public void TheQueueOfABotIsLeftEvenWhenItTellsOfAFreeSlotTest()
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
			typeof(XG.Plugin.Irc.IrcConnection).GetField("_client", BindingFlags.NonPublic | BindingFlags.Instance)
				.SetValue(connection, new XG.Plugin.Irc.XdccClient());
			int removed = 0;
			connection.OnNotificationAdded += (s, e) => removed += e.Value1.Type == XG.Model.Domain.Notification.Types.PacketRemoved ? 1 : 0;

			bot.State = XG.Model.Domain.Bot.States.Waiting;
			// what Info.Status does on "1 of 1 slot open"
			bot.State = XG.Model.Domain.Bot.States.Idle;
			bot.MayBeQueued = true;
			packet.Enabled = false;
			Assert.AreEqual(1, removed, "XDCC REMOVE");

			bot.State = XG.Model.Domain.Bot.States.Waiting;
			packet.Enabled = true;
			bot.State = XG.Model.Domain.Bot.States.Active;
			bot.State = XG.Model.Domain.Bot.States.Idle;
			packet.Enabled = false;
			Assert.AreEqual(1, removed, "its transfer ended, nothing to leave");
		}

		[Test]
		public void AHeldPacketIsNotRequestedUntilThereIsSpaceTest()
		{
			var channel = new XG.Model.Domain.Channel { Name = "#test" };
			var bot = new XG.Model.Domain.Bot { Name = "Bot" };
			channel.AddBot(bot);
			var big = new XG.Model.Domain.Packet { Id = 1, Name = "Big.mkv", Size = 100 };
			var small = new XG.Model.Domain.Packet { Id = 2, Name = "Small.mkv", Size = 100 };
			bot.AddPacket(big);
			bot.AddPacket(small);
			big.Enabled = true;
			// enabled later: the bot's next packet after the big one
			System.Threading.Thread.Sleep(20);
			small.Enabled = true;
			var next = typeof(XG.Plugin.Irc.IrcConnection).GetMethod("NextPacket", BindingFlags.NonPublic | BindingFlags.Static);
			Func<XG.Model.Domain.Packet> nextPacket = () => (XG.Model.Domain.Packet) next.Invoke(null, new object[] { bot });
			var disks = new XG.Test.Business.Helper.FakeDisks().Install();
			try
			{
				Assert.AreSame(big, nextPacket());
				disks.Free[disks.Temp] = 50 * XG.Test.Business.Helper.FakeDisks.MB + 100;
				XG.Business.Helper.FreeSpace.Hold(big, 1000 * XG.Test.Business.Helper.FakeDisks.MB, 1000 * XG.Test.Business.Helper.FakeDisks.MB);
				// the bot's other packets go on
				Assert.AreSame(small, nextPacket());
				small.Enabled = false;
				Assert.IsNull(nextPacket(), "the held one is not asked for");

				XG.Business.Helper.FreeSpace.Check();
				Assert.IsNull(nextPacket(), "not while the space has not grown");

				disks.Free[disks.Temp] = 2000 * XG.Test.Business.Helper.FakeDisks.MB;
				XG.Business.Helper.FreeSpace.Check();
				Assert.AreSame(big, nextPacket(), "asked for again");
			}
			finally
			{
				disks.Uninstall();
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
