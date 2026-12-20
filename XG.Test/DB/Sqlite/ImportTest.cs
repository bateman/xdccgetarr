//
//  ImportTest.cs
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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Db4objects.Db4o;
using Db4objects.Db4o.Config;
using Db4objects.Db4o.Config.Encoding;
using Db4objects.Db4o.TA;
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using XG.DB;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Sabnzbd;

namespace XG.Test.DB.Sqlite
{
	// XG.Test.DB.Dao is the old test of Dao
	using Dao = XG.DB.Dao;
	using File = XG.Model.Domain.File;

	/// <summary>
	/// The first start of 3.4 on 3.3's data: xgobjects.db4o, written here by Dao as 3.3 writes it,
	/// becomes xgobjects.sqlite with every object, field and GUID, once, and is never written again.
	/// An import that fails leaves nothing behind and stops XG; XG_DB_IMPORT=dry-run and force; one XG
	/// per data folder.
	/// </summary>
	[TestFixture]
	[Timeout(300000)]
	public class ImportTest
	{
		static readonly Guid LabKey = new Guid("0b1f5e2a-6c3d-4e7f-9a8b-1c2d3e4f5a6b");

		string _dir;
		string _db4o;
		string _sqlite;
		MemoryAppender _log;

		[SetUp]
		public void SetUp()
		{
			_dir = Path.Combine(Path.GetTempPath(), "xg-import-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(_dir);
			_db4o = _dir + Storage.Db4oFile;
			_sqlite = _dir + Storage.SqliteFile;

			_log = new MemoryAppender { Threshold = Level.Info };
			_log.ActivateOptions();
			var hierarchy = (Hierarchy) log4net.LogManager.GetRepository();
			hierarchy.Root.AddAppender(_log);
			hierarchy.Root.Level = Level.Info;
			hierarchy.Configured = true;
			Db4oImport.OnStep = null;
		}

		[TearDown]
		public void TearDown()
		{
			Db4oImport.OnStep = null;
			((Hierarchy) log4net.LogManager.GetRepository()).Root.RemoveAppender(_log);
			try
			{
				Directory.Delete(_dir, true);
			}
			catch (IOException) {}
		}

		#region HELPERS

		/// <summary>
		/// Writes xgobjects.db4o as 3.3 does: through Dao, committed when it stops.
		/// </summary>
		void WriteDb4o(Action<Dao> aFill)
		{
			var dao = new Dao(_db4o, false);
			dao.Open();
			aFill(dao);
			dao.Stop();
		}

		/// <summary>
		/// Every type, every stored field and every [Transient] one with a value of its own, the lab's
		/// API key among the keys; the GUIDs of the packets come back for arr-jobs.json.
		/// </summary>
		static List<Packet> Fill(Dao aDao)
		{
			int seed = 0;
			var packets = new List<Packet>();
			for (int s = 0; s < 2; s++)
			{
				var server = new Server();
				ModelDump.Fill(server, ref seed);
				for (int c = 0; c < 2; c++)
				{
					var channel = new Channel();
					ModelDump.Fill(channel, ref seed);
					for (int b = 0; b < 2; b++)
					{
						var bot = new Bot();
						ModelDump.Fill(bot, ref seed);
						for (int p = 0; p < 3; p++)
						{
							var packet = new Packet();
							ModelDump.Fill(packet, ref seed);
							Assert.IsTrue(bot.AddPacket(packet));
							packets.Add(packet);
						}
						Assert.IsTrue(channel.AddBot(bot));
					}
					Assert.IsTrue(server.AddChannel(channel));
				}
				Assert.IsTrue(aDao.Servers.Add(server));
			}
			for (int a = 0; a < 2; a++)
			{
				var file = new File("file", 1);
				ModelDump.Fill(file, ref seed);
				Assert.IsTrue(aDao.Files.Add(file));

				var search = new Search();
				ModelDump.Fill(search, ref seed);
				Assert.IsTrue(aDao.Searches.Add(search));

				var apiKey = new ApiKey();
				ModelDump.Fill(apiKey, ref seed);
				if (a == 0)
				{
					apiKey.Guid = LabKey;
				}
				Assert.IsTrue(aDao.ApiKeys.Add(apiKey));
			}
			return packets;
		}

		/// <summary>
		/// What 3.3 sees in xgobjects.db4o after a restart: read again, every object activated.
		/// </summary>
		List<string> Db4oDump(bool aProperties = false)
		{
			var dao = new Dao(_db4o, true);
			dao.Open();
			try
			{
				foreach (AObjects root in new AObjects[] { dao.Servers, dao.Files, dao.Searches, dao.ApiKeys })
				{
					ModelDump.ActivateAll(root);
				}
				return aProperties
					? ModelDump.PropertyDump(dao.Servers, dao.Files, dao.Searches, dao.ApiKeys, new HashSet<string>())
					: ModelDump.Dump(dao.Servers, dao.Files, dao.Searches, dao.ApiKeys);
			}
			finally
			{
				dao.Stop();
			}
		}

		static List<string> Dump(Storage aStorage)
		{
			return ModelDump.Dump(aStorage.Servers, aStorage.Files, aStorage.Searches, aStorage.ApiKeys);
		}

		Storage Open(string aImport = null)
		{
			return Storage.Open(_dir, "3.4.0.0-test", aImport);
		}

		static string Hash(string aPath)
		{
			using (var sha = SHA256.Create())
			using (var stream = System.IO.File.OpenRead(aPath))
			{
				return BitConverter.ToString(sha.ComputeHash(stream));
			}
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

		static string Meta(string aPath, string aName)
		{
			string value;
			return SqliteStore.ReadMeta(aPath).TryGetValue(aName, out value) ? value : null;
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

		#endregion

		[Test]
		public void EverythingComesOverTest()
		{
			List<Packet> packets = null;
			WriteDb4o(dao => packets = Fill(dao));
			string written = Hash(_db4o);

			// the SABnzbd jobs refer to packets by GUID
			var jobs = new CompatJobStore(_dir + "arr-jobs.json");
			jobs.Save(new[]
			{
				new CompatJob { Id = "XG_1", PacketGuid = packets[0].Guid, Title = packets[0].Name, State = CompatJobState.Completed, Added = DateTime.UtcNow },
				new CompatJob { Id = "XG_2", PacketGuid = packets[11].Guid, Title = packets[11].Name, State = CompatJobState.Active, Added = DateTime.UtcNow }
			});

			List<string> expected = Db4oDump();
			List<string> expectedProperties = Db4oDump(true);
			// db4o keeps the times' ticks, whatever it does with their Kind
			Assert.Greater(expected.Count, 30);

			List<string> imported;
			string importedAt;
			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Store);
				imported = Dump(storage);

				// the same objects, fields and order as 3.3 sees after a restart
				CollectionAssert.AreEqual(expected, imported);
				var missing = new HashSet<string>();
				CollectionAssert.AreEqual(expectedProperties, ModelDump.PropertyDump(storage.Servers, storage.Files, storage.Searches, storage.ApiKeys, missing));
				CollectionAssert.IsEmpty(missing.ToArray(), "stored fields without a property");
				foreach (AObjects root in new AObjects[] { storage.Servers, storage.Files, storage.Searches, storage.ApiKeys })
				{
					foreach (var obj in ModelDump.All(root))
					{
						CollectionAssert.IsEmpty(ModelDump.TransientFieldsSet(obj).ToArray(), "[Transient] fields came back");
					}
				}

				// the API key is its GUID, and the SABnzbd jobs find their packets
				Assert.IsNotNull(storage.ApiKeys.WithGuid(LabKey));
				foreach (var job in jobs.Load())
				{
					var packet = storage.Servers.WithGuid(job.PacketGuid) as Packet;
					Assert.IsNotNull(packet, job.Id);
					Assert.AreEqual(job.Title, packet.Name);
				}

				string info = Messages(Level.Info).Single(m => m.Contains("imported into xgobjects.sqlite"));
				StringAssert.Contains("2 server, 4 channel, 8 bot, 24 packet, 2 file, 2 search, 2 api_key", info);
				CollectionAssert.IsEmpty(Messages(Level.Warn));
				CollectionAssert.IsEmpty(Messages(Level.Error));
				Console.WriteLine(info);

				importedAt = Meta(_sqlite, "imported_at");
				Assert.AreEqual("xgobjects.db4o", Meta(_sqlite, "imported_from"));
				Assert.AreEqual("3.4.0.0-test", Meta(_sqlite, "imported_by"));
				Assert.AreEqual("3.4.0.0-test", Meta(_sqlite, "created_by"));
				Assert.AreEqual(new FileInfo(_db4o).Length.ToString(), Meta(_sqlite, "db4o_size"));
				StringAssert.IsMatch(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$", importedAt);
				Assert.AreEqual("ok", Sql(_sqlite, "PRAGMA integrity_check"));

				// XG runs on it: changes go into xgobjects.sqlite
				storage.Searches.Add(new Search { Name = "after the import" });
				storage.ApiKeys.WithGuid(LabKey).SuccessCount = 7;
			}

			// a restart does not import again, keeps what changed, and xgobjects.db4o was only read
			CollectionAssert.AreEqual(new[] { "arr-jobs.json", "xgobjects.db4o", "xgobjects.sqlite" }, Files());
			_log.Clear();
			using (var storage = Open())
			{
				Assert.IsFalse(Messages(Level.Info).Any(m => m.Contains("imported")), string.Join("\n", Messages(Level.Info)));
				Assert.AreEqual(importedAt, Meta(_sqlite, "imported_at"));
				Assert.IsNotNull(storage.Searches.WithParameters("after the import", 0));
				Assert.AreEqual(7, storage.ApiKeys.WithGuid(LabKey).SuccessCount);
				CollectionAssert.IsEmpty(Messages(Level.Warn));
			}
			Assert.AreEqual(written, Hash(_db4o), "xgobjects.db4o changed");
			CollectionAssert.AreEqual(expected, Db4oDump());
		}

		[Test]
		public void FreshStartTest()
		{
			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Store);
				Assert.AreEqual(0, storage.Servers.ChildCount + storage.Files.ChildCount + storage.Searches.ChildCount + storage.ApiKeys.ChildCount);
			}
			CollectionAssert.AreEqual(new[] { "xgobjects.sqlite" }, Files());
			Assert.IsNull(Meta(_sqlite, "imported_at"));
		}

