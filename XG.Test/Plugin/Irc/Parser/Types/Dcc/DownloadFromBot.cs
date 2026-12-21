//
//  DownloadFromBot.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
//
//  Copyright (c) 2013 Lars Formella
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
using System.Net;
using NUnit.Framework;
using XG.Extensions;
using XG.Model.Domain;

namespace XG.Test.Plugin.Irc.Parser.Types.Dcc
{
	[TestFixture]
	public class DownloadFromBot : AParser
	{
		[Test]
		public void DccDownloadTest()
		{
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
			parser.OnAddDownload += (sender, e) => raisedEvent = e;

			raisedEvent = null;
			Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");

			Assert.AreEqual(0, raisedEvent.Value2);
			Assert.AreEqual("71.183.74.242", raisedEvent.Value3.ToString());
			Assert.AreEqual(45000, raisedEvent.Value4);
		}

		readonly List<Packet> _addedPackets = new List<Packet>();

		Packet AddPacket(int aId, string aName, bool aEnabled)
		{
			var packet = new Packet { Id = aId, Name = aName, Size = 100 };
			Bot.AddPacket(packet);
			packet.Enabled = aEnabled;
			_addedPackets.Add(packet);
			return packet;
		}

		// the fixture objects are shared by all tests of this class
		[TearDown]
		public void TearDown()
		{
			foreach (var packet in _addedPackets)
			{
				Bot.RemovePacket(packet);
			}
			_addedPackets.Clear();
			Packet.Enabled = true;
			Packet.Connected = false;
			Bot.PassiveDccTime = DateTime.MinValue;
			var reservation = XG.Business.Helper.PassiveDcc.Claim(Packet.Guid);
			XG.Business.Helper.PassiveDcc.Release(reservation);
			XG.Business.Helper.PassiveDcc.Configure(null, null, null, null);
		}

		[Test]
		public void DccOfferMatchedByNameTest()
		{
			// the older enabled packet must not take an offer for another file
			var other = AddPacket(2, "Other.File.S01E02.mkv", true);
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
			parser.OnAddDownload += (sender, e) => raisedEvent = e;

			Parse(parser, "\u0001DCC SEND Other.File.S01E02.mkv 1203194610 45001 100\u0001");

			Assert.IsNotNull(raisedEvent);
			Assert.AreSame(other, raisedEvent.Value1);
			Assert.AreEqual(45001, raisedEvent.Value4);
		}

		[Test]
		public void DccOfferWithQuotedNameTest()
		{
			var other = AddPacket(2, "Other File With Spaces.mkv", true);
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
			parser.OnAddDownload += (sender, e) => raisedEvent = e;

			Parse(parser, "\u0001DCC SEND \"Other File With Spaces.mkv\" 1203194610 45002 100\u0001");

			Assert.AreSame(other, raisedEvent.Value1);
		}

		[Test]
		public void StaleDccOfferIsCancelledTest()
		{
			// the bot re-sends its pending offer for a packet XG already gave up on
			Packet.Enabled = false;
			AddPacket(2, "Other.File.S01E02.mkv", true);
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
			string sentMessage = null;
			parser.OnAddDownload += (sender, e) => raisedEvent = e;
			parser.OnSendMessage += (sender, e) => sentMessage = e.Value3 + ": " + e.Value4;

			Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");

			Assert.IsNull(raisedEvent, "a stale offer must not start a download for another packet");
			Assert.AreEqual(Bot.Name + ": XDCC CANCEL", sentMessage);
		}

