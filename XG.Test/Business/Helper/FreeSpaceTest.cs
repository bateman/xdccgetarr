//
//  FreeSpaceTest.cs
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
using System.IO;
using System.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Extensions;
using XG.Model.Domain;
using File = XG.Model.Domain.File;

namespace XG.Test.Business.Helper
{
	/// <summary>
	/// Disks of the tests: the free space and the disk of each folder as set; a folder without a disk
	/// is on "temp". Install() puts them in place for the Temporary and Download Folders of the
	/// settings, Uninstall() resumes and puts the system's back.
	/// </summary>
	public class FakeDisks : FreeSpace.IDisks
	{
		public const long MB = 1024 * 1024;

		public readonly Dictionary<string, long?> Free = new Dictionary<string, long?>();
		public readonly Dictionary<string, string> Disk = new Dictionary<string, string>();
		public readonly Dictionary<string, long?> Total = new Dictionary<string, long?>();
		public bool Throws;

		public long? AvailableBytes(string aFolder)
		{
			if (Throws)
			{
				throw new IOException("the share is gone");
			}
			long? free;
			return Free.TryGetValue(aFolder, out free) ? free : 1000000 * MB;
		}

		public long? TotalBytes(string aFolder)
		{
			long? total;
			return Total.TryGetValue(aFolder, out total) ? total : 2000000 * MB;
		}

		public string DiskOf(string aFolder)
		{
			string disk;
			return Disk.TryGetValue(aFolder, out disk) ? disk : "temp";
		}

		string _oldTemp, _oldReady;
		int _oldMinimum;

		public string Temp { get; private set; }
		public string Ready { get; private set; }

		public FakeDisks Install(string aTemp = "/fake/tmp/", string aReady = "/fake/dl/")
		{
			var settings = XG.Config.Properties.Settings.Default;
			_oldTemp = settings.TempPath;
			_oldReady = settings.ReadyPath;
			_oldMinimum = settings.MinimumFreeSpace;
			settings.TempPath = Temp = aTemp;
			settings.ReadyPath = Ready = aReady;
			settings.MinimumFreeSpace = FreeSpace.DefaultMinimum;
			FreeSpace.Disks = this;
			// what offers of other tests held or reserved
			FreeSpace.Forget();
			return this;
		}

		/// <summary>the Temporary Folder with less than the minimum, checked</summary>
		public FakeDisks Pause()
		{
			Free[Temp] = 50 * MB;
			FreeSpace.Check();
			Assert.IsTrue(FreeSpace.Paused);
			return this;
		}

		public void Uninstall()
		{
			Throws = false;
			Free.Clear();
			Total.Clear();
			FreeSpace.Check();
			FreeSpace.Forget();
			FreeSpace.Disks = new FreeSpace.SystemDisks();
			var settings = XG.Config.Properties.Settings.Default;
			settings.TempPath = _oldTemp;
			settings.ReadyPath = _oldReady;
			settings.MinimumFreeSpace = _oldMinimum;
		}
	}

	[TestFixture]
	public class FreeSpaceTest
	{
		FakeDisks _disks;
		List<Notification> _events;
		EventHandler<EventArgs<Notification>> _added;
		Files _oldFiles;
		Servers _oldServers;

		[SetUp]
		public void SetUp()
		{
			_oldFiles = XG.Business.Helper.FileActions.Files;
			_oldServers = XG.Business.Helper.FileActions.Servers;
			XG.Business.Helper.FileActions.Files = new Files();
			XG.Business.Helper.FileActions.Servers = new Servers();
			// moves other tests left waiting: none of their files is among these
			XG.Business.Helper.FileActions.RetryWaitingMoves();
			_disks = new FakeDisks().Install();
			_events = new List<Notification>();
			_added = (s, e) => _events.Add(e.Value1);
			XG.Business.Helper.FileActions.OnNotificationAdded += _added;
		}

		[TearDown]
		public void TearDown()
		{
			XG.Business.Helper.FileActions.OnNotificationAdded -= _added;
			_disks.Uninstall();
			XG.Business.Helper.FileActions.Files = new Files();
			XG.Business.Helper.FileActions.RetryWaitingMoves();
			XG.Business.Helper.FileActions.Files = _oldFiles;
			XG.Business.Helper.FileActions.Servers = _oldServers;
		}