		[Test]
		public void CorruptDb4oTest()
		{
			var bytes = new byte[64 * 1024];
			new Random(1).NextBytes(bytes);
			System.IO.File.WriteAllBytes(_db4o, bytes);

			var ex = Assert.Throws<StorageException>(() => Open());
			StringAssert.Contains("the import of xgobjects.db4o failed, XG stops", ex.Message);
			StringAssert.Contains("Nothing was changed", ex.Message);
			Assert.AreEqual(1, Messages(Level.Fatal).Length);
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o" }, Files());
			CollectionAssert.AreEqual(bytes, System.IO.File.ReadAllBytes(_db4o));

			// and the next XG is not locked out
			using (var lockAgain = InstanceLock.TryAcquire(_dir + Storage.LockFile))
			{
				Assert.IsNotNull(lockAgain);
			}
		}

		[Test]
		public void UnreadableRootTest()
		{
			// a root db4o lists but can not read stops the import; it is never taken for an empty list.
			// db4o returns null (or throws) for one, which only a damaged file shows: the choice alone here
			Assert.IsNull(Dao.FirstRoot(new List<Servers>(), _db4o));
			var servers = new Servers();
			Assert.AreSame(servers, Dao.FirstRoot(new List<Servers> { servers, new Servers() }, _db4o));
			var ex = Assert.Throws<InvalidOperationException>(() => Dao.FirstRoot(new List<Servers> { null }, _db4o));
			StringAssert.Contains("has a Servers that db4o can not read", ex.Message);
		}