		[Test]
		public void AnOfferWhilePausedIsTakenOnlyIfItFitsTest()
		{
			var disks = new XG.Test.Business.Helper.FakeDisks().Install().Pause();
			try
			{
				var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
				EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
				var sent = new List<string>();
				EventArgs<Bot, int> queued = null;
				Notification notification = null;
				parser.OnAddDownload += (sender, e) => raisedEvent = e;
				parser.OnSendMessage += (sender, e) => sent.Add(e.Value3 + ": " + e.Value4);
				parser.OnQueueRequestFromBot += (sender, e) => queued = e;
				parser.OnNotificationAdded += (sender, e) => notification = e.Value1;
				Bot.State = Bot.States.Waiting;

				// 930 MB, 50 MB free
				Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");
				Assert.IsNull(raisedEvent, "no download started");
				CollectionAssert.AreEqual(new[] { Bot.Name + ": XDCC CANCEL" }, sent);
				Assert.IsTrue(Packet.Enabled, "the packet is asked for again when there is space");
				Assert.IsNull(notification, "nothing disabled, nothing blocklisted");
				Assert.AreSame(Bot, queued.Value1);
				Assert.AreEqual(Bot.States.Idle, Bot.State);

				// it fits: 930 MB + 100 MB kept free
				disks.Free[disks.Temp] = 1100 * XG.Test.Business.Helper.FakeDisks.MB;
				sent.Clear();
				Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");
				Assert.IsNotNull(raisedEvent);
				CollectionAssert.IsEmpty(sent);
			}
			finally
			{
				disks.Uninstall();
				Bot.State = Bot.States.Idle;
			}
		}

		[Test]
		public void AnOfferThatDoesNotFitIsRefusedAndHeldTest()
		{
			var disks = new XG.Test.Business.Helper.FakeDisks().Install();
			try
			{
				// not paused: 500 MB free, the offer 930 MB
				disks.Free[disks.Temp] = 500 * XG.Test.Business.Helper.FakeDisks.MB;
				XG.Business.Helper.FreeSpace.Check();
				Assert.IsFalse(XG.Business.Helper.FreeSpace.Paused);
				var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
				EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
				var sent = new List<string>();
				parser.OnAddDownload += (sender, e) => raisedEvent = e;
				parser.OnSendMessage += (sender, e) => sent.Add(e.Value3 + ": " + e.Value4);

				Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");
				Assert.IsNull(raisedEvent, "as Sonarr refuses a release that would leave less than the minimum");
				CollectionAssert.AreEqual(new[] { Bot.Name + ": XDCC CANCEL" }, sent);
				Assert.IsTrue(Packet.Enabled);
				Assert.IsTrue(XG.Business.Helper.FreeSpace.IsHeld(Packet));

				// the bot sends it again once it fits: taken, no longer held
				disks.Free[disks.Temp] = 2000 * XG.Test.Business.Helper.FakeDisks.MB;
				Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");
				Assert.IsNotNull(raisedEvent);
				Assert.IsFalse(XG.Business.Helper.FreeSpace.IsHeld(Packet));
			}
			finally
			{
				disks.Uninstall();
				Bot.State = Bot.States.Idle;
			}
		}

		[Test]
		public void TwoOffersAtOnceDoNotTakeTheSameSpaceTest()
		{
			var other = AddPacket(2, "Other.File.S01E02.mkv", true);
			other.RealSize = 975304559;
			var disks = new XG.Test.Business.Helper.FakeDisks().Install();
			try
			{
				// room for one of the two 930 MB files and the minimum
				disks.Free[disks.Temp] = 1500 * XG.Test.Business.Helper.FakeDisks.MB;
				var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
				var started = new List<Packet>();
				parser.OnAddDownload += (sender, e) => started.Add(e.Value1);

				Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");
				// the second comes before the first one's transfer is connected
				Parse(parser, "\u0001DCC SEND Other.File.S01E02.mkv 1203194610 45001 975304559\u0001");
				CollectionAssert.AreEqual(new[] { Packet }, started);
				Assert.IsTrue(XG.Business.Helper.FreeSpace.IsHeld(other));

				// the first one's download ended: its space is free for the other
				XG.Business.Helper.FreeSpace.Unreserve(Packet);
				Parse(parser, "\u0001DCC SEND Other.File.S01E02.mkv 1203194610 45001 975304559\u0001");
				CollectionAssert.AreEqual(new[] { Packet, other }, started);
			}
			finally
			{
				disks.Uninstall();
				Bot.State = Bot.States.Idle;
			}
		}

