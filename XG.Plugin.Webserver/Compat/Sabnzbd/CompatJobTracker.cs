//
//  CompatJobTracker.cs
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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using log4net;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.DB;
using XG.Model.Domain;

namespace XG.Plugin.Webserver.Compat.Sabnzbd
{
	/// <summary>
	/// A queue entry: the job plus the live state of its packet.
	/// </summary>
	public class CompatQueueItem
	{
		public CompatJob Job { get; set; }
		public string Status { get; set; }
		public Int64 TotalSize { get; set; }
		public Int64 RemainingSize { get; set; }
		public Int64 Speed { get; set; }
		public Int64 SecondsLeft { get; set; }
	}

	/// <summary>
	/// Error which is reported to the client as a SABnzbd error.
	/// </summary>
	public class SabnzbdException : Exception
	{
		public SabnzbdException(string aMessage) : base(aMessage) {}
	}

	/// <summary>
	/// Tracks the downloads submitted through the SABnzbd compatible api.
	/// It works on its own small job list and only looks up the packets of those jobs,
	/// so polling the queue or history never walks the whole packet tree.
	/// </summary>
	public class CompatJobTracker
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		// finished jobs which are never removed by a client are dropped eventually
		public const int MaxFinishedJobs = 1000;

		// XG asks a silent bot again and again, so without a limit the client would wait forever
		public static readonly TimeSpan DefaultSilentBotTimeout = TimeSpan.FromMinutes(15);

		/// <summary>
		/// How long a bot may stay silent after XG asked it for a packet before the job fails.
		/// </summary>
		public TimeSpan SilentBotTimeout { get; set; }

		/// <summary>
		/// How long a bot may stay silent, or keep the request in its queue, before a free bot with the
		/// same file is asked instead.
		/// </summary>
		public TimeSpan FreeBotTimeout
		{
			get { return TimeSpan.FromTicks(SilentBotTimeout.Ticks / 3); }
		}

		/// <summary>
		/// The packets of online bots that may have the file of a name, for a job whose bot is busy; null for none.
		/// </summary>
		public Func<string, IEnumerable<Packet>> PacketsLike { get; set; }

		// the packets jobs moved to, until a new job for them: a part from another bot may not fit theirs (RestartsFile)
		readonly HashSet<Guid> _movedTo = new HashSet<Guid>();
		DateTime _started = DateTime.MinValue;

		// when a bot was last seen sending us a file; its next packet is only asked for afterwards
		readonly Dictionary<Guid, DateTime> _botBusy = new Dictionary<Guid, DateTime>();
		// the last check that found a job's packet held for free space, by packet (FreeSpace.Hold)
		readonly Dictionary<Guid, DateTime> _packetHeld = new Dictionary<Guid, DateTime>();

		/// <summary>
		/// Where the downloads of each category go (Settings › Downloads), replaced as a whole when it changes.
		/// </summary>
		public CategoryFolders Folders
		{
			get { return _folders; }
			set { _folders = value ?? CategoryFolders.None; }
		}
		volatile CategoryFolders _folders = CategoryFolders.None;

		/// <summary>
		/// The categories whose file goes into a folder of its own (XG_JOB_FOLDER_CATEGORIES).
		/// </summary>
		public JobFolders JobFolders
		{
			get { return _jobFolders; }
			set { _jobFolders = value ?? JobFolders.None; }
		}
		volatile JobFolders _jobFolders = JobFolders.None;

		/// <summary>
		/// The folder of a category below the download folder, null if its downloads stay in the download
		/// folder: also when it would be XG's ui folder, so get_config's dir is where the files really go.
		/// </summary>
		public string CategoryFolderName(string aCategory)
		{
			return CategoryFolderName(aCategory, _readyPath());
		}

		// the guarded places already told in the log: the *Arr apps ask for the categories at every poll
		readonly HashSet<string> _warned = new HashSet<string>();

		string CategoryFolderName(string aCategory, string aReadyPath)
		{
			string folder = Folders.FolderOf(aCategory);
			if (folder == null)
			{
				return null;
			}
			// checked when it is used: the Download Folder or a link below it may have changed since it was
			// saved. Never where the UI's files are served without the login (a category named ui below a
			// download folder that is XG's install folder: a page or a script of XG's own address)
			string error = CategoryFolders.PlaceError(folder, aReadyPath);
			if (error != null)
			{
				bool first;
				lock (_warned)
				{
					first = _warned.Add(aCategory + "\n" + error);
				}
				if (first)
				{
					Log.Warn("CategoryFolderName(" + aCategory + ") the download folder instead: " + error);
				}
				return null;
			}
			return folder;
		}

		/// <summary>
		/// Where XG should put a finished file: the category folder of its job, or the job's own folder
		/// in it (JobFolders), null for the download folder.
		/// </summary>
		public string ReadyFolder(XG.Model.Domain.File aFile, Packet[] aPackets)
		{
			var guids = PacketGuids(aFile, aPackets);
			lock (_lock)
			{
				var job = _jobs.Where(j => j.State == CompatJobState.Active && guids.Contains(j.PacketGuid)).OrderByDescending(j => j.Finishing).FirstOrDefault()
					// a move that waited over a restart: the file no longer knows its packet
					?? _jobs.FirstOrDefault(j => j.State == CompatJobState.Active && j.Finishing && IsJobFile(j, aFile));
				if (job == null)
				{
					return null;
				}
				// right before the move: checked again there
				// the Download Folder read once: the folder returned is the one checked
				string readyPath = _readyPath();
				string folder = CategoryFolderName(job.Category, readyPath);
				string baseFolder = folder != null ? Path.Combine(readyPath, folder) : readyPath;
				if (!JobFolders.Includes(job.Category))
				{
					return folder != null ? baseFolder : null;
				}
				return JobFolderOf(job, aFile, baseFolder);
			}
		}

		// the folder of a job, made now so that a second job of the same title gets another one; the
		// same again for a move that waits for space
		string JobFolderOf(CompatJob aJob, XG.Model.Domain.File aFile, string aBaseFolder)
		{
			if (aJob.JobFolder != null && Directory.Exists(aJob.JobFolder) && SamePath(Path.GetDirectoryName(aJob.JobFolder), aBaseFolder))
			{
				return aJob.JobFolder;
			}
			string path = FreeFolderName(Path.Combine(aBaseFolder, JobFolderName(aJob.Title, aFile.Name)));
			if (V1.ConfigUpdate.InsideTheUi(path, System.Environment.CurrentDirectory))
			{
				WarnOnce("JobFolderOf() " + aJob.Id + " the folder of its category instead: " + path + " would be inside XG's ui folder, whose files are served to anyone");
				return aBaseFolder;
			}
			try
			{
				Directory.CreateDirectory(path);
				aJob.JobFolderRealPath = V1.ConfigUpdate.RealPath(Path.GetFullPath(path));
			}
			catch (Exception ex)
			{
				// a name the file system refuses: the file goes where it would without a job folder
				WarnOnce("JobFolderOf() " + aJob.Id + " the folder of its category instead: can not make " + path + ": " + ex.Message);
				aJob.JobFolderRealPath = null;
				return aBaseFolder;
			}
			aJob.JobFolder = path;
			Save();
			Log.Info("JobFolderOf() " + aJob.Id + " goes into " + path);
			return path;
		}

