// 
//  FileActions.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
// 
//  Copyright (c) 2012 Lars Formella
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
using NUnit.Framework;
using XG.Model.Domain;

namespace XG.Test.Business.Helper
{
	[TestFixture]
	public class FileActions
	{
		[Test]
		public void RemoveFile()
		{
			var file = new XG.Model.Domain.File("test", 1000);

			var files = new XG.Model.Domain.Files();
			files.Add(file);

			XG.Business.Helper.FileActions.Files = files;

			files.Remove(file);
		}

		[Test]
		public void FinishFileIntoResolvedFolderTest()
		{
			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-finish-test-" + System.Guid.NewGuid().ToString("N"));
			var settings = XG.Config.Properties.Settings.Default;
			string oldTemp = settings.TempPath, oldReady = settings.ReadyPath;
			var oldFiles = XG.Business.Helper.FileActions.Files;
			var oldServers = XG.Business.Helper.FileActions.Servers;
			string finishedPath = null;
			System.EventHandler<XG.Extensions.EventArgs<XG.Model.Domain.File, XG.Model.Domain.Packet[], string, bool>> finished = (s, e) => finishedPath = e.Value3;
			try
			{
				settings.TempPath = System.IO.Path.Combine(dir, "tmp") + System.IO.Path.DirectorySeparatorChar;
				settings.ReadyPath = System.IO.Path.Combine(dir, "dl") + System.IO.Path.DirectorySeparatorChar;
				System.IO.Directory.CreateDirectory(settings.TempPath);
				System.IO.Directory.CreateDirectory(settings.ReadyPath);

				var file = new XG.Model.Domain.File("Some.Show.S01E01.mkv", 10);
				file.CurrentSize = 10;
				System.IO.File.WriteAllBytes(settings.TempPath + file.TmpName, new byte[10]);
				var files = new XG.Model.Domain.Files();
				files.Add(file);
				XG.Business.Helper.FileActions.Files = files;
				XG.Business.Helper.FileActions.Servers = new XG.Model.Domain.Servers();
				XG.Business.Helper.FileActions.ReadyFolderResolver = (f, p) => settings.ReadyPath + "tv";
				XG.Business.Helper.FileActions.OnFileFinished += finished;

				XG.Business.Helper.FileActions.FinishFile(file);

				string expected = settings.ReadyPath + "tv" + System.IO.Path.DirectorySeparatorChar + "Some.Show.S01E01.mkv";
				Assert.AreEqual(expected, finishedPath);
				Assert.IsTrue(System.IO.File.Exists(expected));
			}
			finally
			{
				XG.Business.Helper.FileActions.OnFileFinished -= finished;
				XG.Business.Helper.FileActions.ReadyFolderResolver = null;
				XG.Business.Helper.FileActions.Files = oldFiles;
				XG.Business.Helper.FileActions.Servers = oldServers;
				settings.TempPath = oldTemp;
				settings.ReadyPath = oldReady;
				System.IO.Directory.Delete(dir, true);
			}
		}