		[Test]
		public void AnOfferBiggerThanTheDiskIsNotHeldTest()
		{
			var disks = new XG.Test.Business.Helper.FakeDisks().Install();
			try
			{
				// a 500 MB disk, empty: 930 MB never fit
				disks.Total[disks.Temp] = 500 * XG.Test.Business.Helper.FakeDisks.MB;
				disks.Free[disks.Temp] = 500 * XG.Test.Business.Helper.FakeDisks.MB;
				var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
				EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
				var sent = new List<string>();
				Notification notification = null;
				parser.OnAddDownload += (sender, e) => raisedEvent = e;
				parser.OnSendMessage += (sender, e) => sent.Add(e.Value3 + ": " + e.Value4);
				parser.OnNotificationAdded += (sender, e) => notification = e.Value1;

				Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 975304559\u0001");
				Assert.IsNull(raisedEvent);
				CollectionAssert.AreEqual(new[] { Bot.Name + ": XDCC CANCEL" }, sent);
				Assert.IsFalse(Packet.Enabled, "it fails, the *Arr moves on");
				Assert.IsFalse(XG.Business.Helper.FreeSpace.IsHeld(Packet));
				Assert.AreEqual(Notification.Types.PacketTooBig, notification.Type);
				Assert.AreEqual("the file needs 930 MB, more than the whole disk of /fake/tmp/ (500 MB) with 100 MB kept free (Minimum Free Space)", notification.Reason);
				StringAssert.StartsWith("The file does not fit on XG's disk: ", XG.Business.Helper.FreeSpace.TooBig[Packet.Guid]);
			}
			finally
			{
				string reason;
				XG.Business.Helper.FreeSpace.TooBig.TryRemove(Packet.Guid, out reason);
				disks.Uninstall();
			}
		}

		[Test]
		public void PassiveDccOfferTest()
		{
			// port 0 asks XG to listen (reverse DCC), which it does not support
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
			Notification notification = null;
			parser.OnAddDownload += (sender, e) => raisedEvent = e;
			parser.OnNotificationAdded += (sender, e) => notification = e.Value1;

			Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 0 975304559 1234\u0001");

			Assert.IsNull(raisedEvent);
			Assert.IsFalse(Packet.Enabled);
			Assert.AreEqual(Notification.Types.BotSubmittedWrongData, notification.Type);
			// the message template names the packet and its bot
			Assert.AreSame(Packet, notification.Object1);
			// and the details of the event the reason, as logged
			Assert.AreEqual("submitted wrong port: 0 (passive DCC is not configured, see Settings › Downloads)", notification.Reason);
		}

		[Test]
		public void PassiveDccOfferAnsweredTest()
		{
			int port = XG.Test.Business.Helper.PassiveDccTest.FreePort();
			XG.Business.Helper.PassiveDcc.Configure("" + port, null, "203.0.113.7", null);
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
			string sentMessage = null;
			parser.OnAddDownload += (sender, e) => raisedEvent = e;
			parser.OnSendMessage += (sender, e) => sentMessage = e.Value4;

			Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 0 975304559 1234\u0001");

			Assert.IsNotNull(raisedEvent, "a passive offer starts a download on the reserved port");
			Assert.AreSame(Packet, raisedEvent.Value1);
			Assert.AreEqual(0, raisedEvent.Value2);
			Assert.AreEqual(port, raisedEvent.Value4);
			Assert.AreEqual("DCC SEND Testfile.with.a.long.name.mkv 3405803783 " + port + " 975304559 1234", sentMessage);
			Assert.IsTrue(Packet.Enabled);
			Assert.IsTrue(Bot.OffersPassiveDccOnly);
		}