		[Test]
		public void MissingRootsTest()
		{
			// a file without some roots (one written before XG kept saved searches and API keys): they
			// start empty, the others come over
			IEmbeddedConfiguration config = Db4oEmbedded.NewConfiguration();
			config.Common.StringEncoding = StringEncodings.Utf8();
			config.Common.Add(new TransparentActivationSupport());
			config.Common.Add(new TransparentPersistenceSupport());
			IObjectContainer db = Db4oEmbedded.OpenFile(config, _db4o);
			try
			{
				var servers = new Servers();
				Assert.IsTrue(servers.Add(new Server { Name = "irc.old", Port = 6667 }));
				db.Store(servers);
				db.Commit();
			}
			finally
			{
				db.Close();
			}

			using (var storage = Open())
			{
				Assert.IsNotNull(storage.Servers.Server("irc.old"));
				Assert.AreEqual(0, storage.Files.ChildCount + storage.Searches.ChildCount + storage.ApiKeys.ChildCount);
				StringAssert.Contains("1 server, 0 channel, 0 bot, 0 packet, 0 file, 0 search, 0 api_key", Messages(Level.Info).Single(m => m.Contains("imported into")));
			}
		}

		[Test]
		public void InterruptedImportTest()
		{
			WriteDb4o(dao => Fill(dao));
			string written = Hash(_db4o);
			var expected = Db4oDump();

			// a failure after the rows are written, and after they are checked: nothing half-written stays
			foreach (string step in new[] { "written", "checked" })
			{
				_log.Clear();
				Db4oImport.OnStep = aStep =>
				{
					if (aStep == step)
					{
						Assert.IsTrue(System.IO.File.Exists(_sqlite + Db4oImport.TempSuffix), "the import writes into the temporary file");
						throw new IOException("disk full at " + aStep);
					}
				};
				var ex = Assert.Throws<StorageException>(() => Open());
				StringAssert.Contains("disk full at " + step, ex.Message);
				Assert.AreEqual(1, Messages(Level.Fatal).Length, step);
				CollectionAssert.AreEqual(new[] { "xgobjects.db4o" }, Files(), step);
			}
			Db4oImport.OnStep = null;

			// a crash in the middle (the process killed) leaves the temporary file, the copy of
			// xgobjects.db4o and an old log of a deleted xgobjects.sqlite: the next start deletes them
			// and imports
			System.IO.File.WriteAllText(_sqlite + Db4oImport.TempSuffix, "half");
			System.IO.File.WriteAllText(_sqlite + Db4oImport.TempSuffix + "-wal", "half");
			System.IO.File.WriteAllText(_sqlite + Db4oImport.TempSuffix + ".db4o", "half");
			System.IO.File.WriteAllText(_sqlite + "-wal", "old");
			using (var storage = Open())
			{
				CollectionAssert.AreEqual(expected, Dump(storage));
			}
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o", "xgobjects.sqlite" }, Files());
			Assert.AreEqual(written, Hash(_db4o));

			// what a dry run cut short leaves next to an existing store goes at the next start too
			System.IO.File.WriteAllText(_sqlite + Db4oImport.TempSuffix, "half");
			System.IO.File.WriteAllText(_sqlite + Db4oImport.TempSuffix + "-wal", "half");
			System.IO.File.WriteAllText(_sqlite + Db4oImport.TempSuffix + ".db4o", "half");
			using (var storage = Open())
			{
				CollectionAssert.AreEqual(expected, Dump(storage));
			}
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o", "xgobjects.sqlite" }, Files());
		}