		[Test]
		public void FinishFileFailedCarriesTheMoveErrorTest()
		{
			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-finish-test-" + System.Guid.NewGuid().ToString("N"));
			var settings = XG.Config.Properties.Settings.Default;
			string oldTemp = settings.TempPath, oldReady = settings.ReadyPath;
			var oldFiles = XG.Business.Helper.FileActions.Files;
			var oldServers = XG.Business.Helper.FileActions.Servers;
			Notification notification = null;
			System.EventHandler<XG.Extensions.EventArgs<Notification>> added = (s, e) => notification = e.Value1;
			try
			{
				settings.TempPath = System.IO.Path.Combine(dir, "tmp") + System.IO.Path.DirectorySeparatorChar;
				settings.ReadyPath = System.IO.Path.Combine(dir, "dl") + System.IO.Path.DirectorySeparatorChar;
				System.IO.Directory.CreateDirectory(settings.TempPath);
				System.IO.Directory.CreateDirectory(settings.ReadyPath);

				// complete, but its part is gone
				var file = new XG.Model.Domain.File("Some.Show.S01E02.mkv", 10);
				file.CurrentSize = 10;
				var files = new XG.Model.Domain.Files();
				files.Add(file);
				XG.Business.Helper.FileActions.Files = files;
				XG.Business.Helper.FileActions.Servers = new XG.Model.Domain.Servers();
				XG.Business.Helper.FileActions.OnNotificationAdded += added;

				XG.Business.Helper.FileActions.FinishFile(file);

				Assert.AreEqual(Notification.Types.FileFinishFailed, notification.Type);
				Assert.AreSame(file, notification.Object1);
				Assert.AreEqual("cant move the file to " + settings.ReadyPath + "Some.Show.S01E02.mkv: the file " + settings.TempPath + file.TmpName + " does not exist",
					notification.Reason);
			}
			finally
			{
				XG.Business.Helper.FileActions.OnNotificationAdded -= added;
				XG.Business.Helper.FileActions.Files = oldFiles;
				XG.Business.Helper.FileActions.Servers = oldServers;
				settings.TempPath = oldTemp;
				settings.ReadyPath = oldReady;
				System.IO.Directory.Delete(dir, true);
			}
		}

		[Test]
		public void TheAppKeepsTheEventsOfFileActionsTest()
		{
			var notifications = new Notifications();
			var file = new XG.Model.Domain.File("Some.Show.S01E03.mkv", 10);
			var forget = XG.Business.App.KeepFileNotifications(notifications);
			try
			{
				XG.Business.Helper.FileActions.FireNotificationAdded(Notification.Types.FileFinishFailed, file, "cant move the file");
				var kept = notifications.All.Single();
				Assert.AreEqual(Notification.Types.FileFinishFailed, kept.Type);
				Assert.AreSame(file, kept.Object1);
				Assert.AreEqual("cant move the file", kept.Reason);
			}
			finally
			{
				forget();
			}
			// until it stops
			XG.Business.Helper.FileActions.FireNotificationAdded(Notification.Types.FileFinishFailed, file);
			Assert.AreEqual(1, notifications.All.Count());
		}

		/// <summary>
		/// Finishes a file of 10 bytes and returns the names of the packets FinishFile disabled.
		/// </summary>
		static string[] FinishAndDisabled(string aFileName, params Packet[] aPackets)
		{
			return FinishAndDisabled(aFileName, 10, aPackets);
		}

		static string[] FinishAndDisabled(string aFileName, long aFileSize, params Packet[] aPackets)
		{
			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-finish-test-" + System.Guid.NewGuid().ToString("N"));
			var settings = XG.Config.Properties.Settings.Default;
			string oldTemp = settings.TempPath, oldReady = settings.ReadyPath;
			var oldFiles = XG.Business.Helper.FileActions.Files;
			var oldServers = XG.Business.Helper.FileActions.Servers;
			string[] finishing = null;
			System.EventHandler<XG.Extensions.EventArgs<XG.Model.Domain.File, Packet[]>> onFinishing = (s, e) => finishing = e.Value2.Select(p => p.Name).ToArray();
			try
			{
				settings.TempPath = System.IO.Path.Combine(dir, "tmp") + System.IO.Path.DirectorySeparatorChar;
				settings.ReadyPath = System.IO.Path.Combine(dir, "dl") + System.IO.Path.DirectorySeparatorChar;
				System.IO.Directory.CreateDirectory(settings.TempPath);
				System.IO.Directory.CreateDirectory(settings.ReadyPath);

				var servers = new Servers();
				var server = new Server { Name = "irc.test.net" };
				servers.Add(server);
				var channel = new Channel { Name = "#test" };
				server.AddChannel(channel);
				var bot = new Bot { Name = "Bot" };
				channel.AddBot(bot);
				int id = 1;
				foreach (var packet in aPackets)
				{
					packet.Id = id++;
					bot.AddPacket(packet);
					packet.Enabled = true;
				}

				var file = new XG.Model.Domain.File(aFileName, aFileSize);
				file.CurrentSize = aFileSize;
				using (var stream = System.IO.File.Create(settings.TempPath + file.TmpName))
				{
					stream.SetLength(aFileSize);
				}
				var files = new XG.Model.Domain.Files();
				files.Add(file);
				XG.Business.Helper.FileActions.Files = files;
				XG.Business.Helper.FileActions.Servers = servers;
				XG.Business.Helper.FileActions.OnFileFinishing += onFinishing;

				XG.Business.Helper.FileActions.FinishFile(file);

				var disabled = aPackets.Where(p => !p.Enabled).Select(p => p.Name).ToArray();
				CollectionAssert.AreEquivalent(disabled, finishing, "the packets announced as finishing are the ones disabled");
				return disabled;
			}
			finally
			{
				XG.Business.Helper.FileActions.OnFileFinishing -= onFinishing;
				XG.Business.Helper.FileActions.Files = oldFiles;
				XG.Business.Helper.FileActions.Servers = oldServers;
				settings.TempPath = oldTemp;
				settings.ReadyPath = oldReady;
				System.IO.Directory.Delete(dir, true);
			}
		}