		[Test]
		public void PausesBelowTheMinimumAndResumesByItself()
		{
			int resumed = 0;
			EventHandler onResumed = (s, e) => resumed++;
			FreeSpace.OnResumed += onResumed;
			try
			{
				_disks.Free[_disks.Temp] = 150 * FakeDisks.MB;
				FreeSpace.Check();
				Assert.IsFalse(FreeSpace.Paused);
				Assert.IsNull(FreeSpace.PausedMessage);
				Assert.AreEqual(0, _events.Count);

				_disks.Free[_disks.Temp] = 99 * FakeDisks.MB;
				FreeSpace.Check();
				FreeSpace.Check();
				Assert.IsTrue(FreeSpace.Paused);
				Assert.AreEqual("Downloads paused: less than 100 MB free on /fake/tmp/", FreeSpace.PausedMessage);
				// once, with the folder and its free space
				Assert.AreEqual(1, _events.Count);
				Assert.AreEqual(Notification.Types.DownloadsPaused, _events[0].Type);
				Assert.IsNull(_events[0].Object1);
				Assert.AreEqual("Less than 100 MB free on /fake/tmp/: 99 MB free", _events[0].Reason);

				_disks.Free[_disks.Temp] = 2048 * FakeDisks.MB;
				FreeSpace.Check();
				Assert.IsFalse(FreeSpace.Paused);
				Assert.IsNull(FreeSpace.PausedMessage);
				Assert.AreEqual(1, resumed);
				Assert.AreEqual(2, _events.Count);
				Assert.AreEqual(Notification.Types.DownloadsResumed, _events[1].Type);
				Assert.AreEqual("/fake/tmp/: 2048 MB free", _events[1].Reason);
			}
			finally
			{
				FreeSpace.OnResumed -= onResumed;
			}
		}

		[Test]
		public void TheMinimumOfTheSettingsNeverBelowSonarrsLowest()
		{
			XG.Config.Properties.Settings.Default.MinimumFreeSpace = 500;
			_disks.Free[_disks.Temp] = 400 * FakeDisks.MB;
			FreeSpace.Check();
			Assert.IsTrue(FreeSpace.Paused);
			StringAssert.Contains("less than 500 MB", FreeSpace.PausedMessage);

			// an xg.config edited by hand
			XG.Config.Properties.Settings.Default.MinimumFreeSpace = 1;
			Assert.AreEqual(100, FreeSpace.Minimum);
			FreeSpace.Check();
			Assert.IsFalse(FreeSpace.Paused);
		}

		[Test]
		public void TheDownloadFolderIsCheckedOnlyOnAnotherDisk()
		{
			_disks.Free[_disks.Ready] = 10 * FakeDisks.MB;
			FreeSpace.Check();
			Assert.IsFalse(FreeSpace.Paused, "on the Temporary Folder's disk: its free space is the Temporary Folder's");
			CollectionAssert.AreEqual(new[] { _disks.Temp }, FreeSpace.CheckedFolders());

			_disks.Disk[_disks.Ready] = "downloads";
			CollectionAssert.AreEqual(new[] { _disks.Temp, _disks.Ready }, FreeSpace.CheckedFolders());
			FreeSpace.Check();
			Assert.IsTrue(FreeSpace.Paused);
			Assert.AreEqual("Downloads paused: less than 100 MB free on /fake/dl/", FreeSpace.PausedMessage);
		}

		[Test]
		public void UnknownFreeSpaceNeverPauses()
		{
			// a share that tells no size
			_disks.Free[_disks.Temp] = null;
			FreeSpace.Check();
			Assert.IsFalse(FreeSpace.Paused);
			Assert.IsNull(FreeSpace.OfferDoesNotFit(1000000 * FakeDisks.MB, 1000000 * FakeDisks.MB));
			Assert.IsNull(FreeSpace.MoveDoesNotFit("/fake/elsewhere/", 1000000 * FakeDisks.MB));

			_disks.Throws = true;
			FreeSpace.Check();
			Assert.IsFalse(FreeSpace.Paused);
			Assert.AreEqual(0, _events.Count);

			// paused already: no folder is known to be too full any more
			_disks.Throws = false;
			_disks.Pause();
			_disks.Throws = true;
			FreeSpace.Check();
			Assert.IsFalse(FreeSpace.Paused);
		}

