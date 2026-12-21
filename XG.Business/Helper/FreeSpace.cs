//
//  FreeSpace.cs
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
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using log4net;
using XG.Config.Properties;
using XG.Extensions;
using XG.Model.Domain;

namespace XG.Business.Helper
{
	/// <summary>
	/// Minimum Free Space (Settings › Downloads), Sonarr's setting: an offer is taken only if it fits,
	/// one that does not holds its packet until there is space for it; and while a disk XG downloads
	/// to has less than the minimum free, XG asks no bot for a packet and starts no download that does
	/// not fit; transfers already running finish. Checked every PollInterval (Job.FreeSpaceCheck):
	/// the Temporary Folder, and the Download Folder when it is on another disk.
	/// </summary>
	public static class FreeSpace
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		/// <summary>Sonarr's default and lowest value, in MB</summary>
		public const int DefaultMinimum = 100;

		public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

		const long MB = 1024 * 1024;

		/// <summary>
		/// What XG knows of its disks; tests give their own.
		/// </summary>
		public interface IDisks
		{
			/// <summary>the bytes XG may still write on the file system aFolder is on; null when it does not tell</summary>
			long? AvailableBytes(string aFolder);

			/// <summary>the size of the file system aFolder is on; null when it does not tell</summary>
			long? TotalBytes(string aFolder);

			/// <summary>names the file system aFolder is on: two folders on one get the same; null when unknown</summary>
			string DiskOf(string aFolder);
		}

		public static IDisks Disks { get; set; } = new SystemDisks();

		/// <summary>raised when the downloads go on again</summary>
		public static event EventHandler OnResumed = delegate {};

		/// <summary>raised when there is space for a held packet: it may be asked for again</summary>
		public static event EventHandler<EventArgs<Packet>> OnReleased = delegate {};

		// what an offer needs: the bytes still to come into the Temporary Folder, the whole file in the Download Folder
		sealed class Need
		{
			public long Bytes;
			public long Size;
			public DateTime Since;
		}

		// the packets whose offer did not fit; in memory only
		static readonly Dictionary<Packet, Need> Held = new Dictionary<Packet, Need>();

		// the offers taken whose transfer is not connected yet: two offers at once must not both take
		// the same free space. Cleared when the download ends, or after ReservationLifetime
		static readonly Dictionary<Packet, Need> Reserved = new Dictionary<Packet, Need>();
		static readonly TimeSpan ReservationLifetime = TimeSpan.FromMinutes(5);

		/// <summary>why a packet was disabled for an offer bigger than the disk, by packet: the SABnzbd job's fail message</summary>
		public static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, string> TooBig = new System.Collections.Concurrent.ConcurrentDictionary<Guid, string>();

		static readonly object Lock = new object();
		// the folders whose free space could not be read, logged once until it can again
		static readonly HashSet<string> Unknown = new HashSet<string>();
		static int _checking;

		/// <summary>whether the downloads are paused, as the last check found</summary>
		public static bool Paused { get; private set; }

		/// <summary>the folder that is too full, null while not paused</summary>
		public static string PausedFolder { get; private set; }

		/// <summary>the minimum in effect, in MB: never below Sonarr's lowest, also from an edited xg.config</summary>
		public static int Minimum
		{
			get { return Math.Max(DefaultMinimum, Settings.Default.MinimumFreeSpace); }
		}

		/// <summary>the health warning while paused, null otherwise</summary>
		public static string PausedMessage
		{
			get
			{
				string folder = PausedFolder;
				return folder != null ? "Downloads paused: less than " + Minimum + " MB free on " + folder : null;
			}
		}

		/// <summary>
		/// The Temporary Folder, and the Download Folder when it is on another disk: a move there copies.
		/// </summary>
		public static List<string> CheckedFolders()
		{
			var folders = new List<string> { Settings.Default.TempPath };
			if (!SameDisk(Settings.Default.ReadyPath, Settings.Default.TempPath))
			{
				folders.Add(Settings.Default.ReadyPath);
			}
			return folders;
		}

		/// <summary>whether both folders are on one file system; not when that is unknown</summary>
		public static bool SameDisk(string aOne, string aOther)
		{
			try
			{
				string one = Disks.DiskOf(aOne);
				return one != null && one == Disks.DiskOf(aOther);
			}
			catch (Exception ex)
			{
				Log.Debug("SameDisk(" + aOne + ", " + aOther + ")", ex);
				return false;
			}
		}

