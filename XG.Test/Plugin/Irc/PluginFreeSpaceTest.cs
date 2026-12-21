//
//  PluginFreeSpaceTest.cs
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
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Extensions;
using XG.Model.Domain;
using FakeDisks = XG.Test.Business.Helper.FakeDisks;

namespace XG.Test.Plugin.Irc
{
	/// <summary>
	/// Minimum Free Space in the IRC plugin: what an accepted offer reserved is free again when its
	/// download does not start, or ends.
	/// </summary>
	[TestFixture]
	public class PluginFreeSpaceTest
	{
		FakeDisks _disks;
		Files _oldFiles;
		int _oldMaxDownloads;
		Packet _packet;
		XG.Plugin.Irc.Plugin _plugin;

		[SetUp]
		public void SetUp()
		{
			_oldFiles = FileActions.Files;
			_oldMaxDownloads = XG.Config.Properties.Settings.Default.MaxDownloads;
			_disks = new FakeDisks().Install();
			_disks.Free[_disks.Temp] = 1000 * FakeDisks.MB;

			var server = new Server { Name = "irc.test" };
			var channel = new Channel { Name = "#test" };
			server.AddChannel(channel);
			var bot = new Bot { Name = "Bot" };
			channel.AddBot(bot);
			_packet = new Packet { Id = 1, Name = "Reserved.mkv", Size = 800 * FakeDisks.MB };
			bot.AddPacket(_packet);
			_packet.Enabled = true;

			_plugin = new XG.Plugin.Irc.Plugin { Files = new Files() };
			FileActions.Files = _plugin.Files;
			FreeSpace.Reserve(_packet, 800 * FakeDisks.MB, 800 * FakeDisks.MB);
			Assert.IsNotNull(FreeSpace.OfferDoesNotFit(200 * FakeDisks.MB, 200 * FakeDisks.MB), "reserved");
		}

		[TearDown]
		public void TearDown()
		{
			XG.Config.Properties.Settings.Default.MaxDownloads = _oldMaxDownloads;
			_disks.Uninstall();
			FileActions.Files = _oldFiles;
		}

		static void Invoke(object aTarget, string aMethod, params object[] aArguments)
		{
			typeof(XG.Plugin.Irc.Plugin).GetMethod(aMethod, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(aTarget, aArguments);
		}

		[Test]
		public void ADownloadNotStartedForTheDownloadLimitFreesItsReservation()
		{
			XG.Config.Properties.Settings.Default.MaxDownloads = 1;
			var running = new File("Running.mkv", 1) { CurrentSize = 1 };
			running.Connected = true;
			_plugin.Files.Add(running);

			Invoke(_plugin, "BotConnect", this, new EventArgs<Packet, Int64, IPAddress, int>(_packet, 0, IPAddress.Loopback, 45000));

			Assert.IsNull(FreeSpace.OfferDoesNotFit(200 * FakeDisks.MB, 200 * FakeDisks.MB));
		}

		[Test]
		public void AnEndedDownloadFreesItsReservation()
		{
			var downloads = (HashSet<XG.Plugin.Irc.BotDownload>) typeof(XG.Plugin.Irc.Plugin)
				.GetField("_botDownloads", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_plugin);
			downloads.Add(new XG.Plugin.Irc.BotDownload { Packet = _packet });

			Invoke(_plugin, "BotDisconnected", this, new EventArgs<Packet>(_packet));

			Assert.IsNull(FreeSpace.OfferDoesNotFit(200 * FakeDisks.MB, 200 * FakeDisks.MB));
		}
	}
}