		[Test]
		public void AnOfferFitsWithTheRunningDownloadsCounted()
		{
			_disks.Free[_disks.Temp] = 1000 * FakeDisks.MB;
			var running = new File("Running.mkv", 400 * FakeDisks.MB) { CurrentSize = 100 * FakeDisks.MB };
			running.Connected = true;
			// complete or not running: needs nothing more
			var idle = new File("Idle.mkv", 900 * FakeDisks.MB);
			XG.Business.Helper.FileActions.Files.Add(running);
			XG.Business.Helper.FileActions.Files.Add(idle);

			// 600 + 300 still to come + 100 kept free
			Assert.IsNull(FreeSpace.OfferDoesNotFit(600 * FakeDisks.MB, 600 * FakeDisks.MB));
			string reason = FreeSpace.OfferDoesNotFit(601 * FakeDisks.MB, 601 * FakeDisks.MB);
			Assert.AreEqual("it needs 601 MB, the running downloads 300 MB more and 100 MB stay free (Minimum Free Space), but /fake/tmp/ has 1000 MB free", reason);

			// the Download Folder on its own disk gets the whole files: the running one's 400 MB, the
			// finished one waiting to move there, and the offer's
			_disks.Disk[_disks.Ready] = "downloads";
			_disks.Free[_disks.Ready] = 1000 * FakeDisks.MB;
			Assert.IsNull(FreeSpace.OfferDoesNotFit(10 * FakeDisks.MB, 500 * FakeDisks.MB));
			Assert.AreEqual("it needs 501 MB, the downloads going there 400 MB more and 100 MB stay free (Minimum Free Space), but /fake/dl/ has 1000 MB free",
				FreeSpace.OfferDoesNotFit(10 * FakeDisks.MB, 501 * FakeDisks.MB));
			var waiting = new File("Waiting.mkv", 200 * FakeDisks.MB) { CurrentSize = 200 * FakeDisks.MB };
			XG.Business.Helper.FileActions.Files.Add(waiting);
			_disks.Free[_disks.Ready] = 0;
			XG.Business.Helper.FileActions.FinishFile(waiting);
			_disks.Free[_disks.Ready] = 1000 * FakeDisks.MB;
			StringAssert.Contains("the downloads going there 600 MB more", FreeSpace.OfferDoesNotFit(10 * FakeDisks.MB, 301 * FakeDisks.MB));
			Assert.IsNull(FreeSpace.OfferDoesNotFit(10 * FakeDisks.MB, 300 * FakeDisks.MB));
			XG.Business.Helper.FileActions.Files.Remove(waiting);
			XG.Business.Helper.FileActions.RetryWaitingMoves();
		}

