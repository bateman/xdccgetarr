//
//  Backups.cs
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
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using log4net;
using XG.DB;

namespace XG.Business.Helper
{
	/// <summary>as Sonarr's BackupType, without Update (XG has no updater): the folder below the backup folder</summary>
	public enum BackupType
	{
		Scheduled,
		Manual
	}

	public sealed class BackupFile
	{
		public string Name { get; set; }
		public string Path { get; set; }
		public BackupType Type { get; set; }
		public long Size { get; set; }
		/// <summary>the file's last write, UTC</summary>
		public DateTime Time { get; set; }
	}

	/// <summary>what a restore at start did, to be logged once the log is set up</summary>
	public sealed class RestoreResult
	{
		public IList<string> Lines { get; } = new List<string>();

		/// <summary>
		/// a file could not be moved back after a failure: XG must not start, it would make an
		/// empty store in place of the one it had
		/// </summary>
		public bool Fatal { get; set; }
	}

	/// <summary>a backup that can not be made or restored; the message says why, for the page</summary>
	public sealed class BackupException : Exception
	{
		public BackupException(string aMessage) : base(aMessage) {}
	}

	/// <summary>
	/// System → Backup, as Sonarr's BackupService: a zip of xgobjects.sqlite (SQLite's online backup
	/// of the open store), xg.config, arr-jobs.json and an INFO file, named xg_{yyyy.MM.dd_HHmm}.zip
	/// (Sonarr: sonarr_backup_v{version}_{yyyy.MM.dd_HH.mm.ss}.zip), in the backup folder's manual/ or
	/// scheduled/. The version is only in INFO; the names of older XGs,
	/// xg_backup_v{version}_{yyyy.MM.dd_HH.mm.ss}.zip, are still backups.
	/// A restore checks a zip and leaves its files as *.restore beside the real ones; XG puts them in
	/// place at its next start (ApplyPendingRestore), before it reads any of them.
	/// </summary>
	public sealed class Backups
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(Backups));

		public const string ConfigFile = "xg.config";
		public const string DatabaseFile = Storage.SqliteFile;
		public const string JobsFile = "arr-jobs.json";
		public const string InfoFile = "INFO";
		public const string RestoreSuffix = ".restore";
		public const string PreRestoreSuffix = ".pre-restore";

		/// <summary>the largest zip a restore takes from an upload</summary>
		public const long MaxUploadBytes = 500L * 1024 * 1024;

		/// <summary>the most a restore unpacks, all files together</summary>
		public const long MaxUnpackedBytes = 2L * 1024 * 1024 * 1024;

		/// <summary>the files a backup holds, in the order a restore puts them in place, and how large each may be</summary>
		static readonly Dictionary<string, long> Entries = new Dictionary<string, long>(StringComparer.Ordinal)
		{
			{ DatabaseFile, MaxUnpackedBytes },
			{ ConfigFile, 4 * 1024 * 1024 },
			{ JobsFile, 256 * 1024 * 1024 },
			{ InfoFile, 4 * 1024 }
		};

		/// <summary>
		/// a backup's name, the only check before a name becomes a path: xg_{yyyy.MM.dd_HHmm}.zip with
		/// XG's _(n) for a second one in the same minute, or an older XG's
		/// xg_backup_v{version}_{yyyy.MM.dd_HH.mm.ss}.zip with its _n; nothing else in the folder
		/// </summary>
		public static readonly Regex FileName = new Regex(
			@"^xg_([0-9]{4}\.[0-9]{2}\.[0-9]{2}_[0-9]{4}(_\([0-9]+\))?|backup_v[0-9.]+_[0-9]{4}\.[0-9]{2}\.[0-9]{2}_[0-9]{2}\.[0-9]{2}\.[0-9]{2}(_[0-9]+)?)\.zip\z",
			RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		readonly string _appData;
		readonly Func<string> _folderSetting;
		readonly string _version;
		readonly SqliteStore _store;
		readonly Action _saveSettings;
		readonly object _lock = new object();

		/// <param name="aAppData">XG's folder, ending with a separator: xg.config, the store, arr-jobs.json</param>
		/// <param name="aFolderSetting">the Backup Folder setting: absolute, or relative to aAppData</param>
		/// <param name="aSaveSettings">writes xg.config as XG has it now, before it is copied</param>
		public Backups(string aAppData, Func<string> aFolderSetting, string aVersion, SqliteStore aStore, Action aSaveSettings)
		{
			_appData = aAppData;
			_folderSetting = aFolderSetting;
			_version = aVersion;
			_store = aStore;
			_saveSettings = aSaveSettings;
		}

		public string Folder
		{
			get
			{
				string folder = (_folderSetting() ?? "").Trim();
				if (folder.Length == 0)
				{
					folder = "Backups";
				}
				return System.IO.Path.IsPathRooted(folder) ? folder : System.IO.Path.Combine(_appData, folder);
			}
		}

		public string FolderOf(BackupType aType)
		{
			return System.IO.Path.Combine(Folder, aType.ToString().ToLowerInvariant());
		}

		#region BACKUP

		public BackupFile Create(BackupType aType)
		{
			lock (_lock)
			{
				string folder = FolderOf(aType);
				Directory.CreateDirectory(folder);
				var now = DateTime.Now;
				// a second backup in the same minute gets _(1), _(2), … as a finished download
				string path = FileSystem.FreeFileName(System.IO.Path.Combine(folder, "xg_" + now.ToString("yyyy.MM.dd_HHmm", CultureInfo.InvariantCulture) + ".zip"));
				string name = System.IO.Path.GetFileName(path);
				string database = System.IO.Path.Combine(folder, "." + name + ".sqlite");
				string temporary = path + ".tmp";
				try
				{
					_saveSettings();
					_store.BackupTo(database);
					long size = new FileInfo(database).Length;
					if (size > MaxUnpackedBytes)
					{
						Log.Warn("Create() the store has " + size + " bytes, more than a restore takes (" + MaxUnpackedBytes + "): this backup can not be restored by XG");
					}
					using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
					{
						zip.CreateEntryFromFile(database, DatabaseFile, CompressionLevel.Optimal);
						AddFile(zip, System.IO.Path.Combine(_appData, ConfigFile), ConfigFile);
						AddFile(zip, System.IO.Path.Combine(_appData, JobsFile), JobsFile);
						var info = zip.CreateEntry(InfoFile);
						using (var writer = new StreamWriter(info.Open(), new UTF8Encoding(false)))
						{
							writer.Write("v" + _version + "\n" + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\n");
						}
					}
					File.Move(temporary, path);
				}
				finally
				{
					Delete(database);
					Delete(temporary);
				}
				var file = ToFile(new FileInfo(path), aType);
				Log.Info("Create() " + aType.ToString().ToLowerInvariant() + " backup " + name + ", " + file.Size + " bytes");
				return file;
			}
		}

		// a file XG writes while it runs is read as it is now; one that is not there is left out
		static void AddFile(ZipArchive aZip, string aPath, string aName)
		{
			if (!File.Exists(aPath))
			{
				return;
			}
			using (var source = new FileStream(aPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
			using (var target = aZip.CreateEntry(aName, CompressionLevel.Optimal).Open())
			{
				source.CopyTo(target);
			}
		}

		static void Delete(string aPath)
		{
			try
			{
				if (File.Exists(aPath))
				{
					File.Delete(aPath);
				}
			}
			catch (IOException ex)
			{
				Log.Warn("Delete() " + aPath + ": " + ex.Message);
			}
		}

		/// <summary>the backups of every type, newest first</summary>
		public IList<BackupFile> List()
		{
			var files = new List<BackupFile>();
			foreach (BackupType type in Enum.GetValues(typeof(BackupType)))
			{
				var folder = new DirectoryInfo(FolderOf(type));
				if (folder.Exists)
				{
					files.AddRange(folder.GetFiles("*.zip").Where(f => FileName.IsMatch(f.Name)).Select(f => ToFile(f, type)));
				}
			}
			return files.OrderByDescending(f => f.Time).ToList();
		}

		static BackupFile ToFile(FileInfo aFile, BackupType aType)
		{
			return new BackupFile { Name = aFile.Name, Path = aFile.FullName, Type = aType, Size = aFile.Length, Time = aFile.LastWriteTimeUtc };
		}

		/// <summary>a backup by its type and name; null for one that is not there or no backup's name</summary>
		public BackupFile Find(BackupType aType, string aName)
		{
			if (aName == null || !FileName.IsMatch(aName))
			{
				return null;
			}
			var file = new FileInfo(System.IO.Path.Combine(FolderOf(aType), aName));
			return file.Exists ? ToFile(file, aType) : null;
		}

		public void Remove(BackupFile aFile)
		{
			lock (_lock)
			{
				File.Delete(aFile.Path);
				Log.Info("Remove() backup " + aFile.Name);
			}
		}

		/// <summary>
		/// As Sonarr's scheduled backups: due aInterval after the newest scheduled one, which is
		/// kept as the file's time, so a restart does not start the interval again; with none yet,
		/// at once.
		/// </summary>
		public bool IsDue(DateTime aNowUtc, TimeSpan aInterval)
		{
			var newest = List().Where(f => f.Type == BackupType.Scheduled).Select(f => (DateTime?) f.Time).FirstOrDefault();
			return newest == null || aNowUtc - newest.Value >= aInterval;
		}

		/// <summary>
		/// Deletes the scheduled backups older than aDays, as Sonarr before each scheduled backup;
		/// the manual ones stay.
		/// </summary>
		public int CleanupOld(int aDays, DateTime aNowUtc)
		{
			int deleted = 0;
			foreach (var file in List().Where(f => f.Type == BackupType.Scheduled && f.Time.AddDays(aDays) < aNowUtc))
			{
				Remove(file);
				deleted++;
			}
			return deleted;
		}

		#endregion

		#region RESTORE

		/// <summary>
		/// Checks aZip (a backup of the list or an upload: untrusted) and leaves its files as
		/// *.restore beside the real ones, for the next start. Throws a BackupException saying what
		/// is wrong; then nothing is left behind.
		/// </summary>
		public void PrepareRestore(string aZip)
		{
			lock (_lock)
			{
				string folder = System.IO.Path.Combine(Folder, ".restore-" + Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(folder);
				try
				{
					var files = Extract(aZip, folder);
					Validate(files);
					// a restore is all of one zip: what an earlier one left goes first
					try
					{
						DeletePending(_appData);
					}
					catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
					{
						throw new BackupException("What an earlier restore left can not be deleted: " + ex.Message);
					}
					var staged = new List<string>();
					try
					{
						foreach (var file in files)
						{
							string target = System.IO.Path.Combine(_appData, file.Key + RestoreSuffix);
							File.Move(file.Value, target);
							staged.Add(target);
						}
					}
					catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
					{
						staged.ForEach(Delete);
						throw new BackupException("The files of the backup can not be put beside XG's: " + ex.Message);
					}
					Log.Info("PrepareRestore() " + System.IO.Path.GetFileName(aZip) + ": " + string.Join(", ", files.Keys) + " are put in place at the next start");
				}
				finally
				{
					try
					{
						Directory.Delete(folder, true);
					}
					catch (IOException)
					{
					}
				}
			}
		}

		/// <summary>
		/// The known files of the zip, written to aFolder under their own names: never by the path of
		/// an entry (zip-slip), each no larger than it may be.
		/// </summary>
		static Dictionary<string, string> Extract(string aZip, string aFolder)
		{
			var files = new Dictionary<string, string>(StringComparer.Ordinal);
			long unpacked = 0;
			try
			{
				using (var zip = ZipFile.OpenRead(aZip))
				{
					foreach (var entry in zip.Entries)
					{
						long max;
						if (!Entries.TryGetValue(entry.FullName, out max))
						{
							throw new BackupException("It is no XG backup: it holds " + Clip(entry.FullName));
						}
						if (files.ContainsKey(entry.FullName))
						{
							throw new BackupException("It is no XG backup: it holds " + entry.FullName + " twice");
						}
						if (entry.Length > max)
						{
							throw new BackupException(entry.FullName + " is too large");
						}
						string target = System.IO.Path.Combine(aFolder, entry.FullName);
						using (var source = entry.Open())
						using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
						{
							// the size the zip says can be a lie
							unpacked += Copy(source, output, Math.Min(max, MaxUnpackedBytes - unpacked), entry.FullName);
						}
						files.Add(entry.FullName, target);
					}
				}
			}
			catch (InvalidDataException ex)
			{
				throw new BackupException("It is no zip file: " + ex.Message);
			}
			if (!files.ContainsKey(DatabaseFile) && !files.ContainsKey(ConfigFile))
			{
				throw new BackupException("It is no XG backup: it holds neither " + DatabaseFile + " nor " + ConfigFile);
			}
			// INFO is only for people
			if (files.ContainsKey(InfoFile))
			{
				files.Remove(InfoFile);
			}
			return Entries.Keys.Where(files.ContainsKey).ToDictionary(n => n, n => files[n]);
		}

		static long Copy(Stream aSource, Stream aTarget, long aMax, string aName)
		{
			var buffer = new byte[81920];
			long total = 0;
			int read;
			while ((read = aSource.Read(buffer, 0, buffer.Length)) > 0)
			{
				total += read;
				if (total > aMax)
				{
					throw new BackupException(aName + " is too large");
				}
				aTarget.Write(buffer, 0, read);
			}
			return total;
		}

		static string Clip(string aName)
		{
			string name = new string((aName ?? "").Where(c => !char.IsControl(c)).ToArray());
			return name.Length > 80 ? name.Substring(0, 80) + "…" : name;
		}

		static void Validate(Dictionary<string, string> aFiles)
		{
			string path;
			if (aFiles.TryGetValue(DatabaseFile, out path))
			{
				string error = SqliteStore.Check(path);
				if (error != null)
				{
					throw new BackupException(DatabaseFile + ": " + error);
				}
			}
			if (aFiles.TryGetValue(ConfigFile, out path))
			{
				string error = CheckConfig(path);
				if (error != null)
				{
					throw new BackupException(ConfigFile + ": " + error);
				}
			}
			if (aFiles.TryGetValue(JobsFile, out path))
			{
				try
				{
					using (var stream = File.OpenRead(path))
					using (JsonDocument.Parse(stream))
					{
					}
				}
				catch (JsonException ex)
				{
					throw new BackupException(JobsFile + ": it is no JSON: " + ex.Message);
				}
			}
		}

		/// <summary>why aPath is no xg.config of XG, null when it is one</summary>
		public static string CheckConfig(string aPath)
		{
			try
			{
				var document = new XmlDocument { XmlResolver = null };
				using (var reader = XmlReader.Create(aPath, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
				{
					document.Load(reader);
				}
				if (document.DocumentElement == null || document.DocumentElement.Name != "configuration" ||
					document.SelectSingleNode("/configuration/userSettings/XG.Config.Properties.Settings") == null)
				{
					return "it is no settings file of XG";
				}
				return null;
			}
			catch (XmlException ex)
			{
				return "it is no XML: " + ex.Message;
			}
		}

		/// <summary>the *.restore files a restore left, deleted</summary>
		static void DeletePending(string aAppData)
		{
			foreach (string name in Entries.Keys)
			{
				string pending = System.IO.Path.Combine(aAppData, name + RestoreSuffix);
				if (File.Exists(pending))
				{
					File.Delete(pending);
				}
			}
		}

		const string Aside = ".restoring";

		// the files a restore replaces, for the names of a backup: the store with its WAL, which
		// would be applied to the new one
		static List<string> Replaced(string aAppData, IEnumerable<string> aNames)
		{
			var replaced = new List<string>();
			foreach (string name in aNames)
			{
				string path = System.IO.Path.Combine(aAppData, name);
				replaced.Add(path);
				if (name == DatabaseFile)
				{
					replaced.Add(path + "-wal");
					replaced.Add(path + "-shm");
				}
			}
			return replaced;
		}

		static string PreRestoreOf(string aPath)
		{
			foreach (string wal in new[] { "-wal", "-shm" })
			{
				if (aPath.EndsWith(wal, StringComparison.Ordinal))
				{
					return aPath.Substring(0, aPath.Length - wal.Length) + PreRestoreSuffix + wal;
				}
			}
			return aPath + PreRestoreSuffix;
		}

		// the file set aside becomes the *.pre-restore one, the older one goes
		static void Keep(string aPath, Action<string, string> aMove)
		{
			string kept = PreRestoreOf(aPath);
			if (File.Exists(kept))
			{
				File.Delete(kept);
			}
			aMove(aPath + Aside, kept);
		}

		/// <summary>
		/// What an apply left set aside (*.restoring: XG stopped in the middle, or keeping a file as
		/// *.pre-restore failed): without the real file it is the real one and goes back; beside it,
		/// it is the one replaced and becomes the *.pre-restore one. The store's WAL files follow the
		/// store: they go back only with it, else they are kept, never beside a store they do not
		/// belong to (SQLite would apply an old WAL to a restored store).
		/// </summary>
		static void Leftovers(string aAppData, Action<string, string> aMove, RestoreResult aResult)
		{
			foreach (string name in Entries.Keys)
			{
				string path = System.IO.Path.Combine(aAppData, name);
				bool putBack = !File.Exists(path) && File.Exists(path + Aside);
				if (!Leftover(path, putBack, aMove, aResult))
				{
					return;
				}
				if (name == DatabaseFile)
				{
					foreach (string wal in new[] { path + "-wal", path + "-shm" })
					{
						// beside the store it was set aside with, and only where nothing took its place
						if (!Leftover(wal, putBack && !File.Exists(wal), aMove, aResult))
						{
							return;
						}
					}
				}
			}
		}

		/// <returns>false when XG must not start</returns>
		static bool Leftover(string aPath, bool aPutBack, Action<string, string> aMove, RestoreResult aResult)
		{
			if (!File.Exists(aPath + Aside))
			{
				return true;
			}
			string name = System.IO.Path.GetFileName(aPath);
			try
			{
				if (aPutBack)
				{
					aMove(aPath + Aside, aPath);
					aResult.Lines.Add("put back " + name + ", which a restore had set aside");
				}
				else
				{
					Keep(aPath, aMove);
					aResult.Lines.Add("kept " + name + Aside + " of an earlier restore as " + System.IO.Path.GetFileName(PreRestoreOf(aPath)));
				}
				return true;
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				if (aPutBack)
				{
					aResult.Fatal = true;
					aResult.Lines.Add("can not put back " + name + " from " + name + Aside + ": " + ex.Message);
					return false;
				}
				// not needed where it is: the stale one goes
				try
				{
					File.Delete(aPath + Aside);
					aResult.Lines.Add("deleted " + name + Aside + " of an earlier restore: " + ex.Message);
					return true;
				}
				catch (Exception again) when (again is IOException || again is UnauthorizedAccessException)
				{
					// neither moved nor deleted: XG stops rather than guess what belongs where
					aResult.Fatal = true;
					aResult.Lines.Add("can not move or delete " + name + Aside + ": " + again.Message);
					return false;
				}
			}
		}

		/// <summary>
		/// The first step of a start: a pending restore put in place (by the XG that holds the lock
		/// only, aLocked), then the settings read and written (aSettings), in this order. When the
		/// restore is Fatal, aStop runs instead, which does not return in XG: nothing reads or writes
		/// the settings or the store then, or a default xg.config would take the real one's place.
		/// </summary>
		public static RestoreResult RestoreAtStart(string aAppData, bool aLocked, Action<RestoreResult> aStop, Action aSettings,
			Action<string, string> aMove = null)
		{
			var result = aLocked ? ApplyPendingRestore(aAppData, aMove) : new RestoreResult();
			if (result.Fatal)
			{
				aStop(result);
				return result;
			}
			aSettings();
			return result;
		}

		/// <summary>
		/// Puts the files a restore left as *.restore in place, before XG reads any of them, all or
		/// none: on any failure every file is moved back and XG starts on what it had. The files
		/// replaced are kept as *.pre-restore (the store's WAL files with it), the last restore's only.
		/// When a file can not be moved back, the result is Fatal: XG must not start.
		/// </summary>
		/// <param name="aMove">File.Move; the tests make it fail</param>
		public static RestoreResult ApplyPendingRestore(string aAppData, Action<string, string> aMove = null)
		{
			var move = aMove ?? ((aFrom, aTo) => File.Move(aFrom, aTo));
			var result = new RestoreResult();
			Leftovers(aAppData, move, result);
			if (result.Fatal)
			{
				return result;
			}
			var names = Entries.Keys.Where(n => File.Exists(System.IO.Path.Combine(aAppData, n + RestoreSuffix))).ToList();
			if (names.Count == 0)
			{
				return result;
			}
			var replaced = Replaced(aAppData, names);

			// every move done, to be undone in reverse on a failure
			var done = new List<KeyValuePair<string, string>>();
			Action<string, string> step = (aFrom, aTo) =>
			{
				move(aFrom, aTo);
				done.Add(new KeyValuePair<string, string>(aFrom, aTo));
			};
			try
			{
				foreach (string path in replaced.Where(File.Exists))
				{
					step(path, path + Aside);
				}
				foreach (string name in names)
				{
					string path = System.IO.Path.Combine(aAppData, name);
					step(path + RestoreSuffix, path);
				}
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				result.Lines.Add("can not restore the backup, XG starts on the files it had, the restore waits for the next start: " + ex.Message);
				// in reverse, up to the first move that fails: what is left set aside then is in a
				// state Leftovers sorts out at the next start, as after a crash at that point (going
				// on could put an old WAL back beside the restored store)
				for (int i = done.Count - 1; i >= 0; i--)
				{
					try
					{
						move(done[i].Value, done[i].Key);
					}
					catch (Exception undo) when (undo is IOException || undo is UnauthorizedAccessException)
					{
						result.Fatal = true;
						result.Lines.Add("can not move back " + System.IO.Path.GetFileName(done[i].Value) + " (" + undo.Message + "): the next start sorts out what is set aside");
						break;
					}
				}
				return result;
			}

			foreach (string name in names)
			{
				result.Lines.Add("restored " + name + " from a backup, the one it replaced is " + name + PreRestoreSuffix);
			}
			// all in place: the files set aside become the *.pre-restore ones; one that fails stays
			// set aside and is kept at the next start (Leftovers)
			foreach (string path in replaced.Where(p => File.Exists(p + Aside)))
			{
				try
				{
					Keep(path, move);
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					result.Lines.Add("can not keep " + System.IO.Path.GetFileName(path + Aside) + " as " + System.IO.Path.GetFileName(PreRestoreOf(path)) + ": " + ex.Message);
				}
			}
			return result;
		}

		#endregion
	}
}