		[Test]
		public void FinishFileDisablesOnlyTheSameFileTest()
		{
			// a name with only a few latin characters shrinks to "01mkv": it must not match every "... 01.mkv"
			CollectionAssert.AreEquivalent(new[] { "Shingeki - 01.mkv" }, FinishAndDisabled("進撃の巨人 - 01.mkv",
				new Packet { Name = "OtherShow - 01.mkv", Size = 10 },
				new Packet { Name = "TheShow.S01E01.mkv", Size = 10 },
				new Packet { Name = "Shingeki - 01.mkv", Size = 10, RealName = "進撃の巨人 - 01.mkv", RealSize = 10 }));

			// another show whose name ends the same way, and the same name with another size, are other files
			CollectionAssert.AreEquivalent(new[] { "Show.S01E01.mkv", "Show S01E01.mkv" }, FinishAndDisabled("Show.S01E01.mkv",
				new Packet { Name = "TheShow.S01E01.mkv", Size = 10 },
				new Packet { Name = "Show.S01E01.mkv", Size = 11 },
				new Packet { Name = "Show.S01E01.mkv", Size = 10 },
				new Packet { Name = "Show S01E01.mkv", Size = 9, RealName = "Show_S01E01.mkv", RealSize = 10 }));
		}

		[Test]
		public void FinishFileDisablesTheSameFileOnAnotherBotByItsListingTest()
		{
			// the same file on another bot, never offered: only the listing's rounded size ("350M")
			const long size = 367105024;
			CollectionAssert.AreEquivalent(new[] { "Some.Show.S01E01.720p.mkv", "Some.Show.S01E01.720p.mkv " }, FinishAndDisabled("Some.Show.S01E01.720p.mkv", size,
				new Packet { Name = "Some.Show.S01E01.720p.mkv", Size = size, RealName = "Some.Show.S01E01.720p.mkv", RealSize = size },
				new Packet { Name = "Some.Show.S01E01.720p.mkv ", Size = 367001600 },
				// another episode, and the same name far off in size, are other files
				new Packet { Name = "Some.Show.S01E02.720p.mkv", Size = 367001600 },
				new Packet { Name = "Some.Show.S01E01.720p.mkv", Size = 734003200 },
				// offered under another name: not this file
				new Packet { Name = "Some.Show.S01E01.720p.mkv", Size = 367001600, RealName = "Other.mkv", RealSize = 367001600 }));

			// a name that shrinks to little ("01mkv") never matches by the listing alone
			CollectionAssert.AreEquivalent(new[] { "Shingeki - 01.mkv" }, FinishAndDisabled("進撃の巨人 - 01.mkv", size,
				new Packet { Name = "Shingeki - 01.mkv", Size = size, RealName = "進撃の巨人 - 01.mkv", RealSize = size },
				new Packet { Name = "進撃の巨人 - 01.mkv", Size = 367001600 },
				new Packet { Name = "Other - 01.mkv", Size = 367001600 }));
		}
	}
}
