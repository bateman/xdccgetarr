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

			/// <summary>names the file system aFolder is on: two folders on one get the same; null when unknown</summary>
			string DiskOf(string aFolder);
		}

		public static IDisks Disks { get; set; } = new SystemDisks();

		/// <summary>raised when the downloads go on again</summary>
		public static event EventHandler OnResumed = delegate {};

		/// <summary>raised when there is space for a held packet: it may be asked for again</summary>
		public static event EventHandler<EventArgs<Packet>> OnReleased = delegate {};

		// the packets whose offer did not fit, with the bytes it needs; in memory only
		static readonly Dictionary<Packet, long> Held = new Dictionary<Packet, long>();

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
		/// Holds a packet whose offer of aBytes did not fit, until a check finds space for it.
		/// </summary>
		/// <returns>whether it was not held yet</returns>
		public static bool Hold(Packet aPacket, long aBytes)
		{
			lock (Held)
			{
				bool added = !Held.ContainsKey(aPacket);
				Held[aPacket] = aBytes;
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

		// the held packets that fit now are let go; a disabled or removed one is forgotten
		static void ReleaseHeld()
		{
			KeyValuePair<Packet, long>[] held;
			lock (Held)
			{
				held = Held.ToArray();
			}
			foreach (var entry in held)
			{
				var packet = entry.Key;
				bool gone = !packet.Enabled || packet.Parent == null;
				if (!gone && OfferDoesNotFit(entry.Value) != null)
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
				ReleaseHeld();
			}
			finally
			{
				Interlocked.Exchange(ref _checking, 0);
			}
		}

		/// <summary>
		/// Why an offer of aBytes (still to download) does not fit, null when it does: it, what
		/// the running downloads still need and the minimum, on each checked folder whose space is known.
		/// </summary>
		public static string OfferDoesNotFit(long aBytes)
		{
			var files = FileActions.Files;
			long running = files != null ? files.All.Where(f => f.Connected).Sum(f => Math.Max(0, f.MissingSize)) : 0;
			long minimum = Minimum * MB;
			foreach (string folder in CheckedFolders())
			{
				long? free = Available(folder);
				if (free.HasValue && aBytes + running + minimum > free.Value)
				{
					return "it needs " + Megabytes(aBytes) + " MB, the running downloads " + Megabytes(running) + " MB more and " +
						Minimum + " MB stay free (Minimum Free Space), but " + folder + " has " + Megabytes(free.Value) + " MB free";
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
			if (!free.HasValue || aSize + Minimum * MB <= free.Value)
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

			public string DiskOf(string aFolder)
			{
				string path = Path.GetFullPath(aFolder);
				if (System.IO.File.Exists(MountInfo))
				{
					var mounts = from line in System.IO.File.ReadAllLines(MountInfo)
					             let fields = line.Split(' ')
					             where fields.Length > 4
					             select new { Device = fields[2], Point = Unescape(fields[4]) };
					var mount = mounts.Where(m => IsBelow(path, m.Point)).OrderByDescending(m => m.Point.Length).FirstOrDefault();
					return mount != null ? "dev:" + mount.Device : null;
				}
				var root = DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName).Where(r => IsBelow(path, r)).OrderByDescending(r => r.Length).FirstOrDefault();
				return root != null ? root.ToUpperInvariant() : null;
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