		[Test]
		public void AHeldPacketIsLetGoWhenTheSpaceGrows()
		{
			var channel = new Channel { Name = "#test" };
			var bot = new Bot { Name = "Bot" };
			channel.AddBot(bot);
			var packet = new Packet { Id = 1, Name = "Big.mkv", Size = 600 * FakeDisks.MB };
			var other = new Packet { Id = 2, Name = "Gone.mkv", Size = 1 };
			bot.AddPacket(packet);
			bot.AddPacket(other);
			packet.Enabled = true;
			other.Enabled = true;
			var released = new List<Packet>();
			EventHandler<EventArgs<Packet>> onReleased = (s, e) => released.Add(e.Value1);
			FreeSpace.OnReleased += onReleased;
			try
			{
				_disks.Free[_disks.Temp] = 500 * FakeDisks.MB;
				Assert.IsTrue(FreeSpace.Hold(packet, 600 * FakeDisks.MB, 600 * FakeDisks.MB));
				Assert.IsFalse(FreeSpace.Hold(packet, 600 * FakeDisks.MB, 600 * FakeDisks.MB), "held once, logged once");
				FreeSpace.Hold(other, 10000 * FakeDisks.MB, 10000 * FakeDisks.MB);
				Assert.IsTrue(FreeSpace.IsHeld(packet));

				FreeSpace.Check();
				Assert.IsFalse(FreeSpace.Paused, "only this packet waits, the downloads go on");
				Assert.IsTrue(FreeSpace.IsHeld(packet));

				// 600 MB and 100 MB kept free
				_disks.Free[_disks.Temp] = 699 * FakeDisks.MB;
				other.Enabled = false;
				FreeSpace.Check();
				Assert.IsTrue(FreeSpace.IsHeld(packet));
				Assert.IsFalse(FreeSpace.IsHeld(other), "a disabled packet is forgotten");
				CollectionAssert.IsEmpty(released);

				_disks.Free[_disks.Temp] = 700 * FakeDisks.MB;
				FreeSpace.Check();
				Assert.IsFalse(FreeSpace.IsHeld(packet));
				CollectionAssert.AreEqual(new[] { packet }, released);
				FreeSpace.Check();
				Assert.AreEqual(1, released.Count);
			}
			finally
			{
				FreeSpace.OnReleased -= onReleased;
			}
		}

		[Test]
		public void OneHeldPacketIsLetGoPerCheck()
		{
			var channel = new Channel { Name = "#test" };
			var bot = new Bot { Name = "Bot" };
			channel.AddBot(bot);
			var first = new Packet { Id = 1, Name = "First.mkv", Size = 1 };
			var second = new Packet { Id = 2, Name = "Second.mkv", Size = 1 };
			bot.AddPacket(first);
			bot.AddPacket(second);
			first.Enabled = true;
			second.Enabled = true;
			var released = new List<Packet>();
			EventHandler<EventArgs<Packet>> onReleased = (s, e) => released.Add(e.Value1);
			FreeSpace.OnReleased += onReleased;
			try
			{
				_disks.Free[_disks.Temp] = 0;
				FreeSpace.Hold(first, 600 * FakeDisks.MB, 600 * FakeDisks.MB);
				System.Threading.Thread.Sleep(20);
				FreeSpace.Hold(second, 600 * FakeDisks.MB, 600 * FakeDisks.MB);
				// room for both, but the first one's offer is weighed before the second is let go
				_disks.Free[_disks.Temp] = 5000 * FakeDisks.MB;
				FreeSpace.Check();
				CollectionAssert.AreEqual(new[] { first }, released);
				FreeSpace.Check();
				CollectionAssert.AreEqual(new[] { first, second }, released);
			}
			finally
			{
				FreeSpace.OnReleased -= onReleased;
			}
		}

		[Test]
		public void ARemovedPacketIsNoLongerHeldNorReserved()
		{
			var channel = new Channel { Name = "#test" };
			var bot = new Bot { Name = "Bot" };
			channel.AddBot(bot);
			var removed = new Packet { Id = 1, Name = "Removed.mkv", Size = 1 };
			var gone = new Packet { Id = 2, Name = "Gone.mkv", Size = 1 };
			bot.AddPacket(removed);
			bot.AddPacket(gone);
			removed.Enabled = true;
			gone.Enabled = true;
			var released = new List<Packet>();
			EventHandler<EventArgs<Packet>> onReleased = (s, e) => released.Add(e.Value1);
			FreeSpace.OnReleased += onReleased;
			try
			{
				_disks.Free[_disks.Temp] = 1000 * FakeDisks.MB;
				FreeSpace.Hold(removed, 5000 * FakeDisks.MB, 5000 * FakeDisks.MB);
				FreeSpace.Reserve(gone, 800 * FakeDisks.MB, 800 * FakeDisks.MB);
				Assert.IsNotNull(FreeSpace.OfferDoesNotFit(200 * FakeDisks.MB, 200 * FakeDisks.MB), "the reservation counts");

				// removing keeps the Parent
				bot.RemovePacket(removed);
				Assert.AreSame(bot, removed.Parent);
				// a bot that left the channel
				var other = new Bot { Name = "Other" };
				channel.AddBot(other);
				channel.RemoveBot(other);
				FreeSpace.Hold(new Packet { Id = 3, Name = "Left.mkv", Size = 1, Parent = other }, 1, 1);
				bot.RemovePacket(gone);
				FreeSpace.Check();
				Assert.IsFalse(FreeSpace.IsHeld(removed));
				CollectionAssert.IsEmpty(released, "nothing to ask for");
				Assert.IsNull(FreeSpace.OfferDoesNotFit(200 * FakeDisks.MB, 200 * FakeDisks.MB), "nor counted");
			}
			finally
			{
				FreeSpace.OnReleased -= onReleased;
			}
		}