		void WarnOnce(string aMessage)
		{
			bool first;
			lock (_warned)
			{
				first = _warned.Add(aMessage);
			}
			if (first)
			{
				Log.Warn(aMessage);
			}
		}

		/// <summary>
		/// The name of a job's folder: its title without the extension of its file, or of an archive
		/// or a song the title names (a .zip that came as a .rar), as a file name of XG; at most 200 bytes, so that "_(n)"
		/// still fits in a name of 255.
		/// </summary>
		public static string JobFolderName(string aTitle, string aFileName)
		{
			string name = aTitle ?? "";
			string extension = Path.GetExtension(name);
			if (extension.Length > 1 && name.Length > extension.Length &&
			    (extension.Equals(Path.GetExtension(aFileName ?? ""), StringComparison.OrdinalIgnoreCase) || IsArchiveOrSong(name)))
			{
				name = name.Substring(0, name.Length - extension.Length);
			}
			name = XG.Model.Domain.Helper.RemoveBadCharsFromFileName(name);

			// format characters (right-to-left marks, zero-width spaces) would show another name, as in FolderError
			var invalid = OperatingSystem.IsWindows() ? Path.GetInvalidFileNameChars() : new char[0];
			var builder = new StringBuilder();
			int bytes = 0;
			foreach (var rune in name.EnumerateRunes())
			{
				var safe = Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format || (rune.IsBmp && invalid.Contains((char)rune.Value)) ? new Rune('_') : rune;
				if (bytes + safe.Utf8SequenceLength > MaxJobFolderBytes)
				{
					break;
				}
				builder.Append(safe.ToString());
				bytes += safe.Utf8SequenceLength;
			}
			name = builder.ToString();
			if (OperatingSystem.IsWindows())
			{
				// Windows drops trailing dots and spaces, and CON, NUL, COM1... name devices, also with an extension
				name = name.TrimEnd('.', ' ');
				if (WindowsDevice.IsMatch(name))
				{
					name = "_" + name;
				}
			}
			return name.Trim('.').Length == 0 ? "_" + name : name;
		}

		static bool IsArchiveOrSong(string aName)
		{
			string kind = Search.Packets.KindOf(aName);
			return kind == Search.Packets.KindArchive || kind == Search.Packets.KindAudio;
		}

		const int MaxJobFolderBytes = 200;