		[Test]
		public void DryRunTest()
		{
			WriteDb4o(dao => Fill(dao));
			var expected = Db4oDump();

			// imported into the temporary file, checked, counted, deleted; XG runs on db4o as 3.3 did
			using (var storage = Open("dry-run"))
			{
				Assert.IsNull(storage.Store);
				StringAssert.Contains("dry run of the import, nothing kept: 2 server, 4 channel, 8 bot, 24 packet", Messages(Level.Info).Single(m => m.Contains("dry run")));
				CollectionAssert.AreEqual(new[] { "xgobjects.db4o" }, Files());
				Assert.AreEqual(2, storage.Servers.ChildCount);
				storage.Searches.Add(new Search { Name = "on db4o" });
			}
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o" }, Files());
			Assert.AreEqual(expected.Count + 1, Db4oDump().Count, "XG wrote db4o, as 3.3 does");

			// with xgobjects.sqlite there, XG stays on it
			using (Open()) {}
			string importedAt = Meta(_sqlite, "imported_at");
			_log.Clear();
			using (var storage = Open("dry-run"))
			{
				Assert.IsNotNull(storage.Store);
				Assert.IsNotNull(storage.Searches.WithParameters("on db4o", 0));
				Assert.AreEqual(1, Messages(Level.Info).Count(m => m.Contains("dry run of the import")));
			}
			Assert.AreEqual(importedAt, Meta(_sqlite, "imported_at"));
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o", "xgobjects.sqlite" }, Files());

			// a dry run that fails does not stop XG
			_log.Clear();
			System.IO.File.Delete(_sqlite);
			Db4oImport.OnStep = aStep => { throw new IOException("no space left"); };
			using (var storage = Open("dry-run"))
			{
				Assert.IsNull(storage.Store);
				StringAssert.Contains("no space left", Messages(Level.Error).Single());
			}
			CollectionAssert.AreEqual(new[] { "xgobjects.db4o" }, Files());
		}