		[Test]
		public void PassiveDccResumeTest()
		{
			int port = XG.Test.Business.Helper.PassiveDccTest.FreePort();
			XG.Business.Helper.PassiveDcc.Configure("" + port, null, "203.0.113.7", null);
			var part = new XG.Model.Domain.File(Packet.RealName, Packet.RealSize);
			part.CurrentSize = 2000000;
			var files = new Files();
			files.Add(part);
			var oldFiles = XG.Business.Helper.FileActions.Files;
			var oldTempPath = XG.Config.Properties.Settings.Default.TempPath;
			XG.Config.Properties.Settings.Default.TempPath = System.IO.Path.GetTempPath();
			string partPath = XG.Config.Properties.Settings.Default.TempPath + part.TmpName;
			System.IO.File.WriteAllBytes(partPath, new byte[0]);
			try
			{
				XG.Business.Helper.FileActions.Files = files;
				var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
				EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
				string sentMessage = null;
				parser.OnAddDownload += (sender, e) => raisedEvent = e;
				parser.OnSendMessage += (sender, e) => sentMessage = e.Value4;
				long position = 2000000 - XG.Config.Properties.Settings.Default.FileRollbackBytes;

				Parse(parser, "\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 0 975304559 1234\u0001");
				Assert.IsNull(raisedEvent, "the part is resumed first");
				Assert.AreEqual("DCC RESUME Testfile.with.a.long.name.mkv 0 " + position + " 1234", sentMessage);

				Parse(parser, "\u0001DCC ACCEPT Testfile.with.a.long.name.mkv 0 " + position + " 1234\u0001");
				Assert.IsNotNull(raisedEvent);
				Assert.AreEqual(position, raisedEvent.Value2);
				Assert.AreEqual(port, raisedEvent.Value4);
				Assert.AreEqual("DCC SEND Testfile.with.a.long.name.mkv 3405803783 " + port + " 975304559 1234", sentMessage);
			}
			finally
			{
				XG.Business.Helper.FileActions.Files = oldFiles;
				XG.Config.Properties.Settings.Default.TempPath = oldTempPath;
				System.IO.File.Delete(partPath);
			}
		}

		[Test]
		public void PassiveDccQuotedNameTest()
		{
			int port = XG.Test.Business.Helper.PassiveDccTest.FreePort();
			XG.Business.Helper.PassiveDcc.Configure("" + port, null, "203.0.113.7", null);
			var other = AddPacket(2, "Other File With Spaces.mkv", true);
			Packet.Enabled = false;
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			string sentMessage = null;
			parser.OnSendMessage += (sender, e) => sentMessage = e.Value4;

			Parse(parser, "\u0001DCC SEND \"Other File With Spaces.mkv\" 1203194610 0 100 77\u0001");

			// the bot gets its own file name back, quoted
			Assert.AreEqual("DCC SEND \"Other File With Spaces.mkv\" 3405803783 " + port + " 100 77", sentMessage);
			XG.Business.Helper.PassiveDcc.Release(XG.Business.Helper.PassiveDcc.Claim(other.Guid));
		}

