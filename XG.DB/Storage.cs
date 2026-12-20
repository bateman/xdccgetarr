//
//  Storage.cs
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
using System.Reflection;
using XG.Model.Domain;
using log4net;

namespace XG.DB
{
	/// <summary>
	/// Where XG keeps its objects, opened once at start: xgobjects.sqlite (SqliteStore), imported from
	/// xgobjects.db4o (XG 3.3) the first time. Holds the InstanceLock for as long as it is open.
	///
	/// XG_DB_IMPORT changes the first start:
	/// - dry-run: the import is done into a temporary file, checked, counted in the log and deleted
	///   (a failure is logged as an error); XG then runs on what it ran on before: xgobjects.sqlite
	///   if it is there, otherwise xgobjects.db4o, written as 3.3 wrote it.
	/// - force: imports xgobjects.db4o again over an existing xgobjects.sqlite, which is kept as
	///   xgobjects.sqlite.yyyyMMddTHHmmssZ. Skipped when that file was imported from this very
	///   xgobjects.db4o (same size and time): the variable, left set, would otherwise throw away
	///   everything changed since at every start.
	/// </summary>
	public sealed class Storage : IDisposable
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const string Db4oFile = "xgobjects.db4o";
		public const string SqliteFile = "xgobjects.sqlite";
		public const string LockFile = "xg.lock";
		public const string ImportVariable = "XG_DB_IMPORT";

		public Servers Servers { get; private set; }

		public Files Files { get; private set; }

		public Searches Searches { get; private set; }

		public ApiKeys ApiKeys { get; private set; }

		/// <summary>
		/// The SQLite store; null while XG_DB_IMPORT=dry-run keeps XG on xgobjects.db4o.
		/// </summary>
		public SqliteStore Store { get; private set; }

		InstanceLock _lock;
		Dao _dao;

		Storage() {}

		/// <summary>
		/// Opens the objects in aDirectory, importing xgobjects.db4o first if xgobjects.sqlite is not
		/// there yet. Anything that keeps XG from starting on its data is logged as FATAL and thrown as
		/// a StorageException: XG must stop rather than start empty.
		/// </summary>
		/// <param name="aDirectory">the data folder, ending with a separator</param>
		/// <param name="aXgVersion">the running XG's version, kept in the store</param>
		/// <param name="aImport">the value of XG_DB_IMPORT: null, dry-run or force</param>
		public static Storage Open(string aDirectory, string aXgVersion, string aImport)
		{
			var storage = new Storage();
			try
			{
				storage.OpenIn(aDirectory, aXgVersion, aImport);
				return storage;
			}
			catch (StorageException ex)
			{
				storage.Dispose();
				Log.Fatal("Open() " + ex.Message, ex.InnerException);
				throw;
			}
			catch (Exception ex)
			{
				storage.Dispose();
				var failure = new StorageException("XG can not open its data in " + aDirectory + " and stops: " + ex.Message, ex);
				Log.Fatal("Open() " + failure.Message, ex);
				throw failure;
			}
		}

		void OpenIn(string aDirectory, string aXgVersion, string aImport)
		{
			string db4o = aDirectory + Db4oFile;
			string sqlite = aDirectory + SqliteFile;
			string mode = string.IsNullOrWhiteSpace(aImport) ? "" : aImport.Trim().ToLowerInvariant();
			if (mode != "" && mode != "dry-run" && mode != "force")
			{
				throw new StorageException(ImportVariable + "=" + aImport + " is not known: use dry-run or force, or leave it unset");
			}

			Directory.CreateDirectory(aDirectory);
			_lock = InstanceLock.TryAcquire(aDirectory + LockFile);
			if (_lock == null)
			{
				throw new StorageException("another XG is running on " + aDirectory + " (it holds " + LockFile + "): two of them would write over each other's changes. Stop the other one first");
			}
			// what an import or a dry run cut short left, also next to a store that imports nothing more
			Db4oImport.TryDeleteTemp(sqlite + Db4oImport.TempSuffix);

			bool hasDb4o = System.IO.File.Exists(db4o);
			bool hasSqlite = System.IO.File.Exists(sqlite);

			if (mode == "force" && !hasDb4o)
			{
				throw new StorageException(ImportVariable + "=force, but there is no " + db4o + " to import");
			}
			if (mode == "dry-run")
			{
				if (hasDb4o)
				{
					// a dry run never keeps XG from starting: it runs on what it ran on before
					try
					{
						Report("dry run of the import, nothing kept", Db4oImport.DryRun(db4o, sqlite, aXgVersion));
					}
					catch (Exception ex)
					{
						Log.Error("Open() " + ImportVariable + "=dry-run: the import of " + Db4oFile + " fails: " + ex.Message +
							". Without " + ImportVariable + " XG would stop here, and " + Db4oFile + " would stay as it is", ex);
					}
					GC.Collect();
				}
				else
				{
					Log.Warn("Open() " + ImportVariable + "=dry-run, but there is no " + db4o + " to import");
				}
				if (hasDb4o && !hasSqlite)
				{
					Log.Warn("Open() " + ImportVariable + "=dry-run: XG runs on " + Db4oFile + " and writes it, as 3.3 did. Remove " + ImportVariable + " to switch to SQLite");
					_dao = new Dao(db4o, false);
					_dao.Open();
					Use(_dao.Servers, _dao.Files, _dao.Searches, _dao.ApiKeys);
					return;
				}
			}
			else if (hasDb4o && (!hasSqlite || (mode == "force" && !ImportedFrom(sqlite, db4o))))
			{
				var result = Run(() => Db4oImport.Import(db4o, sqlite, aXgVersion));
				// the objects db4o read are garbage now: free them before the store loads its own
				GC.Collect();
				Report("imported into " + SqliteFile, result);
				if (result.Backup != null)
				{
					Log.Warn("Open() " + ImportVariable + "=force: the " + SqliteFile + " it replaced is " + result.Backup + ". Remove " + ImportVariable);
				}
				Log.Info("Open() XG keeps its data in " + SqliteFile + " from now on and no longer writes " + Db4oFile + ": the previous image (3.3) still starts on it, without what changes from here");
			}
			else if (mode == "force")
			{
				Log.Warn("Open() " + ImportVariable + "=force: " + SqliteFile + " was imported from this " + Db4oFile + " already, nothing to do. Remove " + ImportVariable);
			}
			else if (hasDb4o)
			{
				WarnIfChanged(sqlite, db4o);
			}

			Store = new SqliteStore(sqlite, aXgVersion);
			Use(Store.Servers, Store.Files, Store.Searches, Store.ApiKeys);
		}

