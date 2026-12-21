//
//  StorageTest.cs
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
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using XG.DB;
using XG.Model.Domain;

namespace XG.Test.DB.Sqlite
{
	/// <summary>
	/// What XG starts on: xgobjects.sqlite, or a new one; never 3.3's xgobjects.db4o alone, which only
	/// 3.4 imports. One XG per data folder.
	/// </summary>
	[TestFixture]
	[HangTimeout(300000)]
	public class StorageTest
	{
		string _dir;
		string _db4o;
		string _sqlite;
		MemoryAppender _log;

		[SetUp]
		public void SetUp()
		{
			_dir = Path.Combine(Path.GetTempPath(), "xg-storage-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(_dir);
			_db4o = _dir + Storage.Db4oFile;
			_sqlite = _dir + Storage.SqliteFile;

			_log = new MemoryAppender { Threshold = Level.Info };
			_log.ActivateOptions();
			var hierarchy = (Hierarchy) log4net.LogManager.GetRepository();
			hierarchy.Root.AddAppender(_log);
			hierarchy.Root.Level = Level.Info;
			hierarchy.Configured = true;
		}

		[TearDown]
		public void TearDown()
		{
			((Hierarchy) log4net.LogManager.GetRepository()).Root.RemoveAppender(_log);
			try
			{
				Directory.Delete(_dir, true);
			}
			catch (IOException) {}
		}

		#region HELPERS

		Storage Open(InstanceLock aLock = null)
		{
			return Storage.Open(_dir, "3.5.0.0-test", aLock);
		}

		static object Sql(string aPath, string aSql)
		{
			using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = aPath, Pooling = false }.ToString()))
			{
				connection.Open();
				using (var command = connection.CreateCommand())
				{
					command.CommandText = aSql;
					return command.ExecuteScalar();
				}
			}
		}

		string[] Messages(Level aLevel)
		{
			return _log.GetEvents().Where(e => e.Level == aLevel).Select(e => e.RenderedMessage).ToArray();
		}

		/// <summary>
		/// The files left in the folder, but for the lock.
		/// </summary>
		string[] Files()
		{
			return Directory.GetFiles(_dir).Select(Path.GetFileName).Where(name => name != Storage.LockFile).OrderBy(name => name, StringComparer.Ordinal).ToArray();
		}

		/// <summary>
		/// A store with one server in it, closed again.
		/// </summary>
		void WriteSqlite()
		{
			using (var storage = Open())
			{
				storage.Servers.Add(new Server { Name = "irc.kept", Port = 6667 });
			}
		}

		/// <summary>
		/// What 3.4 notes in the store about the xgobjects.db4o it imported: its size and time.
		/// </summary>
		void NoteImportedFrom(string aDb4o)
		{
			var info = new FileInfo(aDb4o);
			string time = info.LastWriteTimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
			Sql(_sqlite, "INSERT INTO meta (name, value) VALUES ('imported_at', '2026-12-20T15:00:00Z'), ('db4o_size', '" +
				info.Length.ToString(CultureInfo.InvariantCulture) + "'), ('db4o_time', '" + time + "')");
		}

		#endregion

		[Test]
		public void FreshStartTest()
		{
			// neither file: a new, empty store
			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Store);
				Assert.AreEqual(0, storage.Servers.ChildCount + storage.Files.ChildCount + storage.Searches.ChildCount + storage.ApiKeys.ChildCount);
			}
			CollectionAssert.AreEqual(new[] { "xgobjects.sqlite" }, Files());
			CollectionAssert.IsEmpty(Messages(Level.Warn));
			CollectionAssert.IsEmpty(Messages(Level.Fatal));

			// and it starts on it again
			WriteSqlite();
			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Servers.Server("irc.kept"));
			}
		}

		[Test]
		public void OnlyDb4oStopsTest()
		{
			// 3.3's data alone: XG stops and names the release that imports it, rather than start empty
			var bytes = new byte[64 * 1024];
			new Random(1).NextBytes(bytes);
			System.IO.File.WriteAllBytes(_db4o, bytes);

			var ex = Assert.Throws<StorageException>(() => Open());
			StringAssert.Contains("xgobjects.db4o is the data of XG 3.3", ex.Message);
			StringAssert.Contains("start XG 3.4.0.0 (image any ghcr.io/bateman/xdccgetarr:3.4.0.0-* tag) once", ex.Message);
			StringAssert.Contains("once on " + _dir + " to import it into xgobjects.sqlite, then this version again", ex.Message);
			Assert.AreEqual(ex.Message, Messages(Level.Fatal).Single().Substring("Open() ".Length));

			// nothing written, the file as it was
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o" }, Files());
			CollectionAssert.AreEqual(bytes, System.IO.File.ReadAllBytes(_db4o));

			// and the next XG is not locked out
			using (var lockAgain = InstanceLock.TryAcquire(_dir + Storage.LockFile))
			{
				Assert.IsNotNull(lockAgain);
			}
		}

		[Test]
		public void BothOpensSqliteTest()
		{
			// what 3.4 left: xgobjects.sqlite, imported, next to the xgobjects.db4o it imported
			WriteSqlite();
			System.IO.File.WriteAllText(_db4o, "3.3's data");
			NoteImportedFrom(_db4o);
			_log.Clear();

			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Servers.Server("irc.kept"));
			}
			StringAssert.Contains("xgobjects.db4o is no longer used, its data is in xgobjects.sqlite: it can be deleted", Messages(Level.Info).Single(m => m.Contains("xgobjects.db4o")));
			CollectionAssert.IsEmpty(Messages(Level.Warn));
			CollectionAssert.IsEmpty(Messages(Level.Fatal));
			// kept: deleting it is the user's choice
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o", "xgobjects.sqlite" }, Files());
			Assert.AreEqual("3.3's data", System.IO.File.ReadAllText(_db4o));

			// a store that was never imported, next to an old file: its data is not in the store, so XG
			// warns and never says the file can be deleted
			System.IO.File.Delete(_sqlite);
			System.IO.File.Move(_db4o, _dir + "aside");
			WriteSqlite();
			System.IO.File.Move(_dir + "aside", _db4o);
			_log.Clear();
			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Servers.Server("irc.kept"));
			}
			Assert.IsFalse(Messages(Level.Info).Any(m => m.Contains("no longer used")));
			StringAssert.Contains("xgobjects.db4o was never imported into xgobjects.sqlite, which XG started empty: XG does not use it. To import it, move xgobjects.sqlite away and start XG 3.4.0.0 once", Messages(Level.Warn).Single());
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o", "xgobjects.sqlite" }, Files());
		}

		[Test]
		public void Db4oChangedAfterImportTest()
		{
			// 3.3 ran again after 3.4's import (a rollback): XG stays on xgobjects.sqlite and says that
			// what 3.3 changed is not in it
			WriteSqlite();
			System.IO.File.WriteAllText(_db4o, "3.3's data");
			NoteImportedFrom(_db4o);
			System.IO.File.WriteAllText(_db4o, "3.3's data, changed by 3.3");
			_log.Clear();

			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Servers.Server("irc.kept"));
			}
			string warning = Messages(Level.Warn).Single();
			StringAssert.Contains("xgobjects.db4o changed after it was imported into xgobjects.sqlite", warning);
			StringAssert.Contains("XG 3.4.0.0 with XG_DB_IMPORT=force imports it again; otherwise delete xgobjects.db4o", warning);
			Assert.IsFalse(Messages(Level.Info).Any(m => m.Contains("no longer used")));
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o", "xgobjects.sqlite" }, Files());
		}

		[Test]
		public void SingleInstanceTest()
		{
			using (var storage = Open())
			{
				storage.Servers.Add(new Server { Name = "irc.one", Port = 6667 });
				storage.Store.Flush();

				// a second XG on the same folder stops before it touches anything
				var watch = Stopwatch.StartNew();
				var ex = Assert.Throws<StorageException>(() => Open());
				StringAssert.Contains("another XG is running on " + _dir, ex.Message);
				Assert.Less(watch.ElapsedMilliseconds, 30000);
				Assert.IsNull(InstanceLock.TryAcquire(_dir + Storage.LockFile));
				Assert.Throws<StorageException>(() => Storage.Lock(_dir));

				// while sqlite3 and the like still read the file
				Assert.AreEqual(1L, Sql(_sqlite, "SELECT COUNT(*) FROM server"));
			}

			// once it is gone, the next one starts
			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Servers.Server("irc.one"));
			}

			// nothing is ever written to the lock, so a crash can not leave it damaged; one that is
			// anyway is named, rather than XG's data
			Assert.AreEqual(0L, new FileInfo(_dir + Storage.LockFile).Length);
			System.IO.File.WriteAllText(_dir + Storage.LockFile, new string('x', 4096));
			var damaged = Assert.Throws<StorageException>(() => Open());
			StringAssert.Contains("XG can not lock " + _dir + Storage.LockFile, damaged.Message);
			StringAssert.Contains("XG can not lock " + _dir + Storage.LockFile, Messages(Level.Fatal).Last());
		}

		[Test]
		public void LockTakenBeforeTest()
		{
			// Program takes the lock before it writes xg.config and hands it on: the storage keeps it
			// and lets it go when it closes, also when it can not open
			var taken = Storage.Lock(_dir);
			using (var storage = Open(taken))
			{
				Assert.IsNotNull(storage.Store);
				Assert.IsNull(InstanceLock.TryAcquire(_dir + Storage.LockFile));
			}
			using (var again = InstanceLock.TryAcquire(_dir + Storage.LockFile))
			{
				Assert.IsNotNull(again, "released with the storage");
			}

			System.IO.File.Delete(_sqlite);
			System.IO.File.WriteAllText(_db4o, "3.3's data");
			taken = Storage.Lock(_dir);
			Assert.Throws<StorageException>(() => Open(taken));
			using (var again = InstanceLock.TryAcquire(_dir + Storage.LockFile))
			{
				Assert.IsNotNull(again, "released when the storage did not open");
			}
		}
	}
}
