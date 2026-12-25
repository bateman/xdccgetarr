//
//  BotDownloadTest.cs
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
using System.Net;
using System.Net.Sockets;
using System.Threading;
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.Model.Domain;
using XG.Plugin;
using XG.Plugin.Irc;
using FakeDisks = XG.Test.Business.Helper.FakeDisks;

namespace XG.Test.Plugin.Irc
{
	/// <summary>
	/// What a running download logs when its connection ends: a stop by XG itself is no error, a
	/// connection the bot breaks or the watcher closes is one.
	/// </summary>
	[TestFixture]
	public class BotDownloadTest
	{
		FakeDisks _disks;
		Files _oldFiles;
		string _folder;
		MemoryAppender _log;
		Level _oldLevel;
		TcpListener _listener;
		TcpClient _bot;
		Packet _packet;
		Scheduler _scheduler;
		BotDownload _download;
		ManualResetEventSlim _ended;

		static Logger Root
		{
			get { return ((Hierarchy) log4net.LogManager.GetRepository()).Root; }
		}

		[SetUp]
		public void SetUp()
		{
			_folder = System.IO.Directory.CreateTempSubdirectory("xg-download-").FullName + "/";
			_disks = new FakeDisks().Install(_folder, _folder);
			_oldFiles = FileActions.Files;
			FileActions.Files = new Files();

			var server = new Server { Name = "irc.test" };
			var channel = new Channel { Name = "#test" };
			server.AddChannel(channel);
			var bot = new Bot { Name = "Bot" };
			channel.AddBot(bot);
			int firstRead = Settings.Default.DownloadPerReadBytes;
			_packet = new Packet { Id = 1, Name = "Running.mkv", RealName = "Running.mkv", Size = 3L * firstRead, RealSize = 3L * firstRead };
			bot.AddPacket(_packet);
			_packet.Enabled = true;

			_log = new MemoryAppender { Threshold = Level.Info };
			_log.ActivateOptions();
			_oldLevel = Root.Level;
			Root.AddAppender(_log);
			Root.Level = Level.Info;
			Root.Repository.Configured = true;

			_listener = new TcpListener(IPAddress.Loopback, 0);
			_listener.Start();
			_scheduler = new Scheduler();
			_ended = new ManualResetEventSlim();
			_download = new BotDownload
			{
				Files = FileActions.Files,
				Packet = _packet,
				IP = IPAddress.Loopback,
				Port = ((IPEndPoint) _listener.LocalEndpoint).Port,
				MaxData = _packet.RealSize,
				Scheduler = _scheduler
			};
			_download.OnDisconnected += (aSender, aEventArgs) => _ended.Set();
			_download.Start("BotDownloadTest");

			// the first part is saved, then the download waits for the next one
			_bot = _listener.AcceptTcpClient();
			_bot.GetStream().Write(new byte[firstRead], 0, firstRead);
			Assert.IsTrue(SpinWait.SpinUntil(() => _download.File != null && _download.File.CurrentSize == firstRead, 5000), "running");
			Thread.Sleep(200);
		}

		[TearDown]
		public void TearDown()
		{
			_bot.Dispose();
			_listener.Stop();
			_ended.Wait(5000);
			_scheduler.Shutdown();
			Root.RemoveAppender(_log);
			Root.Level = _oldLevel;
			FileActions.Files = _oldFiles;
			_disks.Uninstall();
			System.IO.Directory.Delete(_folder, true);
		}

		LoggingEvent[] Logged()
		{
			Assert.IsTrue(_ended.Wait(5000), "ended");
			return _log.GetEvents();
		}

		void AssertLoggedAsStopped()
		{
			var stopped = Logged().Where(e => e.RenderedMessage.EndsWith(" stopped")).ToArray();
			Assert.AreEqual(1, stopped.Length);
			Assert.AreEqual(Level.Info, stopped[0].Level);
			Assert.IsEmpty(_log.GetEvents().Where(e => e.ExceptionObject != null));
		}

		void AssertLoggedAsError()
		{
			var fatal = Logged().Where(e => e.Level == Level.Fatal).ToArray();
			Assert.AreEqual(1, fatal.Length);
			Assert.IsInstanceOf<System.IO.IOException>(fatal[0].ExceptionObject);
			Assert.AreEqual(1, FileActions.Files.All.Count(), "the part stays");
		}

		[Test]
		public void ARemovedDownloadIsNoError()
		{
			_packet.Enabled = false;
			_packet.Commit();

			AssertLoggedAsStopped();
			Assert.IsEmpty(_log.GetEvents().Where(e => e.Level >= Level.Warn).Select(e => e.RenderedMessage));
			Assert.IsEmpty(FileActions.Files.All);
		}

		[Test]
		public void AShutdownIsNoError()
		{
			// the order of App.StopRun
			_scheduler.Shutdown();
			_download.Stop();

			AssertLoggedAsStopped();
			Assert.AreEqual(1, FileActions.Files.All.Count(), "the part stays");
		}

		[Test]
		public void AConnectionBrokenByTheBotIsAnError()
		{
			// a reset; the client's own Close() would end the connection regularly
			_bot.Client.Close(0);

			AssertLoggedAsError();
		}

		[Test]
		public void AStalledDownloadIsAnError()
		{
			new XG.Plugin.Irc.Job.ConnectionWatcher { Connection = _download, MaximalTimeAfterLastContact = 0 }.Execute();

			AssertLoggedAsError();
		}
	}
}