		void Use(Servers aServers, Files aFiles, Searches aSearches, ApiKeys aApiKeys)
		{
			Servers = aServers;
			Files = aFiles;
			Searches = aSearches;
			ApiKeys = aApiKeys;
		}

		static Db4oImport.Result Run(Func<Db4oImport.Result> aImport)
		{
			try
			{
				return aImport();
			}
			catch (Exception ex)
			{
				throw new StorageException("the import of " + Db4oFile + " failed, XG stops: " + ex.Message + ". Nothing was changed: " + Db4oFile +
					" is as it was and no " + SqliteFile + " was written. The previous image (3.3) still starts on it", ex);
			}
		}

		static void Report(string aWhat, Db4oImport.Result aResult)
		{
			Log.Info("Open() " + Db4oFile + " (" + aResult.Db4oSize + " bytes, written " + Db4oImport.Db4oTime(aResult.Db4oTimeUtc) + ") " + aWhat + ": " + aResult +
				" in " + Seconds(aResult.Read + aResult.Written + aResult.Checked) + " (read " + Seconds(aResult.Read) + ", written " + Seconds(aResult.Written) +
				", checked " + Seconds(aResult.Checked) + "); integrity, foreign keys, row counts and the roots' GUIDs ok");
			if (aResult.Duplicates > 0 || aResult.Empty > 0 || aResult.ParentMismatches > 0)
			{
				Log.Warn("Open() " + Db4oFile + " lists " + aResult.Duplicates + " objects twice (stored once), has " + aResult.Empty + " empty entries (skipped) and " +
					aResult.ParentMismatches + " objects whose parent field names another object than the one listing them (kept where they are listed)");
			}
		}

		static string Seconds(TimeSpan aTime)
		{
			return aTime.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
		}

		/// <summary>
		/// Whether aSqlite was imported from aDb4o as it is now (same size and time).
		/// </summary>
		static bool ImportedFrom(string aSqlite, string aDb4o)
		{
			Dictionary<string, string> meta;
			try
			{
				meta = SqliteStore.ReadMeta(aSqlite);
			}
			catch (Exception ex)
			{
				Log.Warn("ImportedFrom() can not read " + aSqlite + ": " + ex.Message);
				return false;
			}
			var info = new FileInfo(aDb4o);
			string size, time;
			return meta.TryGetValue("db4o_size", out size) && size == info.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
				meta.TryGetValue("db4o_time", out time) && time == Db4oImport.Db4oTime(info.LastWriteTimeUtc);
		}

		/// <summary>
		/// 3.4 never writes xgobjects.db4o: if it changed after the import, 3.3 ran again (a rollback),
		/// and what it changed is not in xgobjects.sqlite.
		/// </summary>
		static void WarnIfChanged(string aSqlite, string aDb4o)
		{
			Dictionary<string, string> meta;
			try
			{
				meta = SqliteStore.ReadMeta(aSqlite);
			}
			catch (Exception)
			{
				// the store's own open says what is wrong with the file
				return;
			}
			string importedAt;
			if (meta.TryGetValue("imported_at", out importedAt) && !ImportedFrom(aSqlite, aDb4o))
			{
				Log.Warn("Open() " + Db4oFile + " changed after it was imported on " + importedAt + " (3.3 ran again?): XG uses " + SqliteFile +
					", without those changes. " + ImportVariable + "=force imports it again; to keep " + SqliteFile +
					" and stop this warning, move " + Db4oFile + " out of the folder");
			}
		}

		/// <summary>
		/// Writes what is left and closes the file, then lets another XG in.
		/// </summary>
		public void Dispose()
		{
			if (Store != null)
			{
				Store.Dispose();
				Store = null;
			}
			if (_dao != null)
			{
				_dao.Stop();
				_dao = null;
			}
			if (_lock != null)
			{
				_lock.Dispose();
				_lock = null;
			}
		}
	}

	/// <summary>
	/// XG can not start on its data; the message says why and what to do.
	/// </summary>
	public class StorageException : Exception
	{
		public StorageException(string aMessage, Exception aInner = null) : base(aMessage, aInner) {}
	}
}
