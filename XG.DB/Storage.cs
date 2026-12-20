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
using System.Globalization;
using System.IO;
using System.Reflection;
using XG.Model.Domain;
using log4net;

namespace XG.DB
{
	/// <summary>
	/// Where XG keeps its objects, opened once at start: xgobjects.sqlite (SqliteStore). Holds the
	/// InstanceLock for as long as it is open.
	///
	/// xgobjects.db4o is the data of XG 3.3. 3.4 (BridgeVersion) imports it into xgobjects.sqlite at
	/// its first start; this version no longer reads it: alone in the folder, it stops XG with a FATAL
	/// that names the release to start first, rather than XG starting empty next to it.
	/// </summary>
	public sealed class Storage : IDisposable
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const string Db4oFile = "xgobjects.db4o";
		public const string SqliteFile = "xgobjects.sqlite";
		public const string LockFile = "xg.lock";

		/// <summary>
		/// The release that imports xgobjects.db4o, and an image of it.
		/// </summary>
		public const string BridgeVersion = "3.4.0.0";
		public const string BridgeImage = "any ghcr.io/bateman/xdccgetarr:3.4.0.0-* tag";

		public Servers Servers { get; private set; }

		public Files Files { get; private set; }

		public Searches Searches { get; private set; }

		public ApiKeys ApiKeys { get; private set; }

		public SqliteStore Store { get; private set; }

		InstanceLock _lock;

		Storage() {}

		/// <summary>
		/// Opens the objects in aDirectory. Anything that keeps XG from starting on its data is logged
		/// as FATAL and thrown as a StorageException: XG must stop rather than start empty.
		/// </summary>
		/// <param name="aDirectory">the data folder, ending with a separator</param>
		/// <param name="aXgVersion">the running XG's version, kept in the store</param>
		/// <param name="aLock">the lock on aDirectory's xg.lock if the caller took it already (Program
		/// does, before it writes xg.config), released with the storage; null takes it here</param>
		public static Storage Open(string aDirectory, string aXgVersion, InstanceLock aLock = null)
		{
			var storage = new Storage { _lock = aLock };
			try
			{
				storage.OpenIn(aDirectory, aXgVersion);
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

		/// <summary>
		/// Takes the lock that keeps a second XG off aDirectory.
		/// </summary>
		/// <exception cref="StorageException">another XG holds it, or it can not be taken</exception>
		public static InstanceLock Lock(string aDirectory)
		{
			InstanceLock instanceLock;
			try
			{
				Directory.CreateDirectory(aDirectory);
				instanceLock = InstanceLock.TryAcquire(aDirectory + LockFile);
			}
			catch (StorageException)
			{
				throw;
			}
			catch (Exception ex)
			{
				throw new StorageException("XG can not open its data in " + aDirectory + " and stops: " + ex.Message, ex);
			}
			if (instanceLock == null)
			{
				throw new StorageException("another XG is running on " + aDirectory + " (it holds " + LockFile + "): two of them would write over each other's changes. Stop the other one first");
			}
			return instanceLock;
		}

		void OpenIn(string aDirectory, string aXgVersion)
		{
			if (_lock == null)
			{
				_lock = Lock(aDirectory);
			}

			string db4o = aDirectory + Db4oFile;
			string sqlite = aDirectory + SqliteFile;
			if (System.IO.File.Exists(db4o))
			{
				if (!System.IO.File.Exists(sqlite))
				{
					throw new StorageException(Db4oFile + " is the data of XG 3.3, which this version no longer reads: start XG " + BridgeVersion + " (image " + BridgeImage +
						") once on " + aDirectory + " to import it into " + SqliteFile + ", then this version again");
				}
				var origin = Db4oOrigin(sqlite, db4o);
				if (origin == Db4oState.NeverImported)
				{
					// a store started empty, with a 3.3 file put next to it later: its data is not here
					Log.Warn("Open() " + Db4oFile + " was never imported into " + SqliteFile + ", which XG started empty: XG does not use it. To import it, move " +
						SqliteFile + " away and start XG " + BridgeVersion + " once; otherwise leave it, it is not read");
				}
				else if (origin == Db4oState.Changed)
				{
					Log.Warn("Open() " + Db4oFile + " changed after it was imported into " + SqliteFile + " (XG 3.3 ran again?): XG uses " + SqliteFile +
						", without those changes. XG " + BridgeVersion + " with XG_DB_IMPORT=force imports it again; otherwise delete " + Db4oFile);
				}
				else
				{
					Log.Info("Open() " + Db4oFile + " is no longer used, its data is in " + SqliteFile + ": it can be deleted");
				}
			}

			Store = new SqliteStore(sqlite, aXgVersion);
			Servers = Store.Servers;
			Files = Store.Files;
			Searches = Store.Searches;
			ApiKeys = Store.ApiKeys;
		}

		enum Db4oState { Imported, Changed, NeverImported }

		/// <summary>
		/// Whether aSqlite was imported from aDb4o as it is (3.4 keeps its size and time), from it before
		/// 3.3 ran again (a rollback: what 3.3 changed is not in aSqlite), or never imported at all.
		/// </summary>
		static Db4oState Db4oOrigin(string aSqlite, string aDb4o)
		{
			Dictionary<string, string> meta;
			try
			{
				meta = SqliteStore.ReadMeta(aSqlite);
			}
			catch (Exception)
			{
				// the store's own open says what is wrong with the file
				return Db4oState.Imported;
			}
			string size, time;
			if (!meta.TryGetValue("db4o_size", out size) || !meta.TryGetValue("db4o_time", out time))
			{
				// a new store next to an old file: deleting that file would lose its data
				return Db4oState.NeverImported;
			}
			var info = new FileInfo(aDb4o);
			bool changed = size != info.Length.ToString(CultureInfo.InvariantCulture) ||
				time != info.LastWriteTimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
			return changed ? Db4oState.Changed : Db4oState.Imported;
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