		/// <summary>
		/// The bytes free for XG on aFolder's disk; null when it can not be read (an error, or a share
		/// that tells no size), which is logged once and never pauses.
		/// </summary>
		public static long? Available(string aFolder)
		{
			long? free;
			string error = null;
			try
			{
				free = Disks.AvailableBytes(aFolder);
			}
			catch (Exception ex)
			{
				free = null;
				error = ex.Message;
			}
			lock (Lock)
			{
				if (free.HasValue)
				{
					Unknown.Remove(aFolder);
				}
				else if (Unknown.Add(aFolder))
				{
					Log.Warn("Available(" + aFolder + ") can not read the free space" + (error != null ? " (" + error + ")" : "") + ", the downloads are not paused for it");
				}
			}
			return free;
		}

		/// <summary>whether the packet waits for space for its offer: it is not asked for meanwhile</summary>
		public static bool IsHeld(Packet aPacket)
		{
			lock (Held)
			{
				return aPacket != null && Held.ContainsKey(aPacket);
			}
		}

		/// <summary>
		/// Holds a packet whose offer did not fit (aBytes still to come, of a file of aSize), until a check
		/// finds space for it.
		/// </summary>
		/// <returns>whether it was not held yet</returns>
		public static bool Hold(Packet aPacket, long aBytes, long aSize)
		{
			lock (Held)
			{
				Need held;
				bool added = !Held.TryGetValue(aPacket, out held);
				Held[aPacket] = new Need { Bytes = aBytes, Size = aSize, Since = added ? DateTime.Now : held.Since };
				return added;
			}
		}

		/// <summary>its offer fits now (a bot may send it again unasked): not held any more</summary>
		public static void Unhold(Packet aPacket)
		{
			lock (Held)
			{
				Held.Remove(aPacket);
			}
		}

		/// <summary>
		/// An offer taken: what it needs counts as running until its download ends (Unreserve).
		/// </summary>
		public static void Reserve(Packet aPacket, long aBytes, long aSize)
		{
			lock (Reserved)
			{
				Reserved[aPacket] = new Need { Bytes = aBytes, Size = aSize, Since = DateTime.Now };
			}
		}

		public static void Unreserve(Packet aPacket)
		{
			lock (Reserved)
			{
				Reserved.Remove(aPacket);
			}
		}

		/// <summary>
		/// Forgets the held packets and the reservations: the IRC plugin stops, no offer is pending.
		/// </summary>
		public static void Forget()
		{
			lock (Held)
			{
				Held.Clear();
			}
			lock (Reserved)
			{
				Reserved.Clear();
			}
		}

		// a packet removed from its bot, or a bot from its channel, keeps its Parent
		static bool IsGone(Packet aPacket)
		{
			var bot = aPacket.Parent;
			var channel = bot != null ? bot.Parent : null;
			// looked up, not copied: a bot may have tens of thousands of packets
			return !aPacket.Enabled || bot == null || bot.Packet(aPacket.Id) != aPacket || channel == null || channel.Bot(bot.Name) != bot;
		}

		static void ForgetReservations()
		{
			DateTime old = DateTime.Now - ReservationLifetime;
			lock (Reserved)
			{
				foreach (var packet in Reserved.Where(r => r.Value.Since < old || IsGone(r.Key)).Select(r => r.Key).ToList())
				{
					Reserved.Remove(packet);
				}
			}
		}

		// gone packets are forgotten; of those that fit now, the one held longest is let go: one per
		// check, so its offer is reserved before the next one is weighed
		static void ReleaseHeld()
		{
			KeyValuePair<Packet, Need>[] held;
			lock (Held)
			{
				held = Held.OrderBy(h => h.Value.Since).ToArray();
			}
			foreach (var entry in held)
			{
				var packet = entry.Key;
				bool gone = IsGone(packet);
				if (!gone && OfferDoesNotFit(entry.Value.Bytes, entry.Value.Size) != null)
				{
					continue;
				}
				lock (Held)
				{
					Held.Remove(packet);
				}
				if (!gone)
				{
					Log.Info("ReleaseHeld() there is space for " + packet + " now, asking for it again");
					OnReleased(null, new EventArgs<Packet>(packet));
					return;
				}
			}
		}