		[Test]
		public void ForceTest()
		{
			WriteDb4o(dao => Fill(dao));
			using (var storage = Open())
			{
				storage.Searches.Add(new Search { Name = "after the import" });
			}

			// left set, force does not import the same xgobjects.db4o over what changed since
			using (var storage = Open("force"))
			{
				Assert.IsNotNull(storage.Searches.WithParameters("after the import", 0));
				StringAssert.Contains("was imported from this xgobjects.db4o already", Messages(Level.Warn).Single());
			}

			// 3.3 runs again (a rollback) and changes xgobjects.db4o: 3.4 says so and stays on SQLite
			WriteDb4o(dao => dao.Servers.Add(new Server { Name = "irc.after.rollback", Port = 6667 }));
			_log.Clear();
			using (var storage = Open())
			{
				Assert.IsNull(storage.Servers.Server("irc.after.rollback"));
				StringAssert.Contains("xgobjects.db4o changed after it was imported", Messages(Level.Warn).Single());
				StringAssert.Contains("move xgobjects.db4o out of the folder", Messages(Level.Warn).Single());
			}

			// force imports it again and keeps the replaced file
			_log.Clear();
			using (var storage = Open("force"))
			{
				Assert.IsNotNull(storage.Servers.Server("irc.after.rollback"));
				Assert.IsNull(storage.Searches.WithParameters("after the import", 0));
				StringAssert.Contains("Remove XG_DB_IMPORT", Messages(Level.Warn).Single());
			}
			string backup = Files().Single(name => Regex.IsMatch(name, @"^xgobjects\.sqlite\.\d{8}T\d{6}Z$"));
			using (var old = new SqliteStore(_dir + backup, "test"))
			{
				Assert.IsNotNull(old.Searches.WithParameters("after the import", 0));
			}

			// force without xgobjects.db4o
			System.IO.File.Delete(_db4o);
			StringAssert.Contains("no " + _db4o + " to import", Assert.Throws<StorageException>(() => Open("force")).Message);
		}