		static readonly System.Text.RegularExpressions.Regex WindowsDevice = new System.Text.RegularExpressions.Regex(
			@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

		// as FileSystem.FreeFileName, with the number at the end: a folder has no extension
		static string FreeFolderName(string aPath)
		{
			string path = aPath;
			for (int i = 1; Directory.Exists(path) || System.IO.File.Exists(path); i++)
			{
				path = aPath + "_(" + i + ")";
			}
			return path;
		}

		static bool SamePath(string aPath1, string aPath2, StringComparison aComparison = StringComparison.Ordinal)
		{
			return string.Equals(Path.GetFullPath(aPath1).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(aPath2).TrimEnd(Path.DirectorySeparatorChar), aComparison);
		}

		readonly object _lock = new object();
		readonly CompatJobStore _store;
		readonly Func<Guid, Packet> _packetLookup;
		readonly Func<string> _readyPath;
		List<CompatJob> _jobs = new List<CompatJob>();

		public CompatJobTracker(CompatJobStore aStore, Func<Guid, Packet> aPacketLookup, Func<string> aReadyPath)
		{
			_store = aStore;
			_packetLookup = aPacketLookup;
			_readyPath = aReadyPath;
			SilentBotTimeout = DefaultSilentBotTimeout;
		}

		#region LIFECYCLE

		/// <summary>
		/// Loads the persisted jobs and settles everything that happened while XG was not
		/// watching, like downloads which were finished during startup.
		/// </summary>
		public void Start()
		{
			lock (_lock)
			{
				_started = DateTime.UtcNow;
				_jobs = _store.Load();
				if (TellFinishedJobs)
				{
					foreach (var job in _jobs.Where(j => j.State != CompatJobState.Active).OrderBy(j => j.Finished))
					{
						TellEnded(job, _packetLookup(job.PacketGuid));
					}
				}
				foreach (var job in _jobs.Where(j => j.State == CompatJobState.Active))
				{
					Reconcile(job);
				}
				Save();
				Log.Info("Start() tracking " + _jobs.Count(j => j.State == CompatJobState.Active) + " active and " + _jobs.Count(j => j.State != CompatJobState.Active) + " finished compatibility jobs");
			}
		}

		void Reconcile(CompatJob aJob)
		{
			var packet = _packetLookup(aJob.PacketGuid);
			if (packet != null && packet.Enabled && !aJob.Finishing)
			{
				return;
			}

			string path = FindFinishedFile(aJob, packet);
			if (path != null)
			{
				Complete(aJob, path);
			}
			else if (aJob.Finishing && WaitsInTemp(aJob))
			{
				// Minimum Free Space: complete in the Temporary Folder, moved once there is space (FileFinished)
				Log.Info("Reconcile() " + aJob.Id + " waits for its file to be moved");
			}
			else if (packet == null)
			{
				Fail(aJob, "The XG packet no longer exists");
			}
			else
			{
				Fail(aJob, "The download stopped while XG was not running");
			}
		}

		// the job's file, complete, still among XG's files: its move waits for space
		static bool WaitsInTemp(CompatJob aJob)
		{
			var files = FileActions.Files;
			return files != null && files.All.Any(f => f.MissingSize <= 0 && IsJobFile(aJob, f));
		}

		// FileFinishing names the job's file; after a restart the file no longer knows its packet
		static bool IsJobFile(CompatJob aJob, XG.Model.Domain.File aFile)
		{
			return !string.IsNullOrEmpty(aJob.FileName) && aJob.Size == aFile.Size && aJob.FileName == XG.Model.Domain.Helper.RemoveBadCharsFromFileName(aFile.Name);
		}

		string FindFinishedFile(CompatJob aJob, Packet aPacket)
		{
			var names = new List<string>();
			if (!string.IsNullOrEmpty(aJob.FileName))
			{
				names.Add(aJob.FileName);
			}
			if (aPacket != null)
			{
				if (!string.IsNullOrEmpty(aPacket.RealName))
				{
					names.Add(XG.Model.Domain.Helper.RemoveBadCharsFromFileName(aPacket.RealName));
				}
				if (!string.IsNullOrEmpty(aPacket.Name))
				{
					names.Add(XG.Model.Domain.Helper.RemoveBadCharsFromFileName(aPacket.Name));
				}
			}

			// the category's folder, and the one named after it even if category folders were switched off since
			var folders = new List<string> { _readyPath() };
			string category = (aJob.Category ?? "").Trim();
			if (CategoryFolders.CategoryError(category) == null)
			{
				folders.Insert(0, Path.Combine(_readyPath(), category));
			}
			string mapped = CategoryFolderName(category);
			if (mapped != null)
			{
				folders.Insert(0, Path.Combine(_readyPath(), mapped));
			}
			// the job's own folder first (JobFolders), made right before the move
			if (aJob.JobFolder != null)
			{
				folders.Insert(0, aJob.JobFolder);
			}

			foreach (string folder in folders)
			{
				foreach (string name in names.Distinct())
				{
					if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
					{
						continue;
					}
					var info = new FileInfo(Path.Combine(folder, name));
					if (info.Exists && (aJob.Size <= 0 || info.Length == aJob.Size))
					{
						return info.FullName;
					}
				}
			}
			return null;
		}

		#endregion

		#region SABNZBD OPERATIONS

		/// <summary>
		/// Registers a job for a packet and starts the download with the normal XG machinery.
		/// A file that a job is already getting from another bot is not asked for twice: the same
		/// category gets that job's id, another one, which that job is not shown to, a job of its own
		/// that follows the same packet. The other bot's packet is kept for when the first one fails.
		/// </summary>
		/// <param name="aClient">the application adding the job, see CompatJob.ClientFromUserAgent; null if not known</param>
		public CompatJob Add(Nzb.SyntheticNzb aNzb, string aCategory, int aPriority, string aClient = null)
		{
			var packet = _packetLookup(aNzb.PacketGuid);
			if (packet == null)
			{
				throw new SabnzbdException("Unknown XG packet, it may have been removed from the bot");
			}

			// XDCC bots reuse pack numbers, so make sure the packet still offers the same file
			string title = Newznab.NewznabHandler.PacketTitle(packet);
			if (!string.IsNullOrEmpty(aNzb.Title) && !string.Equals(aNzb.Title, title, StringComparison.OrdinalIgnoreCase))
			{
				throw new SabnzbdException("The XG packet changed since it was found, it now offers '" + title + "'");
			}

			CompatJob job;
			lock (_lock)
			{
				string category = string.IsNullOrWhiteSpace(aCategory) ? "*" : aCategory.Trim();
				Int64 size = Newznab.NewznabHandler.PacketSize(packet);
				Guid[] others = null;
				bool keepsBot = packet.Enabled;
				job = _jobs.FirstOrDefault(j => j.State == CompatJobState.Active && j.PacketGuid == packet.Guid);
				if (job == null)
				{
					var same = _jobs.Where(j => j.State == CompatJobState.Active && IsSameFile(j, title, size)).ToList();
					var running = same.FirstOrDefault(j => string.Equals(j.Category, category, StringComparison.OrdinalIgnoreCase)) ?? same.FirstOrDefault();
					var runningPacket = running != null ? _packetLookup(running.PacketGuid) : null;
					if (runningPacket != null)
					{
						others = (running.OtherPackets ?? new Guid[0]).Union(new[] { packet.Guid }).ToArray();
						foreach (var other in same.Where(j => j.PacketGuid == running.PacketGuid))
						{
							other.OtherPackets = others;
						}
						Save();
						Log.Info("Add() packet " + packet.Guid + " is the file of " + running.Id + ", kept for when " + runningPacket.Parent + " fails");
						packet = runningPacket;
						job = string.Equals(running.Category, category, StringComparison.OrdinalIgnoreCase) ? running : null;
						keepsBot = running.KeepsBot;
					}
				}
				if (job != null)
				{
					Log.Info("Add() packet " + packet.Guid + " is already tracked by " + job.Id);
					// complete already, on its way to the download folder: nothing to ask for
					if (job.Finishing)
					{
						return job.Clone();
					}
				}
				else
				{
					job = new CompatJob
					{
						Id = CompatJob.CreateId(),
						PacketGuid = packet.Guid,
						OtherPackets = others,
						KeepsBot = keepsBot,
						Title = title,
						Category = category,
						Client = aClient,
						Priority = aPriority,
						Added = DateTime.UtcNow,
						State = CompatJobState.Active,
						Size = size
					};
					// episodes grabbed together: each from a bot of its own, if there is one
					string busy = packet.Enabled ? null : BusyWith(packet);
					var free = busy != null ? FreeBot(job) : null;
					if (free != null)
					{
						MoveTo(job, free, busy, false);
						packet = free;
					}
					_movedTo.Remove(packet.Guid);
					_jobs.Add(job);
					Save();
					Log.Info("Add() " + job.Id + " for packet " + packet.Guid + " '" + title + "' in category " + job.Category);
				}
				job = job.Clone();
			}

			// never toggle packets while holding the lock, the irc plugin reacts synchronously
			if (!packet.Enabled)
			{
				packet.Enabled = true;
				packet.Commit();
			}
			return job;
		}

		public List<CompatQueueItem> Queue(string aCategory)
		{
			lock (_lock)
			{
				return (from job in _jobs
				        where job.State == CompatJobState.Active && MatchesCategory(job, aCategory)
				        orderby job.Added
				        select CreateQueueItem(job)).ToList();
			}
		}

		CompatQueueItem CreateQueueItem(CompatJob aJob)
		{
			var item = new CompatQueueItem { Job = aJob.Clone(), TotalSize = aJob.Size, RemainingSize = aJob.Size, Status = "Queued" };

			if (aJob.Finishing)
			{
				item.Status = "Moving";
				item.RemainingSize = 0;
				return item;
			}

			var packet = _packetLookup(aJob.PacketGuid);
			if (packet == null)
			{
				return item;
			}

			var file = packet.File;
			if (file != null && file.Size > 0)
			{
				item.TotalSize = file.Size;
				item.RemainingSize = Math.Max(0, file.MissingSize);
				item.Speed = file.Speed;
				item.SecondsLeft = file.TimeMissing;
			}
			if (packet.Connected)
			{
				item.Status = "Downloading";
			}
			else if (FreeSpace.Paused || FreeSpace.IsHeld(packet))
			{
				// Minimum Free Space: not asked for until there is space
				item.Status = "Paused";
			}
			return item;
		}

		/// <summary>
		/// Copies of the jobs not finished yet, oldest first.
		/// </summary>
		public List<CompatJob> Active()
		{
			lock (_lock)
			{
				return (from job in _jobs
				        where job.State == CompatJobState.Active
				        orderby job.Added
				        select job.Clone()).ToList();
			}
		}

		public List<CompatJob> History(string aCategory)
		{
			lock (_lock)
			{
				return (from job in _jobs
				        where job.State != CompatJobState.Active && MatchesCategory(job, aCategory)
				        orderby job.Finished descending
				        select job.Clone()).ToList();
			}
		}

		public IEnumerable<string> Categories()
		{
			lock (_lock)
			{
				return _jobs.Select(j => j.Category).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
			}
		}

		/// <summary>
		/// Cancels active jobs. XG removes the partial file when a running transfer is
		/// stopped, so partial data can not be kept regardless of what the client asked for.
		/// </summary>
		public int RemoveFromQueue(IEnumerable<string> aIds)
		{
			var removed = new List<CompatJob>();
			var packetsToStop = new List<Guid>();
			lock (_lock)
			{
				foreach (string id in aIds)
				{
					var job = _jobs.FirstOrDefault(j => j.Id == id && j.State == CompatJobState.Active);
					if (job != null)
					{
						_jobs.Remove(job);
						removed.Add(job);
					}
				}
				if (removed.Count > 0)
				{
					Save();
				}
				foreach (var job in removed)
				{
					RemoveEmptyJobFolder(job);
					if (!job.Finishing && !_jobs.Any(j => j.State == CompatJobState.Active && j.PacketGuid == job.PacketGuid))
					{
						packetsToStop.Add(job.PacketGuid);
					}
					Log.Info("RemoveFromQueue() " + job.Id + " for packet " + job.PacketGuid);
				}
			}

			foreach (var guid in packetsToStop)
			{
				var packet = _packetLookup(guid);
				if (packet != null && packet.Enabled)
				{
					NoFailure(packet.Guid);
					packet.Enabled = false;
					packet.Commit();
				}
			}
			return removed.Count;
		}

		/// <summary>
		/// Removes finished jobs. The downloaded file is only deleted on explicit request,
		/// and only if it still is the very file this job produced inside the ready folder.
		/// </summary>
		public int RemoveFromHistory(IEnumerable<string> aIds, bool aDeleteFiles)
		{
			var removed = new List<CompatJob>();
			lock (_lock)
			{
				foreach (string id in aIds)
				{
					var job = _jobs.FirstOrDefault(j => j.Id == id && j.State != CompatJobState.Active);
					if (job != null)
					{
						_jobs.Remove(job);
						removed.Add(job);
					}
				}
				if (removed.Count > 0)
				{
					Save();
				}
			}

			foreach (var job in removed)
			{
				Log.Info("RemoveFromHistory() " + job.Id + (aDeleteFiles ? " with files" : ""));
				if (aDeleteFiles)
				{
					DeleteJobFile(job);
				}
			}
			return removed.Count;
		}

		void DeleteJobFile(CompatJob aJob)
		{
			if (aJob.State != CompatJobState.Completed || string.IsNullOrEmpty(aJob.StoragePath))
			{
				return;
			}
			try
			{
				string readyPath = Path.GetFullPath(_readyPath());
				if (!readyPath.EndsWith("" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
				{
					readyPath += Path.DirectorySeparatorChar;
				}
				if (aJob.JobFolder != null)
				{
					DeleteJobFolder(aJob, readyPath);
					return;
				}
				var info = new FileInfo(aJob.StoragePath);
				if (!info.FullName.StartsWith(readyPath, StringComparison.Ordinal))
				{
					Log.Warn("DeleteJobFile() " + aJob.Id + " refusing to delete a file outside of the ready folder");
					return;
				}
				if (info.Exists && (aJob.Size <= 0 || info.Length == aJob.Size))
				{
					info.Delete();
					Log.Info("DeleteJobFile() " + aJob.Id + " deleted " + info.FullName);
				}
			}
			catch (Exception ex)
			{
				Log.Error("DeleteJobFile() " + aJob.Id, ex);
			}
		}

		// the whole folder, with what Unpackerr unpacked into it, but only a folder XG made for the job
		void DeleteJobFolder(CompatJob aJob, string aReadyPath)
		{
			var info = new DirectoryInfo(aJob.JobFolder);
			if (!info.Exists)
			{
				return;
			}
			string folder = info.FullName.TrimEnd(Path.DirectorySeparatorChar);
			string refused = NotTheJobFolder(aJob, folder, aReadyPath);
			if (refused != null)
			{
				Log.Warn("DeleteJobFile() " + aJob.Id + " refusing to delete " + folder + ": " + refused);
				return;
			}
			info.Delete(true);
			Log.Info("DeleteJobFile() " + aJob.Id + " deleted the folder " + folder);
		}

		/// <summary>
		/// Why a folder is not one XG made for the job, null when it is: in the download folder or a
		/// category's, no category's folder at or below it, no link, and where it led when XG made it.
		/// What it accepts is compared exactly, what it refuses ignoring case: a refusal too many is safe.
		/// </summary>
		string NotTheJobFolder(CompatJob aJob, string aFolder, string aReadyPath)
		{
			if (!aFolder.StartsWith(aReadyPath, StringComparison.Ordinal))
			{
				return "outside of the download folder";
			}
			var categories = SabnzbdHandler.DefaultCategories.Concat(Folders.Folders.Select(f => f.Category)).Concat(Categories()).ToList();
			var current = categories.Select(c => CategoryFolderName(c)).Where(f => f != null).Select(f => Path.Combine(aReadyPath, f)).ToList();
			string parent = Path.GetDirectoryName(aFolder);
			if (!SamePath(parent, aReadyPath) && !current.Any(c => SamePath(parent, c)))
			{
				return "not in the download folder or a category's folder";
			}
			// the folders named after a category too, as FindFinishedFile looks there
			var named = categories.Where(c => CategoryFolders.CategoryError(c) == null).Select(c => Path.Combine(aReadyPath, c.Trim()));
			string below = aFolder + Path.DirectorySeparatorChar;
			if (current.Concat(named).Select(c => Path.GetFullPath(c).TrimEnd(Path.DirectorySeparatorChar)).Any(c =>
				c.Equals(aFolder, StringComparison.OrdinalIgnoreCase) || c.StartsWith(below, StringComparison.OrdinalIgnoreCase)))
			{
				return "a category's folder is at or below it";
			}
			if (string.IsNullOrEmpty(aJob.JobFolderRealPath))
			{
				return "a folder XG made before it stored where its folders really are";
			}
			if (!IsWhereXgMadeIt(aJob))
			{
				return "a symbolic link, or a folder on its way swapped for one since XG made it";
			}
			if (TouchesTheUi(aFolder))
			{
				return "XG's ui folder";
			}
			return null;
		}

		// the job's folder, no link, still where it led when XG made it
		static bool IsWhereXgMadeIt(CompatJob aJob)
		{
			try
			{
				string folder = Path.GetFullPath(aJob.JobFolder);
				return aJob.JobFolderRealPath != null && new DirectoryInfo(folder).LinkTarget == null &&
					string.Equals(V1.ConfigUpdate.RealPath(folder), aJob.JobFolderRealPath, StringComparison.Ordinal);
			}
			catch (Exception)
			{
				return false;
			}
		}

		static bool TouchesTheUi(string aFolder)
		{
			if (V1.ConfigUpdate.InsideTheUi(aFolder, System.Environment.CurrentDirectory))
			{
				return true;
			}
			try
			{
				string folder = V1.ConfigUpdate.RealPath(aFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
				string ui = V1.ConfigUpdate.RealPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Ui.UiHandler.Folder));
				return ui.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
			}
			catch (Exception)
			{
				return true;
			}
		}

		/// <summary>
		/// Restarts a failed job with the same id.
		/// </summary>
		public CompatJob Retry(string aId)
		{
			CompatJob job;
			Packet packet;
			lock (_lock)
			{
				job = _jobs.FirstOrDefault(j => j.Id == aId);
				if (job == null)
				{
					throw new SabnzbdException("Unknown job");
				}
				if (job.State != CompatJobState.Failed)
				{
					throw new SabnzbdException("Only failed jobs can be retried");
				}
				packet = _packetLookup(job.PacketGuid);
				if (packet == null)
				{
					throw new SabnzbdException("The XG packet no longer exists");
				}
				if (_jobs.Any(j => j != job && j.State == CompatJobState.Active && (j.PacketGuid == job.PacketGuid || IsSameFile(j, job.Title, job.Size))))
				{
					throw new SabnzbdException("The XG packet is already being downloaded by another job");
				}

				job.State = CompatJobState.Active;
				job.Finishing = false;
				job.FailMessage = null;
				job.LeftPackets = null;
				_movedTo.Remove(job.PacketGuid);
				job.Finished = null;
				job.Added = DateTime.UtcNow;
				Save();
				Log.Info("Retry() " + job.Id + " for packet " + job.PacketGuid);
				job = job.Clone();
			}

			if (!packet.Enabled)
			{
				packet.Enabled = true;
				packet.Commit();
			}
			return job;
		}

		#endregion

		#region XG EVENTS

		/// <summary>
		/// Fails the jobs whose bot did not answer at all since XG asked it for the packet,
		/// so the client can try another release. Bots which answered, e.g. with a queue
		/// position, are waited for as long as it takes. A job that moved to another bot
		/// (NextBot) is asked for here, once the first bot's transfer is closed.
		/// </summary>
		public int CheckSilentBots(DateTime aNowUtc)
		{
			// Minimum Free Space: XG asks no bot while paused, so the time does not count; it starts
			// again on resume, as after a busy bot
			bool paused = FreeSpace.Paused;
			var packetsToStop = new List<Packet>();
			var packetsToStart = new List<Packet>();
			lock (_lock)
			{
				foreach (var job in _jobs.Where(j => j.State == CompatJobState.Active && !j.Finishing).ToList())
				{
					var packet = _packetLookup(job.PacketGuid);
					var bot = packet != null ? packet.Parent : null;
					if (bot == null)
					{
						continue;
					}
					if (!packet.Enabled)
					{
						// the time its bot has to answer starts now
						_packetHeld[packet.Guid] = aNowUtc;
						packetsToStart.Add(packet);
						continue;
					}
					string busyWith = paused || packet.Connected || FreeSpace.IsHeld(packet) ? null : BusyWith(packet);
					if (busyWith != null && MoveToFreeBot(job, busyWith, false, aNowUtc, packetsToStart))
					{
						packetsToStop.Add(packet);
						continue;
					}
					if (paused || bot.Packets.Any(p => p.Connected))
					{
						_botBusy[bot.Guid] = aNowUtc;
						continue;
					}

					// held for free space: its own timer stops, as while paused
					if (FreeSpace.IsHeld(packet))
					{
						_packetHeld[packet.Guid] = aNowUtc;
						continue;
					}

					// after a restart XG asks anew
					DateTime since = job.Added > _started ? job.Added : _started;
					DateTime busy;
					if (_botBusy.TryGetValue(bot.Guid, out busy) && busy > since)
					{
						since = busy;
					}
					if (_packetHeld.TryGetValue(packet.Guid, out busy) && busy > since)
					{
						since = busy;
					}
					if (aNowUtc - since >= FreeBotTimeout)
					{
						string slow = "the bot " + (bot.State == Bot.States.Waiting ? "keeps the request in its queue" : "did not send the file") + " for " + Math.Round(FreeBotTimeout.TotalMinutes, 1) + " minutes";
						if (MoveToFreeBot(job, slow, true, aNowUtc, packetsToStart))
						{
							packetsToStop.Add(packet);
							continue;
						}
					}
					if (bot.LastMessageTime.ToUniversalTime() > since || aNowUtc - since < SilentBotTimeout)
					{
						continue;
					}

					string silent = "The bot " + bot.Name + " did not answer XG's requests for " + Math.Round(SilentBotTimeout.TotalMinutes, 1) + " minutes (it may be offline, overloaded or ignoring XG)";
					if (!NextBot(job, silent))
					{
						Fail(job, silent);
					}
					packetsToStop.Add(packet);
				}
				if (packetsToStop.Count > 0)
				{
					Save();
				}
			}

			// the jobs are failed or with another bot already, so this only stops XG from asking again
			foreach (var packet in packetsToStop)
			{
				NoFailure(packet.Guid);
				packet.Enabled = false;
				packet.Commit();
			}
			foreach (var packet in packetsToStart)
			{
				packet.Enabled = true;
				packet.Commit();
			}
			return packetsToStop.Count;
		}

		public void PacketEnabledChanged(Packet aPacket)
		{
			bool stopped;
			lock (_lock)
			{
				stopped = _noFailure.Remove(aPacket.Guid);
			}
			if (aPacket.Enabled)
			{
				return;
			}
			// Minimum Free Space: an offer bigger than XG's disk
			string tooBig;
			FreeSpace.TooBig.TryRemove(aPacket.Guid, out tooBig);
			var files = FileActions.Files;
			var inUse = files != null ? files.All.FirstOrDefault(f => f.Connected && f.PacketGuid != Guid.Empty && f.PacketGuid != aPacket.Guid && FileActions.IsFile(aPacket, f)) : null;
			lock (_lock)
			{
				bool changed = false;
				if (!stopped && !_jobs.Any(j => j.State == CompatJobState.Active && j.PacketGuid == aPacket.Guid))
				{
					TellManual(aPacket, inUse != null ? "The same file is already downloading from another bot" : StopMessage(aPacket, tooBig, aPacket.EnabledTime.ToUniversalTime()));
				}
				foreach (var job in _jobs.Where(j => j.State == CompatJobState.Active && !j.Finishing && j.PacketGuid == aPacket.Guid))
				{
					changed = true;
					// the file is coming from another bot already, started in XG's own pages: the job follows it
					if (inUse != null)
					{
						Log.Info("PacketEnabledChanged() " + job.Id + " follows packet " + inUse.PacketGuid + ", which is downloading the same file");
						job.PacketGuid = inUse.PacketGuid;
						job.KeepsBot = true;
						continue;
					}
					// the bot may have been asked later than the job was added (FreeBot, NextBot)
					DateTime asked = AskedFor(aPacket) ?? job.Added;
					string message = StopMessage(aPacket, tooBig, asked > job.Added ? asked : job.Added);
					// a file too big for the disk is as big on the next bot
					if (tooBig != null || !NextBot(job, message))
					{
						Fail(job, message, aPacket);
					}
				}
				if (changed)
				{
					Save();
				}
			}
		}

		public void PacketRemoved(Packet aPacket)
		{
			lock (_lock)
			{
				bool changed = false;
				if (aPacket.Enabled)
				{
					// told once, also when the IRC plugin disables it afterwards
					_noFailure.Add(aPacket.Guid);
					if (!_jobs.Any(j => j.State == CompatJobState.Active && j.PacketGuid == aPacket.Guid))
					{
						TellManual(aPacket, "The packet was removed from the bot");
					}
				}
				foreach (var job in _jobs.Where(j => j.State == CompatJobState.Active && !j.Finishing && j.PacketGuid == aPacket.Guid))
				{
					if (!NextBot(job, "The packet was removed from the bot"))
					{
						Fail(job, "The packet was removed from the bot", aPacket);
					}
					changed = true;
				}
				if (changed)
				{
					Save();
				}
			}
		}

		public void FileFinishing(XG.Model.Domain.File aFile, IEnumerable<Packet> aPackets)
		{
			var guids = PacketGuids(aFile, aPackets);
			lock (_lock)
			{
				bool changed = false;
				// disabled right after this: they are finished
				_noFailure.UnionWith(aPackets.Where(p => p != null && p.Enabled).Select(p => p.Guid));
				foreach (var job in _jobs.Where(j => j.State == CompatJobState.Active && guids.Contains(j.PacketGuid)))
				{
					job.Finishing = true;
					job.FileName = XG.Model.Domain.Helper.RemoveBadCharsFromFileName(aFile.Name);
					job.Size = aFile.Size;
					changed = true;
					Log.Info("FileFinishing() " + job.Id + " downloaded, moving " + aFile.Name);
				}
				if (changed)
				{
					Save();
				}
			}
		}

		public void FileFinished(XG.Model.Domain.File aFile, IEnumerable<Packet> aPackets, string aReadyPath, bool aSuccess)
		{
			const string notMoved = "XG could not move the finished file into its download folder";
			var guids = PacketGuids(aFile, aPackets);
			// the packet that sent the file; not known any more when XG was started again since
			var sender = _packetLookup(aFile.PacketGuid != Guid.Empty ? aFile.PacketGuid : aFile.PacketGuidOld) ?? aPackets.FirstOrDefault(p => p != null);
			lock (_lock)
			{
				bool changed = false;
				foreach (var job in _jobs.Where(j => j.State == CompatJobState.Active && j.Finishing && (guids.Contains(j.PacketGuid) || IsJobFile(j, aFile))))
				{
					if (aSuccess)
					{
						Complete(job, aReadyPath, sender);
					}
					else
					{
						Fail(job, notMoved, sender);
					}
					changed = true;
				}
				if (!changed)
				{
					TellEnded(new DownloadRecord
					{
						Name = aSuccess ? Path.GetFileName(aReadyPath) : aFile.Name,
						Manual = true,
						Size = aFile.Size,
						Started = sender != null ? AskedFor(sender) : null,
						Finished = DateTime.UtcNow,
						Completed = aSuccess,
						Message = aSuccess ? null : notMoved,
						Path = aSuccess ? aReadyPath : null
					}, sender);
				}
				if (changed)
				{
					Save();
				}
			}
		}

		static HashSet<Guid> PacketGuids(XG.Model.Domain.File aFile, IEnumerable<Packet> aPackets)
		{
			var guids = new HashSet<Guid>(aPackets.Where(p => p != null).Select(p => p.Guid));
			// the packet which actually delivered the file, even if its name did not match
			if (aFile.PacketGuid != Guid.Empty)
			{
				guids.Add(aFile.PacketGuid);
			}
			if (aFile.PacketGuidOld != Guid.Empty)
			{
				guids.Add(aFile.PacketGuidOld);
			}
			return guids;
		}

		#endregion

		#region HELPER

		// what XG notes as a bot's last message by itself (XdccClient, Parser.Types.Info.Packet)
		static readonly System.Text.RegularExpressions.Regex XgsOwnNote = new System.Text.RegularExpressions.Regex(
			"^(joined channel |parted channel |kicked from |banned from |quited$|initial creation$)");

		// the announced sizes are rounded ("350M"), and a bot's answer to a search has none
		static bool IsSameFile(CompatJob aJob, string aTitle, Int64 aSize)
		{
			return FileActions.IsSameName(aJob.Title, aTitle) &&
				(aJob.Size <= 0 || aSize <= 0 || Math.Abs(aJob.Size - aSize) <= Math.Max(aJob.Size, aSize) / 20);
		}

		/// <summary>
		/// Moves a job whose bot failed to the same file on another bot, one online first; false
		/// when there is none. The next CheckSilentBots asks for it.
		/// </summary>
		bool NextBot(CompatJob aJob, string aReason)
		{
			// a pack number may have another file by now
			var next = (aJob.OtherPackets ?? new Guid[0]).Where(g => g != aJob.PacketGuid).Select(_packetLookup)
				.Where(p => p != null && p.Parent != null && IsSameFile(aJob, Newznab.NewznabHandler.PacketTitle(p), Newznab.NewznabHandler.PacketSize(p)))
				.OrderByDescending(p => p.Parent.Connected).FirstOrDefault();
			if (next == null)
			{
				return false;
			}
			Log.Warn("NextBot() " + aJob.Id + " goes on with " + next.Parent + ": " + aReason);
			aJob.LeftPackets = With(aJob.LeftPackets, aJob.PacketGuid);
			aJob.PacketGuid = next.Guid;
			aJob.OtherPackets = aJob.OtherPackets.Where(g => g != next.Guid).ToArray();
			_movedTo.Add(next.Guid);
			return true;
		}

		static Guid[] With(Guid[] aGuids, Guid aGuid)
		{
			return (aGuids ?? new Guid[0]).Union(new[] { aGuid }).ToArray();
		}

		// why a packet has to wait for its bot, which sends one file at a time; null when it is its turn
		static string BusyWith(Packet aPacket)
		{
			var bot = aPacket.Parent;
			var other = bot == null ? null : bot.Packets.Where(p => p != aPacket && (p.Connected || (p.Enabled && !FreeSpace.IsHeld(p) && (!aPacket.Enabled || p.EnabledTime < aPacket.EnabledTime))))
				.OrderByDescending(p => p.Connected).FirstOrDefault();
			return other != null ? "the bot is busy with " + Newznab.NewznabHandler.PacketTitle(other) : null;
		}

		/// <summary>
		/// The same file on an online bot that has nothing to do for XG and is not known to be full;
		/// null for none, or when no download may start now.
		/// </summary>
		Packet FreeBot(CompatJob aJob)
		{
			var files = FileActions.Files;
			int max = Settings.Default.MaxDownloads;
			if (PacketsLike == null || aJob.KeepsBot || FreeSpace.Paused || (max > 0 && files != null && files.All.Count(f => f.Connected) >= max))
			{
				return null;
			}
			// also those whose packet is enabled only after the lock (Add, CheckSilentBots)
			var asked = new HashSet<Bot>(_jobs.Where(j => j.State == CompatJobState.Active).Select(j => _packetLookup(j.PacketGuid)).Where(p => p != null).Select(p => p.Parent));
			return PacketsLike(aJob.Title).FirstOrDefault(p => p.Guid != aJob.PacketGuid && !(aJob.LeftPackets ?? new Guid[0]).Contains(p.Guid)
				&& IsSameFile(aJob, Newznab.NewznabHandler.PacketTitle(p), Newznab.NewznabHandler.PacketSize(p))
				&& p.Parent != null && p.Parent.Connected && p.Parent.State == Bot.States.Idle && !asked.Contains(p.Parent)
				&& (p.Parent.InfoSlotTotal == 0 || p.Parent.InfoSlotCurrent > 0)
				&& !p.Parent.Packets.Any(other => other.Enabled || other.Connected));
		}

		// the first bot stays for when the free one fails; aAsked: it had its turn and is not chosen as free again
		void MoveTo(CompatJob aJob, Packet aPacket, string aReason, bool aAsked)
		{
			Log.Info("MoveTo() " + aJob.Id + " asks the free bot " + aPacket.Parent + " instead: " + aReason);
			aJob.OtherPackets = With(aJob.OtherPackets, aJob.PacketGuid).Where(g => g != aPacket.Guid).ToArray();
			if (aAsked)
			{
				aJob.LeftPackets = With(aJob.LeftPackets, aJob.PacketGuid);
			}
			aJob.PacketGuid = aPacket.Guid;
		}

		// moves a waiting job, with the jobs of other categories on the same packet, to a free bot
		bool MoveToFreeBot(CompatJob aJob, string aReason, bool aAsked, DateTime aNowUtc, List<Packet> aPacketsToStart)
		{
			var jobs = _jobs.Where(j => j.State == CompatJobState.Active && j.PacketGuid == aJob.PacketGuid).ToList();
			var free = jobs.Any(j => j.KeepsBot) ? null : FreeBot(aJob);
			if (free == null)
			{
				return false;
			}
			foreach (var job in jobs)
			{
				MoveTo(job, free, aReason, aAsked);
			}
			_movedTo.Add(free.Guid);
			// the time it has to answer starts now
			_packetHeld[free.Guid] = aNowUtc;
			aPacketsToStart.Add(free);
			return true;
		}

		/// <summary>
		/// Whether a job moved to this packet from another bot: the grab was told already.
		/// </summary>
		public bool IsMoved(Guid aPacketGuid)
		{
			lock (_lock)
			{
				return _movedTo.Contains(aPacketGuid) && _jobs.Any(j => j.State == CompatJobState.Active && j.PacketGuid == aPacketGuid);
			}
		}

		/// <summary>
		/// The part a first bot sent is not the start of this packet's file: true, once, when a job
		/// moved to it, so the file starts again; false when the packet has failed.
		/// </summary>
		public bool RestartsFile(Packet aPacket)
		{
			lock (_lock)
			{
				return _movedTo.Remove(aPacket.Guid) && _jobs.Any(j => j.State == CompatJobState.Active && j.PacketGuid == aPacket.Guid);
			}
		}

		/// <summary>
		/// The user stops a packet in XG's own pages: its jobs fail, no other bot is asked. One
		/// started there too is no failure.
		/// </summary>
		public void StoppedByUser(Guid aPacketGuid)
		{
			lock (_lock)
			{
				_noFailure.Add(aPacketGuid);
				foreach (var job in _jobs.Where(j => j.State == CompatJobState.Active && j.PacketGuid == aPacketGuid))
				{
					job.OtherPackets = null;
				}
			}
		}

		// packets about to be disabled that did not fail: finished, stopped by the user or an application,
		// or told already; until they are disabled, or enabled again
		readonly HashSet<Guid> _noFailure = new HashSet<Guid>();

		void NoFailure(Guid aPacketGuid)
		{
			lock (_lock)
			{
				_noFailure.Add(aPacketGuid);
			}
		}

		/// <summary>
		/// A download ended, finished or failed: a job's, or one started in XG's own pages (Activity › History).
		/// </summary>
		public event Action<DownloadRecord> OnDownloadEnded;

		/// <summary>Start() tells the jobs that ended before too: the history is new</summary>
		public bool TellFinishedJobs { get; set; }

		void TellEnded(DownloadRecord aDownload, Packet aPacket)
		{
			var bot = aPacket != null ? aPacket.Parent : null;
			var server = bot != null && bot.Parent != null ? bot.Parent.Parent : null;
			aDownload.Bot = bot != null ? bot.Name : null;
			aDownload.Network = server != null ? server.Name : null;
			var ended = OnDownloadEnded;
			if (ended != null)
			{
				ended(aDownload);
			}
		}

		void TellEnded(CompatJob aJob, Packet aPacket)
		{
			bool completed = aJob.State == CompatJobState.Completed;
			TellEnded(new DownloadRecord
			{
				NzoId = aJob.Id,
				Name = aJob.Title,
				Client = aJob.Client,
				Category = aJob.Category,
				Size = aJob.Size,
				Started = aJob.Added,
				Finished = aJob.Finished ?? DateTime.UtcNow,
				Completed = completed,
				Message = completed ? null : aJob.FailMessage,
				Path = completed ? aJob.StoragePath : null
			}, aPacket);
		}

		// a packet started in XG's own pages that failed
		void TellManual(Packet aPacket, string aMessage)
		{
			TellEnded(new DownloadRecord
			{
				Name = Newznab.NewznabHandler.PacketTitle(aPacket),
				Manual = true,
				Size = Newznab.NewznabHandler.PacketSize(aPacket),
				Started = AskedFor(aPacket),
				Finished = DateTime.UtcNow,
				Message = aMessage
			}, aPacket);
		}

		static DateTime? AskedFor(Packet aPacket)
		{
			return aPacket.EnabledTime.Year > 1 ? aPacket.EnabledTime.ToUniversalTime() : (DateTime?) null;
		}

		// why XG stopped a packet, with what its bot said since it was asked for
		static string StopMessage(Packet aPacket, string aTooBig, DateTime aAskedFor)
		{
			var bot = aPacket.Parent;
			string message = aTooBig ?? FailMessage(bot);
			if (bot != null && bot.LastMessageTime.ToUniversalTime() > aAskedFor && !string.IsNullOrWhiteSpace(bot.LastMessage) && !XgsOwnNote.IsMatch(bot.LastMessage))
			{
				message += ". Last bot message: " + bot.LastMessage;
			}
			return message;
		}

		static string FailMessage(Bot aBot)
		{
			// a passive offer just now
			if (aBot != null && aBot.PassiveDccTime > DateTime.Now.AddMinutes(-10))
			{
				if (!PassiveDcc.Enabled)
				{
					return "The bot only offers passive DCC transfers, which need ports forwarded to XG (Settings › Downloads › Passive DCC, or XG_PASSIVE_DCC_PORTS)";
				}
				if (aBot.HasNetworkProblems)
				{
					return "The bot did not connect to XG's passive DCC port (check that the passive DCC ports are forwarded to XG)";
				}
				if (!PassiveDcc.HasPublicAddress)
				{
					return "XG could not answer the bot's passive DCC offer, its public address is unknown (set the Public Address in Settings › Downloads, or XG_PASSIVE_DCC_IP)";
				}
			}
			return aBot != null && aBot.HasNetworkProblems
				? "XG could not open the file transfer from the bot (its DCC port refused the connection or sent no data)"
				: "XG stopped the download (bot unavailable, request denied or disabled in XG)";
		}

		/// <param name="aPacket">the packet that sent the file, null for the job's own</param>
		void Complete(CompatJob aJob, string aPath, Packet aPacket = null)
		{
			// the file went elsewhere (its folder could not be made), so that is the storage
			if (aJob.JobFolder != null && !SamePath(Path.GetDirectoryName(aPath), aJob.JobFolder))
			{
				aJob.JobFolder = null;
				aJob.JobFolderRealPath = null;
			}
			aJob.State = CompatJobState.Completed;
			aJob.Finishing = false;
			aJob.StoragePath = aPath;
			aJob.FileName = Path.GetFileName(aPath);
			aJob.Finished = DateTime.UtcNow;
			try
			{
				var info = new FileInfo(aPath);
				if (info.Exists)
				{
					aJob.Size = info.Length;
				}
			}
			catch (Exception) {}
			Log.Info("Complete() " + aJob.Id + " stored at " + aPath);
			TellEnded(aJob, aPacket ?? _packetLookup(aJob.PacketGuid));
		}

		// made for a file that did not arrive: the job failed or was deleted
		static void RemoveEmptyJobFolder(CompatJob aJob)
		{
			try
			{
				if (aJob.JobFolder != null && Directory.Exists(aJob.JobFolder) && IsWhereXgMadeIt(aJob) && !Directory.EnumerateFileSystemEntries(aJob.JobFolder).Any())
				{
					Directory.Delete(aJob.JobFolder);
				}
			}
			catch (Exception ex)
			{
				Log.Warn("RemoveEmptyJobFolder() " + aJob.Id + ": " + ex.Message);
			}
			aJob.JobFolder = null;
			aJob.JobFolderRealPath = null;
		}

		/// <summary>a job failed, with why (Settings › Connect: On Failure)</summary>
		public event Action<CompatJob, string> OnJobFailed;

		void Fail(CompatJob aJob, string aMessage, Packet aPacket = null)
		{
			aJob.State = CompatJobState.Failed;
			aJob.Finishing = false;
			aJob.FailMessage = aMessage;
			RemoveEmptyJobFolder(aJob);
			aJob.Finished = DateTime.UtcNow;
			Log.Warn("Fail() " + aJob.Id + " for packet " + aJob.PacketGuid + ": " + aMessage);
			var failed = OnJobFailed;
			if (failed != null)
			{
				failed(aJob, aMessage);
			}
			TellEnded(aJob, aPacket ?? _packetLookup(aJob.PacketGuid));
		}

		static bool MatchesCategory(CompatJob aJob, string aCategory)
		{
			return string.IsNullOrWhiteSpace(aCategory) || aCategory == "*" || string.Equals(aJob.Category, aCategory, StringComparison.OrdinalIgnoreCase);
		}

		void Save()
		{
			var finished = _jobs.Where(j => j.State != CompatJobState.Active).OrderByDescending(j => j.Finished).ToList();
			if (finished.Count > MaxFinishedJobs)
			{
				foreach (var job in finished.Skip(MaxFinishedJobs))
				{
					_jobs.Remove(job);
				}
			}

			try
			{
				_store.Save(_jobs);
			}
			catch (Exception ex)
			{
				// the in memory state stays correct, the next change tries again
				Log.Error("Save() can not persist compatibility jobs to " + _store.Path, ex);
			}
		}

		#endregion
	}
}