		[Test]
		public void FirstOfferResumesPartFromAnotherBotTest()
		{
			// a part of the file is there from another bot; this packet was never offered, so it has no real name yet
			var packet = AddPacket(2, "Other.File.S01E02.mkv", true);
			Packet.Enabled = false;
			var part = new XG.Model.Domain.File("Other.File.S01E02.mkv", 5000000);
			part.CurrentSize = 2000000;
			var files = new Files();
			files.Add(part);
			var oldFiles = XG.Business.Helper.FileActions.Files;
			var oldTempPath = XG.Config.Properties.Settings.Default.TempPath;
			XG.Config.Properties.Settings.Default.TempPath = System.IO.Path.GetTempPath();
			string partPath = XG.Config.Properties.Settings.Default.TempPath + part.TmpName;
			System.IO.File.WriteAllBytes(partPath, new byte[0]);
			try
			{
				XG.Business.Helper.FileActions.Files = files;
				var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
				EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
				string sentMessage = null;
				parser.OnAddDownload += (sender, e) => raisedEvent = e;
				parser.OnSendMessage += (sender, e) => sentMessage = e.Value4;

				Parse(parser, "\u0001DCC SEND Other.File.S01E02.mkv 1203194610 45004 5000000\u0001");

				Assert.IsNull(raisedEvent, "the download must not start from the beginning");
				Assert.AreEqual("DCC RESUME Other.File.S01E02.mkv 45004 " + (2000000 - XG.Config.Properties.Settings.Default.FileRollbackBytes), sentMessage);
				Assert.AreEqual("Other.File.S01E02.mkv", packet.RealName);
			}
			finally
			{
				XG.Business.Helper.FileActions.Files = oldFiles;
				XG.Config.Properties.Settings.Default.TempPath = oldTempPath;
				System.IO.File.Delete(partPath);
			}
		}

		[Test]
		public void BrokenOffersAreRejectedTest()
		{
			var broken = new[]
			{
				"\u0001DCC SEND\u0001",
				"\u0001DCC SEND Testfile.with.a.long.name.mkv notanip 45000 975304559\u0001",
				"\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 port 975304559\u0001",
				"\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 99999999 975304559\u0001",
				"\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000 999999999999999999999999\u0001",
				"\u0001DCC SEND Testfile.with.a.long.name.mkv 1203194610 45000\u0001",
				"\u0001DCC ACCEPT\u0001",
				"\u0001DCC ACCEPT Testfile.with.a.long.name.mkv 45000 notanumber\u0001",
				"\u0001DCC SEND Testfile.with.a.long.name.mkv"
			};
			var reasons = new System.Collections.Generic.List<string>();
			foreach (string offer in broken)
			{
				Packet.Enabled = true;
				var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
				EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
				Notification notification = null;
				parser.OnAddDownload += (sender, e) => raisedEvent = e;
				parser.OnNotificationAdded += (sender, e) => notification = e.Value1;

				Assert.DoesNotThrow(() => Parse(parser, offer), offer);
				Assert.IsNull(raisedEvent, offer);
				Assert.IsFalse(Packet.Enabled, "a broken offer ends the request instead of asking forever: " + offer);
				Assert.AreEqual(Notification.Types.BotSubmittedWrongData, notification.Type, offer);
				// the reason of the log, with what the bot sent
				StringAssert.StartsWith("submitted wrong ", notification.Reason, offer);
				reasons.Add(notification.Reason);
			}
			Assert.AreEqual("submitted wrong port: 99999999", reasons[3]);
			StringAssert.StartsWith("submitted wrong data (no valid position in the resume): ", reasons[7]);
			StringAssert.Contains("45000 notanumber", reasons[7]);
		}

		[Test]
		public void BrokenOffersDoNotBreakTheListParserTest()
		{
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.XdccListSend();
			Assert.DoesNotThrow(() => Parse(parser, "\u0001DCC SEND\u0001"));
			Assert.DoesNotThrow(() => Parse(parser, "\u0001DCC SEND list.txt 1203194610\u0001"));
			Assert.DoesNotThrow(() => Parse(parser, "\u0001DCC "));
		}

		[Test]
		public void UnknownOfferNameUsesOldestPacketTest()
		{
			// some bots send a different file name than they list; keep the old behaviour then
			AddPacket(2, "Other.File.S01E02.mkv", true);
			var parser = new XG.Plugin.Irc.Parser.Types.Dcc.DownloadFromBot();
			EventArgs<Packet, Int64, IPAddress, int> raisedEvent = null;
			parser.OnAddDownload += (sender, e) => raisedEvent = e;

			Parse(parser, "\u0001DCC SEND Completely.Different.Name.mkv 1203194610 45003 100\u0001");

			Assert.AreSame(Packet, raisedEvent.Value1);
		}
	}
}