		/// <summary>
		/// Pauses or resumes the downloads; raises the events of System › Events when it changes.
		/// A check that hangs (a share that is gone) is not started again until it returns.
		/// </summary>
		public static void Check()
		{
			if (Interlocked.Exchange(ref _checking, 1) == 1)
			{
				return;
			}
			try
			{
				long minimum = Minimum * MB;
				string low = null;
				long lowFree = 0;
				var known = new List<KeyValuePair<string, long>>();
				foreach (string folder in CheckedFolders())
				{
					long? free = Available(folder);
					if (!free.HasValue)
					{
						continue;
					}
					known.Add(new KeyValuePair<string, long>(folder, free.Value));
					if (low == null && free.Value < minimum)
					{
						low = folder;
						lowFree = free.Value;
					}
				}

				bool resumed = false;
				string reason = null;
				lock (Lock)
				{
					if (low != null && Paused)
					{
						// another folder is now the one too full: the warning names it, no new event
						PausedFolder = low;
					}
					else if (low != null)
					{
						reason = "Less than " + Minimum + " MB free on " + low + ": " + Megabytes(lowFree) + " MB free";
						Log.Warn("Check() downloads paused: " + reason + "; running transfers finish, offers are taken only if they fit");
						Paused = true;
						PausedFolder = low;
					}
					else if (low == null && Paused)
					{
						reason = known.Count > 0 ? string.Join(", ", known.Select(k => k.Key + ": " + Megabytes(k.Value) + " MB free")) : "the free space can not be read";
						Log.Info("Check() downloads resumed: " + reason);
						Paused = false;
						PausedFolder = null;
						resumed = true;
					}
				}
				if (reason != null)
				{
					FileActions.FireNotificationAdded(resumed ? Notification.Types.DownloadsResumed : Notification.Types.DownloadsPaused, null, reason);
				}
				if (resumed)
				{
					OnResumed(null, EventArgs.Empty);
				}
				ForgetReservations();
				ReleaseHeld();
			}
			finally
			{
				Interlocked.Exchange(ref _checking, 0);
			}
		}

		// a + b, at most long.MaxValue
		static long Add(long aOne, long aOther)
		{
			return aOne > long.MaxValue - aOther ? long.MaxValue : aOne + aOther;
		}

		/// <summary>
		/// What the downloads still need on aFolder besides an offer: in the Temporary Folder the bytes the
		/// running ones still get; on the Download Folder's own disk their whole files, and the finished
		/// files waiting to be moved there.
		/// </summary>
		static long Running(bool aDownloadDisk)
		{
			long running = 0;
			var files = FileActions.Files;
			if (files != null)
			{
				foreach (var file in files.All.Where(f => f.Connected))
				{
					running = Add(running, Math.Max(0, aDownloadDisk ? file.Size : file.MissingSize));
				}
			}
			lock (Reserved)
			{
				// once connected, its file counts
				foreach (var need in Reserved.Where(r => !r.Key.Connected).Select(r => r.Value))
				{
					running = Add(running, Math.Max(0, aDownloadDisk ? need.Size : need.Bytes));
				}
			}
			return aDownloadDisk ? Add(running, FileActions.WaitingMoveBytes()) : running;
		}

		/// <summary>
		/// Why an offer does not fit, null when it does: what it still has to send (aBytes), plus what the
		/// running downloads still need, plus the minimum, on each checked folder whose space is known; on
		/// the Download Folder's own disk its whole file (aSize) and theirs. Called on the IRC thread: one
		/// statvfs per folder, the same the 5 seconds' check does.
		/// </summary>
		public static string OfferDoesNotFit(long aBytes, long aSize, List<string> aFolders = null)
		{
			long minimum = Minimum * MB;
			var folders = aFolders ?? CheckedFolders();
			for (int i = 0; i < folders.Count; i++)
			{
				string folder = folders[i];
				bool downloadDisk = i > 0;
				long? free = Available(folder);
				if (!free.HasValue)
				{
					continue;
				}
				long needed = Math.Max(0, downloadDisk ? aSize : aBytes);
				long running = Running(downloadDisk);
				// subtracted, never added: a bot can name any size
				long room = free.Value - minimum;
				if (running > room || needed > room - running)
				{
					return "it needs " + Megabytes(needed) + " MB, the " + (downloadDisk ? "downloads going there " : "running downloads ") + Megabytes(running) + " MB more and " +
						Minimum + " MB stay free (Minimum Free Space), but " + folder + " has " + Megabytes(free.Value) + " MB free";
				}
			}
			return null;
		}

		/// <summary>
		/// Why an offer can never fit, null when it may: what it needs and the minimum are more than a
		/// checked folder's whole disk. Holding it would wait forever.
		/// </summary>
		public static string OfferNeverFits(long aBytes, long aSize, List<string> aFolders = null)
		{
			var folders = aFolders ?? CheckedFolders();
			for (int i = 0; i < folders.Count; i++)
			{
				long? total;
				try
				{
					total = Disks.TotalBytes(folders[i]);
				}
				catch (Exception)
				{
					total = null;
				}
				long needed = Math.Max(0, i > 0 ? aSize : aBytes);
				if (total.HasValue && needed > total.Value - Minimum * MB)
				{
					return "the file needs " + Megabytes(needed) + " MB, more than the whole disk of " + folders[i] + " (" + Megabytes(total.Value) + " MB) with " +
						Minimum + " MB kept free (Minimum Free Space)";
				}
			}
			return null;
		}