		[Test]
		public void AReservationCountsUntilTheTransferIsConnected()
		{
			var packet = new Packet { Id = 1, Name = "Reserved.mkv", Size = 1 };
			_disks.Free[_disks.Temp] = 1000 * FakeDisks.MB;
			FreeSpace.Reserve(packet, 500 * FakeDisks.MB, 500 * FakeDisks.MB);
			Assert.IsNull(FreeSpace.OfferDoesNotFit(400 * FakeDisks.MB, 400 * FakeDisks.MB));
			StringAssert.Contains("the running downloads 500 MB more", FreeSpace.OfferDoesNotFit(401 * FakeDisks.MB, 401 * FakeDisks.MB));
			// connected: its file counts instead (none here)
			packet.Connected = true;
			Assert.IsNull(FreeSpace.OfferDoesNotFit(800 * FakeDisks.MB, 800 * FakeDisks.MB));
			packet.Connected = false;
			FreeSpace.Unreserve(packet);
			Assert.IsNull(FreeSpace.OfferDoesNotFit(900 * FakeDisks.MB, 900 * FakeDisks.MB));
		}

		[Test]
		public void AnySizeIsSafe()
		{
			_disks.Free[_disks.Temp] = 1000 * FakeDisks.MB;
			_disks.Disk[_disks.Ready] = "downloads";
			Assert.IsNotNull(FreeSpace.OfferDoesNotFit(long.MaxValue, long.MaxValue));
			Assert.IsNotNull(FreeSpace.OfferDoesNotFit(1, long.MaxValue), "too big for the Download Folder's disk");
			Assert.IsNotNull(FreeSpace.OfferNeverFits(long.MaxValue, 1));
			Assert.IsNotNull(FreeSpace.MoveDoesNotFit(_disks.Ready, long.MaxValue));
			// a negative size needs nothing
			Assert.IsNull(FreeSpace.OfferDoesNotFit(-1, long.MinValue));
			Assert.IsNull(FreeSpace.MoveDoesNotFit(_disks.Ready, -5));

			// running downloads of any size
			var huge = new File("Huge.mkv", long.MaxValue);
			huge.Connected = true;
			XG.Business.Helper.FileActions.Files.Add(huge);
			FreeSpace.Reserve(new Packet { Id = 9, Name = "Huge2.mkv" }, long.MaxValue, long.MaxValue);
			Assert.IsNotNull(FreeSpace.OfferDoesNotFit(1, 1));
			Assert.IsNotNull(FreeSpace.OfferDoesNotFit(long.MaxValue, long.MaxValue));
		}

		[Test]
		public void AnOfferBiggerThanTheDiskNeverFits()
		{
			_disks.Total[_disks.Temp] = 1000 * FakeDisks.MB;
			Assert.IsNull(FreeSpace.OfferNeverFits(900 * FakeDisks.MB, 900 * FakeDisks.MB));
			StringAssert.Contains("more than the whole disk of /fake/tmp/ (1000 MB)", FreeSpace.OfferNeverFits(901 * FakeDisks.MB, 901 * FakeDisks.MB));
			_disks.Total[_disks.Temp] = null;
			Assert.IsNull(FreeSpace.OfferNeverFits(long.MaxValue, long.MaxValue), "unknown: it may fit");

			_disks.Disk[_disks.Ready] = "downloads";
			_disks.Total[_disks.Ready] = 1000 * FakeDisks.MB;
			StringAssert.Contains("/fake/dl/", FreeSpace.OfferNeverFits(1, 2000 * FakeDisks.MB), "the whole file goes there");
		}