		[Test]
		public void UnknownImportModeTest()
		{
			StringAssert.Contains("XG_DB_IMPORT=yes is not known", Assert.Throws<StorageException>(() => Open("yes")).Message);
			CollectionAssert.IsEmpty(Files());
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
		public void HundredThousandPacketsTest()
		{
			// 10 channels x 10 bots x 1,000 packets, like the store's own test, written by 3.3's Dao
			var watch = Stopwatch.StartNew();
			WriteDb4o(dao =>
			{
				var server = new Server { Name = "irc.big", Port = 6667, Enabled = true };
				for (int c = 0; c < 10; c++)
				{
					var channel = new Channel { Name = "#big-" + c, Enabled = true, Topic = "topic " + c };
					for (int b = 0; b < 10; b++)
					{
						var bot = new Bot { Name = "big-bot-" + c + "-" + b, InfoSlotTotal = 3, LastMessage = "hello" };
						for (int p = 1; p <= 1000; p++)
						{
							bot.AddPacket(new Packet
							{
								Id = p,
								Name = "Some.Show.S01E" + p.ToString("0000") + ".1080p.WEB.h264-GRP.mkv",
								Size = 1500000000L + p,
								LastUpdated = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(p),
								LastMentioned = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc).AddMinutes(p)
							});
						}
						channel.AddBot(bot);
					}
					server.AddChannel(channel);
				}
				dao.Servers.Add(server);
			});
			long wroteDb4o = watch.ElapsedMilliseconds;
			long db4oSize = new FileInfo(_db4o).Length;

			// for the real XG in the image (test.yml): the file, before anything reads it
			string keep = Environment.GetEnvironmentVariable("XG_TEST_KEEP_DB4O");
			if (!string.IsNullOrEmpty(keep))
			{
				System.IO.File.Copy(_db4o, keep, true);
			}

			long heapBefore = GC.GetTotalMemory(true);
			ResetPeakRss();
			watch.Restart();
			using (var storage = Open())
			{
				long opened = watch.ElapsedMilliseconds;
				long heap = GC.GetTotalMemory(true) - heapBefore;
				int count = storage.Servers.All.Sum(s => s.Channels.Sum(c => c.Bots.Sum(b => b.ChildCount)));
				Assert.AreEqual(100000, count);

				string info = Messages(Level.Info).Single(m => m.Contains("imported into xgobjects.sqlite"));
				StringAssert.Contains("1 server, 10 channel, 100 bot, 100000 packet", info);
				Console.WriteLine(info);
				Console.WriteLine("100k packets: db4o written by Dao in {0} ms ({1} MB); import and load in {2} ms; heap after +{3} MB; peak RSS during import and load {4} MB; xgobjects.sqlite {5} MB",
					wroteDb4o, db4oSize / 1048576, opened, heap / 1048576, PeakRss() / 1024, new FileInfo(_sqlite).Length / 1048576);

				// generous bounds for a CI runner; the numbers above are what matters
				Assert.Less(opened, 120000);
			}

			// the same packets as 3.3 sees them
			List<string> expected = Db4oDump();
			using (var storage = Open())
			{
				CollectionAssert.AreEqual(expected, Dump(storage));
			}
		}

		// the peak resident set of this process (VmHWM), in kB; 0 where /proc is not there
		static long PeakRss()
		{
			try
			{
				string line = System.IO.File.ReadAllLines("/proc/self/status").FirstOrDefault(l => l.StartsWith("VmHWM:", StringComparison.Ordinal));
				return line == null ? 0 : long.Parse(Regex.Match(line, @"\d+").Value);
			}
			catch (Exception)
			{
				return 0;
			}
		}

		// starts the peak over from the current resident set (Linux)
		static void ResetPeakRss()
		{
			try
			{
				System.IO.File.WriteAllText("/proc/self/clear_refs", "5");
			}
			catch (Exception) {}
		}
	}
}