		/// <summary>
		/// Why a finished file of aSize can not be moved into aReadyFolder yet, null when it can: only for
		/// a folder on another disk than the Temporary Folder, which a move copies to.
		/// </summary>
		public static string MoveDoesNotFit(string aReadyFolder, long aSize)
		{
			if (SameDisk(aReadyFolder, Settings.Default.TempPath))
			{
				return null;
			}
			long? free = Available(aReadyFolder);
			if (!free.HasValue || Math.Max(0, aSize) <= free.Value - Minimum * MB)
			{
				return null;
			}
			return aReadyFolder + " has " + Megabytes(free.Value) + " MB free, the file needs " + Megabytes(aSize) + " MB and " + Minimum + " MB stay free (Minimum Free Space)";
		}

		static long Megabytes(long aBytes)
		{
			return aBytes / MB;
		}

		/// <summary>
		/// The disks as the system has them. On Linux .NET's DriveInfo of a path is statvfs of that path;
		/// the disk is the device of the deepest mount point above the folder in /proc/self/mountinfo,
		/// which bind mounts of one file system share (/config and /downloads of one share in Docker).
		/// Elsewhere the drive of the folder, the longest root of DriveInfo.GetDrives().
		/// </summary>
		public class SystemDisks : IDisks
		{
			const string MountInfo = "/proc/self/mountinfo";

			public long? AvailableBytes(string aFolder)
			{
				var drive = new DriveInfo(Path.GetFullPath(aFolder));
				// a share that does not tell its size answers 0 for both: unknown, not full
				return drive.TotalSize > 0 ? drive.AvailableFreeSpace : (long?)null;
			}

			public long? TotalBytes(string aFolder)
			{
				long total = new DriveInfo(Path.GetFullPath(aFolder)).TotalSize;
				return total > 0 ? total : (long?)null;
			}

			public string DiskOf(string aFolder)
			{
				// a symbolic link on the way (dl/ to another disk) leads to the disk it points to
				string path = RealPath(aFolder);
				if (System.IO.File.Exists(MountInfo))
				{
					return DiskIn(System.IO.File.ReadAllLines(MountInfo), path);
				}
				var root = DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName).Where(r => IsBelow(path, r)).OrderByDescending(r => r.Length).FirstOrDefault();
				return root != null ? root.ToUpperInvariant() : null;
			}

			/// <summary>
			/// The device of the deepest mount point above aPath in the lines of /proc/self/mountinfo, as
			/// "dev:major:minor"; of two mounts on one point the later, which covers the earlier. Null when none.
			/// </summary>
			public static string DiskIn(IEnumerable<string> aMountInfo, string aPath)
			{
				var mount = aMountInfo
					.Select((line, index) => new { Fields = line.Split(' '), Index = index })
					.Where(m => m.Fields.Length > 4)
					.Select(m => new { Device = m.Fields[2], Point = Unescape(m.Fields[4]), m.Index })
					.Where(m => IsBelow(aPath, m.Point))
					.OrderByDescending(m => m.Point.TrimEnd('/').Length).ThenByDescending(m => m.Index)
					.FirstOrDefault();
				return mount != null ? "dev:" + mount.Device : null;
			}

			// the path as the system walks it, each symbolic link followed; what does not exist is kept as text
			static string RealPath(string aFolder)
			{
				string full = Path.GetFullPath(aFolder);
				string root = Path.GetPathRoot(full) ?? "";
				string path = root;
				foreach (string part in full.Substring(root.Length).Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
				{
					path = Path.Combine(path, part);
					try
					{
						var target = new DirectoryInfo(path).ResolveLinkTarget(true);
						if (target != null)
						{
							path = Path.GetFullPath(target.FullName);
						}
					}
					catch (IOException)
					{
						// a loop of links, a name the system refuses: as written
					}
				}
				return path;
			}

			static bool IsBelow(string aPath, string aRoot)
			{
				string root = aRoot.TrimEnd('/', '\\');
				if (root.Length == 0)
				{
					return true;
				}
				// Windows' drives ignore the case, Linux's mount points do not
				var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
				return aPath.StartsWith(root, comparison) && (aPath.Length == root.Length || aPath[root.Length] == '/' || aPath[root.Length] == '\\');
			}

			// mountinfo writes a space, a tab, a line break and a backslash as \040, \011, \012 and \134
			static string Unescape(string aPoint)
			{
				return Regex.Replace(aPoint, @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());
			}
		}
	}
}