		[Test]
		public void TheDiskOfAFolderInMountInfo()
		{
			var lines = new[]
			{
				"1 0 0:50 / / rw,relatime - overlay overlay rw,lowerdir=/x",
				"2 1 8:1 /srv/appdata/xg /config rw,relatime - ext4 /dev/sda1 rw",
				"3 1 8:1 /srv/media/downloads /downloads rw,relatime - ext4 /dev/sda1 rw",
				"4 1 0:60 / /media/My\\040Disk rw - ext4 /dev/sdb1 rw",
				"5 3 8:17 / /downloads/big rw - xfs /dev/sdb2 rw",
				// mounted again on the same point: it covers the first
				"6 1 0:70 / /mnt/share rw - nfs4 server:/a rw",
				"7 1 0:71 / /mnt/share rw - nfs4 server:/b rw",
				"broken"
			};
			Func<string, string> diskOf = p => FreeSpace.SystemDisks.DiskIn(lines, p);
			Assert.AreEqual("dev:0:50", diskOf("/app/ui"), "the overlay root");
			Assert.AreEqual("dev:8:1", diskOf("/config/tmp/"));
			Assert.AreEqual(diskOf("/config/tmp/"), diskOf("/downloads/"), "two bind mounts of one disk");
			Assert.AreEqual("dev:8:17", diskOf("/downloads/big/tv"), "the deepest mount point");
			Assert.AreEqual("dev:8:1", diskOf("/downloads/bigger"), "a name that only starts like a mount point");
			Assert.AreEqual("dev:0:60", diskOf("/media/My Disk/dl"), "\\040 is a space");
			Assert.AreEqual("dev:0:71", diskOf("/mnt/share/dl"), "the later of two mounts on one point");
			Assert.IsNull(FreeSpace.SystemDisks.DiskIn(new[] { "2 1 8:1 / /config rw - ext4 /dev/sda1 rw" }, "/downloads"));
		}

		[Test]
		public void AFolderBehindASymbolicLinkIsOnTheDiskItLeadsTo()
		{
			string dir = Path.Combine(Path.GetTempPath(), "xg-freespace-link-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			try
			{
				string link = Path.Combine(dir, "proc");
				Directory.CreateSymbolicLink(link, "/proc");
				var disks = new FreeSpace.SystemDisks();
				Assert.AreEqual(disks.DiskOf("/proc/self"), disks.DiskOf(Path.Combine(link, "self")));
				Assert.AreNotEqual(disks.DiskOf(dir), disks.DiskOf(link));
			}
			finally
			{
				Directory.Delete(dir, true);
			}
		}

		[Test]
		public void AMoveToAnotherDiskNeedsTheFileAndTheMinimum()
		{
			Assert.IsNull(FreeSpace.MoveDoesNotFit(_disks.Ready, 5000 * FakeDisks.MB), "a rename on the same disk needs no space");

			_disks.Disk[_disks.Ready] = "downloads";
			_disks.Free[_disks.Ready] = 600 * FakeDisks.MB;
			Assert.IsNull(FreeSpace.MoveDoesNotFit(_disks.Ready, 500 * FakeDisks.MB));
			Assert.AreEqual("/fake/dl/ has 600 MB free, the file needs 501 MB and 100 MB stay free (Minimum Free Space)",
				FreeSpace.MoveDoesNotFit(_disks.Ready, 501 * FakeDisks.MB));
		}

		[Test]
		public void TheMoveWaitsForSpaceAndIsDoneLater()
		{
			string dir = Path.Combine(Path.GetTempPath(), "xg-freespace-test-" + Guid.NewGuid().ToString("N"));
			string temp = Path.Combine(dir, "tmp") + Path.DirectorySeparatorChar;
			string ready = Path.Combine(dir, "dl") + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(temp);
			Directory.CreateDirectory(ready);
			_disks.Uninstall();
			_disks = new FakeDisks().Install(temp, ready);
			_disks.Disk[ready] = "downloads";
			_disks.Free[ready] = 50 * FakeDisks.MB;
			var finished = new List<EventArgs<File, Packet[], string, bool>>();
			EventHandler<EventArgs<File, Packet[], string, bool>> onFinished = (s, e) => finished.Add(e);
			XG.Business.Helper.FileActions.OnFileFinished += onFinished;
			try
			{
				var server = new Server { Name = "irc.test" };
				var channel = new Channel { Name = "#test" };
				server.AddChannel(channel);
				var bot = new Bot { Name = "Bot" };
				channel.AddBot(bot);
				var packet = new Packet { Id = 1, Name = "Some.Show.S01E03.mkv", Size = 10, Enabled = true };
				bot.AddPacket(packet);
				XG.Business.Helper.FileActions.Servers.Add(server);

				var file = new File("Some.Show.S01E03.mkv", 10) { CurrentSize = 10 };
				System.IO.File.WriteAllBytes(temp + file.TmpName, new byte[10]);
				XG.Business.Helper.FileActions.Files.Add(file);

				XG.Business.Helper.FileActions.FinishFile(file);
				Assert.AreEqual(0, finished.Count, "neither moved nor failed");
				Assert.IsTrue(System.IO.File.Exists(temp + file.TmpName), "kept in the Temporary Folder");
				Assert.IsFalse(packet.Enabled, "not asked for again meanwhile");
				Assert.IsTrue(XG.Business.Helper.FileActions.Files.All.Contains(file));
				Assert.IsFalse(_events.Any(e => e.Type == Notification.Types.FileFinishFailed));

				XG.Business.Helper.FileActions.RetryWaitingMoves();
				Assert.AreEqual(0, finished.Count);

				_disks.Free[ready] = 1000 * FakeDisks.MB;
				XG.Business.Helper.FileActions.RetryWaitingMoves();
				Assert.AreEqual(1, finished.Count);
				Assert.IsTrue(finished[0].Value4);
				Assert.AreEqual(ready + "Some.Show.S01E03.mkv", finished[0].Value3);
				CollectionAssert.AreEqual(new[] { packet }, finished[0].Value2, "the packets of the first try, for the SABnzbd job");
				Assert.IsTrue(System.IO.File.Exists(ready + "Some.Show.S01E03.mkv"));
				Assert.IsFalse(XG.Business.Helper.FileActions.Files.All.Contains(file));

				XG.Business.Helper.FileActions.RetryWaitingMoves();
				XG.Business.Helper.FileActions.FinishFile(file);
				Assert.AreEqual(1, finished.Count, "done once, also when finished again");
				Assert.IsFalse(_events.Any(e => e.Type == Notification.Types.FileFinishFailed));
			}
			finally
			{
				XG.Business.Helper.FileActions.OnFileFinished -= onFinished;
				Directory.Delete(dir, true);
			}
		}

		[Test]
		public void TheSystemsDisks()
		{
			var disks = new FreeSpace.SystemDisks();
			string temp = Path.GetTempPath();
			Assert.Greater(disks.AvailableBytes(temp), 0);
			Assert.IsNotNull(disks.DiskOf(temp));
			Assert.AreEqual(disks.DiskOf(temp), disks.DiskOf(Path.Combine(temp, "a", "b")), "a folder below is on the same disk");
			// FreeSpace.Available takes the error as unknown
			Assert.Catch<IOException>(() => disks.AvailableBytes("/no/such/folder/xg"));
		}

		[Test]
		public void AFileCompleteAtTheStartIsFinishedAtTheFirstCheckInItsCategoryFolder()
		{
			string dir = Path.Combine(Path.GetTempPath(), "xg-freespace-test-" + Guid.NewGuid().ToString("N"));
			string temp = Path.Combine(dir, "tmp") + Path.DirectorySeparatorChar;
			string ready = Path.Combine(dir, "dl") + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(temp);
			Directory.CreateDirectory(ready);
			_disks.Uninstall();
			_disks = new FakeDisks().Install(temp, ready);
			var finishing = new List<Packet[]>();
			EventHandler<EventArgs<File, Packet[]>> onFinishing = (s, e) => finishing.Add(e.Value2);
			XG.Business.Helper.FileActions.OnFileFinishing += onFinishing;
			try
			{
				var server = new Server { Name = "irc.test" };
				var channel = new Channel { Name = "#test" };
				server.AddChannel(channel);
				var bot = new Bot { Name = "Bot" };
				channel.AddBot(bot);
				// XG stopped before it finished the file: its packet is still enabled
				var packet = new Packet { Id = 1, Name = "Some.Show.S01E05.mkv", Size = 10 };
				bot.AddPacket(packet);
				packet.Enabled = true;
				XG.Business.Helper.FileActions.Servers.Add(server);
				var file = new File("Some.Show.S01E05.mkv", 10) { CurrentSize = 10 };
				System.IO.File.WriteAllBytes(temp + file.TmpName, new byte[10]);
				XG.Business.Helper.FileActions.Files.Add(file);

				// the start (App.TryToRecoverOpenFiles): nothing moved yet
				XG.Business.Helper.FileActions.FinishFileLater(file);
				Assert.IsTrue(System.IO.File.Exists(temp + file.TmpName));
				CollectionAssert.IsEmpty(finishing);

				// the SABnzbd API started and names the category folder; then the first check
				XG.Business.Helper.FileActions.ReadyFolderResolver = (f, p) => ready + "tv";
				XG.Business.Helper.FileActions.RetryWaitingMoves();
				Assert.IsTrue(System.IO.File.Exists(Path.Combine(ready, "tv", "Some.Show.S01E05.mkv")));
				CollectionAssert.AreEqual(new[] { new[] { packet } }, finishing, "finished as a download that just ended");
				Assert.IsFalse(packet.Enabled);
				Assert.IsFalse(XG.Business.Helper.FileActions.Files.All.Contains(file));
			}
			finally
			{
				XG.Business.Helper.FileActions.OnFileFinishing -= onFinishing;
				XG.Business.Helper.FileActions.ReadyFolderResolver = null;
				Directory.Delete(dir, true);
			}
		}

		[Test]
		public void AWaitingFileThatIsRemovedFailsItsJob()
		{
			var channel = new Channel { Name = "#test" };
			var bot = new Bot { Name = "Bot" };
			channel.AddBot(bot);
			var packet = new Packet { Id = 1, Name = "Gone.mkv", Size = 10 };
			bot.AddPacket(packet);
			packet.Enabled = true;
			var server = new Server { Name = "irc.test" };
			server.AddChannel(channel);
			XG.Business.Helper.FileActions.Servers.Add(server);
			_disks.Disk[_disks.Ready] = "downloads";
			_disks.Free[_disks.Ready] = 0;
			var file = new File("Gone.mkv", 10) { CurrentSize = 10 };
			XG.Business.Helper.FileActions.Files.Add(file);
			XG.Business.Helper.FileActions.FinishFile(file);
			XG.Business.Helper.FileActions.Files.Remove(file);

			_disks.Free[_disks.Ready] = 1000 * FakeDisks.MB;
			var finished = new List<EventArgs<File, Packet[], string, bool>>();
			EventHandler<EventArgs<File, Packet[], string, bool>> onFinished = (s, e) => finished.Add(e);
			XG.Business.Helper.FileActions.OnFileFinished += onFinished;
			try
			{
				XG.Business.Helper.FileActions.RetryWaitingMoves();
				// not moved, with its packets: the SABnzbd job fails instead of Moving forever
				Assert.AreEqual(1, finished.Count);
				Assert.IsFalse(finished[0].Value4);
				Assert.AreEqual("", finished[0].Value3);
				CollectionAssert.AreEqual(new[] { packet }, finished[0].Value2);
				Assert.AreEqual(0L, XG.Business.Helper.FileActions.WaitingMoveBytes(), "forgotten");
				XG.Business.Helper.FileActions.RetryWaitingMoves();
				Assert.AreEqual(1, finished.Count, "once");
			}
			finally
			{
				XG.Business.Helper.FileActions.OnFileFinished -= onFinished;
			}
		}
	}
}
