//
//  SqliteStoreTest.cs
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
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using XG.DB;
using XG.Model.Domain;

namespace XG.Test.DB.Sqlite
{
	/// <summary>
	/// The SQLite store: what it writes comes back as it was, every change the model makes reaches
	/// the file (also without Commit()), and a crash costs the last batch at most.
	/// </summary>
	[TestFixture]
	// a test that hangs (a lock that never comes free) fails instead of stopping the CI job
	[HangTimeout(120000)]
	public class SqliteStoreTest
	{
		// long enough that nothing is written behind a test's back: the tests call Flush()
		static readonly TimeSpan Never = TimeSpan.FromHours(1);

		string _dir;
		string _path;

		[SetUp]
		public void SetUp()
		{
			_dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-sqlite-" + Guid.NewGuid().ToString("N"));
			System.IO.Directory.CreateDirectory(_dir);
			_path = System.IO.Path.Combine(_dir, "xgobjects.sqlite");
		}

		[TearDown]
		public void TearDown()
		{
			try
			{
				System.IO.Directory.Delete(_dir, true);
			}
			catch (System.IO.IOException) {}
		}

		#region HELPERS

		static List<string> Dump(SqliteStore aStore)
		{
			return ModelDump.Dump(aStore.Servers, aStore.Files, aStore.Searches, aStore.ApiKeys);
		}

		static List<string> Sorted(List<string> aLines)
		{
			return aLines.OrderBy(line => line, StringComparer.Ordinal).ToList();
		}

		List<string> Reload(string aPath = null)
		{
			using (var store = new SqliteStore(aPath ?? _path, "test", Never))
			{
				return Dump(store);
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

		static long Count(string aPath, string aTable)
		{
			return (long) Sql(aPath, "SELECT COUNT(*) FROM " + aTable);
		}

		static Server NewServer(string aName, int aChannels, int aBots, int aPackets)
		{
			var server = new Server { Name = aName, Port = 6667, Enabled = true };
			for (int c = 0; c < aChannels; c++)
			{
				var channel = new Channel { Name = "#" + aName + "-" + c, Enabled = true };
				for (int b = 0; b < aBots; b++)
				{
					var bot = new Bot { Name = aName + "-bot-" + c + "-" + b, InfoSlotTotal = 3 };
					for (int p = 1; p <= aPackets; p++)
					{
						bot.AddPacket(new Packet
						{
							Id = p,
							Name = "Some.Show.S01E" + p.ToString("000") + ".1080p.WEB.h264-GRP.mkv",
							Size = 1500000000L + p,
							LastMentioned = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(p)
						});
					}
					channel.AddBot(bot);
				}
				server.AddChannel(channel);
			}
			return server;
		}

		static void CopyAsACrashWould(string aFrom, string aTo, long aWalLength = -1)
		{
			// the database and its write-ahead log as they are on the disk now; the -shm index is rebuilt
			System.IO.File.Copy(aFrom, aTo);
			using (var from = System.IO.File.OpenRead(aFrom + "-wal"))
			using (var to = System.IO.File.Create(aTo + "-wal"))
			{
				long length = aWalLength < 0 ? from.Length : aWalLength;
				var buffer = new byte[64 * 1024];
				while (length > 0)
				{
					int read = from.Read(buffer, 0, (int) Math.Min(buffer.Length, length));
					if (read == 0)
					{
						break;
					}
					to.Write(buffer, 0, read);
					length -= read;
				}
			}
		}

		static long WalLength(string aPath)
		{
			return new System.IO.FileInfo(aPath + "-wal").Length;
		}

		#endregion

		[Test]
		public void SchemaTest()
		{
			string version;
			using (var store = new SqliteStore(_path, "3.4.0.0-test", Never))
			{
				version = store.Servers.Guid.ToString();
			}

			Assert.AreEqual(1L, Sql(_path, "PRAGMA user_version"));
			Assert.AreEqual("wal", Sql(_path, "PRAGMA journal_mode"));
			Assert.AreEqual("1", Sql(_path, "SELECT value FROM meta WHERE name = 'schema_version'"));
			Assert.AreEqual("3.4.0.0-test", Sql(_path, "SELECT value FROM meta WHERE name = 'xg_version'"));
			Assert.AreEqual("3.4.0.0-test", Sql(_path, "SELECT value FROM meta WHERE name = 'created_by'"));
			Assert.AreEqual(version, Sql(_path, "SELECT value FROM meta WHERE name = 'servers_guid'"));
			Assert.AreEqual("server,channel,bot,packet,file,search,api_key,meta,snapshot,snapshot_server,snapshot_network",
				string.Join(",", new[] { "server", "channel", "bot", "packet", "file", "search", "api_key", "meta", "snapshot", "snapshot_server", "snapshot_network" }
					.Where(table => (long) Sql(_path, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '" + table + "'") == 1)));
			Assert.AreEqual(1L, Sql(_path, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'packet_bot'"));
			Assert.AreEqual("CASCADE", Sql(_path, "SELECT on_delete FROM pragma_foreign_key_list('packet')"));

			// a later XG writes the version it is, and keeps who created the file
			using (new SqliteStore(_path, "3.4.0.1-test", Never)) {}
			Assert.AreEqual("3.4.0.1-test", Sql(_path, "SELECT value FROM meta WHERE name = 'xg_version'"));
			Assert.AreEqual("3.4.0.0-test", Sql(_path, "SELECT value FROM meta WHERE name = 'created_by'"));
			Console.WriteLine("SQLite " + Sql(_path, "SELECT sqlite_version()"));
		}

		static DownloadRecord Download(string aName, int aSize, DateTime aFinished, bool aCompleted = true)
		{
			return new DownloadRecord { Name = aName, Size = aSize, Finished = aFinished, Started = aFinished.AddSeconds(-aSize), Completed = aCompleted, Manual = !aCompleted, Client = aCompleted ? "Sonarr" : null };
		}

		static string Names(SqliteStore aStore, string aFilter, string aSortKey, bool aDescending, DateTime aOldest = default(DateTime), int aSkip = 0, int aTake = 10)
		{
			int total;
			return string.Join(",", aStore.Downloads(aOldest, aFilter, aSortKey, aDescending, aSkip, aTake, out total).Select(d => d.Name)) + "/" + total;
		}

		[Test]
		public void DownloadsTest()
		{
			var time = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc).AddTicks(1234567);
			using (var store = new SqliteStore(_path, "test", Never))
			{
				Assert.IsTrue(store.HistoryIsNew);
				store.AddDownload(Download("bravo", 20, time.AddMinutes(1)), DateTime.MinValue);
				store.AddDownload(Download("Alpha", 30, time.AddMinutes(2)), DateTime.MinValue);
				store.AddDownload(Download("charlie", 10, time.AddMinutes(3), false), DateTime.MinValue);
				store.AddDownload(new DownloadRecord { NzoId = "XG_1", Name = "delta", Client = "Radarr", Category = "movies", Bot = "bot", Network = "irc.test", Size = 5, Finished = time, Message = "why", Path = "/dl/delta" }, DateTime.MinValue);
			}
			using (var store = new SqliteStore(_path, "test", Never))
			{
				Assert.IsFalse(store.HistoryIsNew);
				Assert.AreEqual("charlie,Alpha,bravo,delta/4", Names(store, "all", "completed", true));
				Assert.AreEqual("Alpha,bravo,charlie,delta/4", Names(store, "all", "name", false));
				Assert.AreEqual("Alpha,bravo,charlie,delta/4", Names(store, "all", "size", true));
				Assert.AreEqual("bravo,charlie/4", Names(store, "all", "name", false, default(DateTime), 1, 2));
				Assert.AreEqual("Alpha,bravo/2", Names(store, "completed", "completed", true));
				Assert.AreEqual("charlie,delta/2", Names(store, "failed", "completed", true));
				Assert.AreEqual("charlie/1", Names(store, "manual", "completed", true));
				foreach (string key in SqliteStore.DownloadSortKeys)
				{
					StringAssert.EndsWith("/4", Names(store, "all", key, true), key);
				}

				int total;
				var delta = store.Downloads(DateTime.MinValue, "all", "completed", false, 0, 1, out total).Single();
				Assert.AreEqual("XG_1|delta|False|Radarr|movies|bot|irc.test|5||False|why|/dl/delta", string.Join("|",
					delta.NzoId, delta.Name, delta.Manual, delta.Client, delta.Category, delta.Bot, delta.Network, delta.Size, delta.Started, delta.Completed, delta.Message, delta.Path));
				Assert.AreEqual(time, delta.Finished);
				Assert.AreEqual(DateTimeKind.Utc, delta.Finished.Kind);

				// past the maximum age: not listed, and gone with the next one
				Assert.AreEqual("charlie,Alpha/2", Names(store, "all", "completed", true, time.AddMinutes(2)));
				store.AddDownload(Download("echo", 1, time.AddMinutes(4)), time.AddMinutes(2));
				Assert.AreEqual(3L, Count(_path, "download"));

				string copy = System.IO.Path.Combine(_dir, "copy.sqlite");
				store.BackupTo(copy);
				Assert.IsNull(SqliteStore.Check(copy));
				Assert.AreEqual(3L, Count(copy, "download"));

				Assert.AreEqual(3, store.ClearDownloads());
				Assert.AreEqual("/0", Names(store, "all", "completed", true));
			}
		}

		[Test]
		public void AStoreFromBeforeTheHistoryTest()
		{
			List<string> before;
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(NewServer("irc.test", 1, 1, 3));
				before = Dump(store);
			}
			Sql(_path, "DROP TABLE download");
			Assert.IsNull(SqliteStore.Check(_path), "a backup from before can be restored");

			using (var store = new SqliteStore(_path, "test", Never))
			{
				Assert.IsTrue(store.HistoryIsNew);
				CollectionAssert.AreEqual(before, Dump(store));
				Assert.AreEqual("/0", Names(store, "all", "completed", true));
			}
			Assert.AreEqual(1L, Sql(_path, "PRAGMA user_version"), "3.4 and 3.5 still open it");
		}

		[Test]
		public void NewerSchemaIsRefusedTest()
		{
			using (new SqliteStore(_path, "test", Never)) {}
			Sql(_path, "PRAGMA user_version = 2");

			Assert.Throws<NotSupportedException>(() => new SqliteStore(_path, "test", Never));
			Assert.AreEqual(2L, Sql(_path, "PRAGMA user_version"));
		}

		[Test]
		public void RoundTripTest()
		{
			List<string> written;
			var transient = new List<string>();
			using (var store = new SqliteStore(_path, "test", Never))
			{
				int seed = 0;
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
							}
							Assert.IsTrue(channel.AddBot(bot));
						}
						Assert.IsTrue(server.AddChannel(channel));
					}
					Assert.IsTrue(store.Servers.Add(server));
				}
				for (int a = 0; a < 2; a++)
				{
					var file = new File("file", 1);
					ModelDump.Fill(file, ref seed);
					Assert.IsTrue(store.Files.Add(file));

					var search = new Search();
					ModelDump.Fill(search, ref seed);
					Assert.IsTrue(store.Searches.Add(search));

					var apiKey = new ApiKey();
					ModelDump.Fill(apiKey, ref seed);
					Assert.IsTrue(store.ApiKeys.Add(apiKey));
				}

				foreach (AObjects root in new AObjects[] { store.Servers, store.Files, store.Searches, store.ApiKeys })
				{
					foreach (var obj in ModelDump.All(root))
					{
						transient.AddRange(ModelDump.TransientFieldsSet(obj));
					}
				}
				written = Dump(store);
			}

			// the test did set them all, or it would prove nothing
			Assert.Greater(transient.Count, 60);
			Assert.IsFalse(written.Any(line => line.Contains("'0'") || line.Contains("'False'") || line.Contains(":0 ") || line.Contains("<null>")), string.Join("\n", written));

			using (var store = new SqliteStore(_path, "test", Never))
			{
				// the same objects with the same values, in the same order
				CollectionAssert.AreEqual(written, Dump(store));

				foreach (AObjects root in new AObjects[] { store.Servers, store.Files, store.Searches, store.ApiKeys })
				{
					foreach (var obj in ModelDump.All(root))
					{
						CollectionAssert.IsEmpty(ModelDump.TransientFieldsSet(obj).ToArray(), "[Transient] fields came back");
						Assert.AreEqual(obj.Parent.Guid, obj.ParentGuid);
					}
				}

				// and the model works on them: lookups, events
				Server server = store.Servers.All.First();
				Channel channel = server.Channels.First();
				Bot bot = channel.Bots.First();
				Assert.AreSame(bot, server.Bot(bot.Name));
				Assert.AreSame(bot.Packets.Last(), bot.Packet(bot.Packets.Last().Id));
				string[] changed = null;
				store.Servers.OnChanged += (aSender, aEventArgs) => changed = aEventArgs.Value2;
				bot.Packets.First().Size = 1;
				bot.Packets.First().Commit();
				CollectionAssert.AreEqual(new[] { "Size" }, changed);
			}
		}

		[Test]
		public void ChangesWithoutCommitTest()
		{
			List<string> expected;
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(NewServer("irc.one", 1, 1, 2));
				store.Files.Add("Some.File.mkv", 1000);
				store.Searches.Add(new Search { Name = "show", Size = 10 });
				store.ApiKeys.Add(new ApiKey { Name = "sonarr", Enabled = true });
				store.Flush();

				// changes nobody calls Commit() for: the store writes them too
				Bot bot = store.Servers.All.First().Channels.First().Bots.First();
				Packet packet = bot.Packets.First();
				packet.Size = 42;
				packet.Name = "Renamed.mkv";
				packet.Enabled = true;
				bot.LastMessage = "queued";
				bot.Connected = true;
				store.Servers.All.First().Channels.First().Topic = "a topic";
				store.Servers.All.First().Port = 7000;
				store.Files.All.First().CurrentSize = 500;
				store.Searches.All.First().Size = 11;
				store.ApiKeys.All.First().SuccessCount = 3;
				store.ApiKeys.All.First().Enabled = false;

				expected = Dump(store);
				store.Flush();

				CollectionAssert.AreEqual(expected, Reload());
			}
		}

		[Test]
		public void AddAndRemoveTest()
		{
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(NewServer("irc.one", 2, 2, 3));
				store.Servers.Add(NewServer("irc.two", 1, 1, 1));
				store.Files.Add("One.mkv", 1);
				store.Files.Add("Two.mkv", 2);
				store.Searches.Add(new Search { Name = "one" });
				store.ApiKeys.Add(new ApiKey { Name = "one" });
				store.Flush();
				Assert.AreEqual(2L, Count(_path, "server"));
				Assert.AreEqual(3L, Count(_path, "channel"));
				Assert.AreEqual(5L, Count(_path, "bot"));
				Assert.AreEqual(13L, Count(_path, "packet"));

				// a removed bot takes its packets, a removed server everything below it
				Server one = store.Servers.Server("irc.one");
				Channel channel = one.Channels.First();
				Bot bot = channel.Bots.First();
				channel.RemoveBot(bot);
				store.Servers.Remove(store.Servers.Server("irc.two"));
				store.Files.Remove(store.Files.All.First());
				store.Searches.Remove(store.Searches.All.First());
				store.ApiKeys.Remove(store.ApiKeys.All.First());
				store.Flush();
				Assert.AreEqual(9L, Count(_path, "packet"));
				Assert.AreEqual(1L, Count(_path, "server"));
				Assert.AreEqual(1L, Count(_path, "file"));
				Assert.AreEqual(0L, Count(_path, "search"));
				Assert.AreEqual(0L, Count(_path, "api_key"));

				// somebody still holding the removed bot does not bring it back
				bot.Name = "ghost";
				bot.Packets.First().Size = 1;
				store.Flush();
				Assert.AreEqual(0L, Sql(_path, "SELECT COUNT(*) FROM bot WHERE guid = '" + bot.Guid + "'"));

				// added and removed in one batch: never written, and its children do not break the batch
				var shortLived = NewServer("irc.short", 1, 1, 2);
				store.Servers.Add(shortLived);
				shortLived.Channels.First().Bots.First().AddPacket(new Packet { Id = 99, Name = "late" });
				store.Servers.Remove(shortLived);

				// removed and added back in one batch: stays, with what changed in between, also a packet
				// removed while it hung nowhere (no event reached the store), and moves to the end as in memory
				Bot again = one.Channels.Last().Bots.First();
				one.Channels.Last().RemoveBot(again);
				again.LastMessage = "back";
				again.RemovePacket(again.Packet(1));
				one.Channels.Last().AddBot(again);

				// a channel that comes with its bots and packets already attached
				var channelWithBots = NewServer("irc.three", 1, 2, 2).Channels.First();
				channelWithBots.Parent.RemoveChannel(channelWithBots);
				one.AddChannel(channelWithBots);

				// a packet moved to another bot
				Packet moved = one.Channels.First().Bots.First().Packets.First();
				moved.Parent.RemovePacket(moved);
				moved.Id = 1000;
				again.AddPacket(moved);

				// in the same order too
				var expected = Dump(store);
				store.Flush();
				CollectionAssert.AreEqual(expected, Reload());
				Assert.AreEqual(0L, Sql(_path, "SELECT COUNT(*) FROM server WHERE name = 'irc.short'"));
				Assert.AreEqual("ok", Sql(_path, "PRAGMA integrity_check"));
				Assert.IsNull(Sql(_path, "PRAGMA foreign_key_check"));
			}
		}

		[Test]
		public void FailedBatchIsKeptTest()
		{
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(NewServer("irc.one", 1, 2, 3));
				store.Flush();
				Bot[] bots = store.Servers.All.First().Channels.First().Bots.ToArray();

				// a batch that can not be written (here the packet table is away) stays queued
				Sql(_path, "ALTER TABLE packet RENAME TO packet_away");
				bots[0].AddPacket(new Packet { Id = 10, Name = "new" });
				bots[0].Packets.First().Size = 7;
				Packet removed = bots[1].Packets.First();
				bots[1].RemovePacket(removed);
				Assert.Throws<InvalidOperationException>(() => store.Flush());

				// what changes meanwhile joins it: added and changed again, removed after a write, added back
				bots[0].Packet(10).Name = "newer";
				bots[1].Packets.Last().Size = 8;
				bots[1].RemovePacket(bots[1].Packets.Last());
				bots[0].Name = "renamed";
				bots[1].AddPacket(removed);

				Sql(_path, "ALTER TABLE packet_away RENAME TO packet");
				var expected = Dump(store);
				store.Flush();
				CollectionAssert.AreEqual(Sorted(expected), Sorted(Reload()));
			}
		}

		[Test]
		public void ChildrenWhileAddingTest()
		{
			// the store copies the children of what is added, on the adding thread, while another thread
			// (an IRC connection, a web request) may add to the same bot
			var bot = new Bot { Name = "bot" };
			var adder = new Thread(() =>
			{
				for (int a = 1; a <= 10000; a++)
				{
					bot.AddPacket(new Packet { Id = a, Name = "p" + a });
				}
			}) { IsBackground = true };
			adder.Start();
			int copies = 0;
			Exception failure = null;
			while (adder.IsAlive && failure == null)
			{
				try
				{
					copies += bot.Children.Length > 0 ? 1 : 0;
				}
				catch (Exception ex)
				{
					failure = ex;
				}
				// as often as a caller would: copying in a tight loop holds the lock nearly all the time,
				// and an unfair lock then starves the adding thread
				Thread.Sleep(1);
			}
			adder.Join();
			Assert.IsNull(failure, "after " + copies + " copies");
			Assert.AreEqual(10000, bot.Children.Length);
		}

		[Test]
		public void MissedParentTest()
		{
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(NewServer("irc.one", 1, 1, 3));
				store.Flush();
				Bot bot = store.Servers.All.First().Channels.First().Bots.First();

				// the bot's row is missing, as if the store had missed its add: its next packet still gets
				// written, with the bot, and so does everything after it
				Sql(_path, "PRAGMA foreign_keys = OFF; DELETE FROM bot WHERE guid = '" + bot.Guid + "'");
				bot.AddPacket(new Packet { Id = 4, Name = "four" });
				store.Flush();

				store.Servers.Add(NewServer("irc.two", 1, 1, 1));
				var expected = Dump(store);
				store.Flush();
				CollectionAssert.AreEqual(expected, Reload());
				Assert.IsNull(Sql(_path, "PRAGMA foreign_key_check"));
			}
		}

		[Test]
		public void WriterThreadTest()
		{
			// without Flush(): the writer thread writes within the batch delay
			using (var store = new SqliteStore(_path, "test", TimeSpan.FromMilliseconds(50)))
			{
				store.Servers.Add(NewServer("irc.one", 1, 1, 5));
				var watch = Stopwatch.StartNew();
				while (Count(_path, "packet") < 5 && watch.Elapsed < TimeSpan.FromSeconds(10))
				{
					Thread.Sleep(20);
				}
				Assert.AreEqual(5L, Count(_path, "packet"));
			}

			// and Dispose() writes what is left
			List<string> expected;
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Server("irc.one").Channels.First().Bots.First().AddPacket(new Packet { Id = 6, Name = "six" });
				store.Files.Add("last.mkv", 1);
				expected = Dump(store);
			}
			CollectionAssert.AreEqual(expected, Reload());
		}

		[Test]
		public void ConcurrentChangesTest()
		{
			// threads that change the model, as IRC threads do, while the writer writes every 10 ms
			List<string> expected;
			using (var store = new SqliteStore(_path, "test", TimeSpan.FromMilliseconds(10)))
			{
				Server server = NewServer("irc.one", 1, 4, 0);
				store.Servers.Add(server);
				Bot[] bots = server.Channels.First().Bots.ToArray();

				var threads = bots.Select((bot, index) => new Thread(() =>
				{
					var random = new Random(index);
					for (int a = 1; a <= 2000; a++)
					{
						bot.AddPacket(new Packet { Id = a, Name = "p" + a, Size = a });
						Packet packet = bot.Packet(random.Next(1, a + 1));
						if (packet != null)
						{
							packet.LastMentioned = DateTime.Now;
							packet.Enabled = random.Next(2) == 0;
						}
						bot.InfoQueueCurrent = a;
						if (a % 10 == 0)
						{
							bot.RemovePacket(bot.Packet(random.Next(1, a + 1)));
						}
					}
				})).ToArray();
				foreach (var thread in threads)
				{
					thread.Start();
				}
				foreach (var thread in threads)
				{
					thread.Join();
				}
				expected = Sorted(Dump(store));
			}
			CollectionAssert.AreEqual(expected, Sorted(Reload()));
		}

		[Test]
		public void CrashBetweenBatchesTest()
		{
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(NewServer("irc.one", 1, 2, 10));
				store.Flush();
				var written = Dump(store);

				// changes not written yet, then the power goes
				store.Servers.Add(NewServer("irc.two", 1, 1, 10));
				store.Servers.Server("irc.one").Channels.First().Bots.First().LastMessage = "lost";
				string copy = System.IO.Path.Combine(_dir, "crash.sqlite");
				CopyAsACrashWould(_path, copy);

				Assert.AreEqual("ok", Sql(copy, "PRAGMA integrity_check"));
				CollectionAssert.AreEqual(written, Reload(copy));
			}
		}

		[Test]
		public void CrashInsideABatchTest()
		{
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(NewServer("irc.one", 1, 2, 10));
				store.Flush();
				var first = Dump(store);
				long firstLength = WalLength(_path);

				store.Servers.Add(NewServer("irc.two", 2, 3, 40));
				foreach (var packet in store.Servers.Server("irc.one").Channels.First().Bots.First().Packets)
				{
					packet.Size = 1;
				}
				store.Flush();
				var second = Dump(store);
				long secondLength = WalLength(_path);
				Assert.Greater(secondLength, firstLength + 4096, "the second batch is in the log");

				// the power goes while the second batch is being written: whatever part of it reached the
				// disk, the file is fine and holds the first batch; once all of it is there, both
				var random = new Random(1);
				var lengths = new List<long> { firstLength, firstLength + 1, firstLength + 32, secondLength - 1 };
				for (int a = 0; a < 6; a++)
				{
					lengths.Add(firstLength + random.Next((int) (secondLength - firstLength)));
				}
				int n = 0;
				foreach (long length in lengths)
				{
					string copy = System.IO.Path.Combine(_dir, "crash" + n++ + ".sqlite");
					CopyAsACrashWould(_path, copy, length);
					Assert.AreEqual("ok", Sql(copy, "PRAGMA integrity_check"), "cut at " + length);
					CollectionAssert.AreEqual(first, Reload(copy), "cut at " + length);
				}

				string whole = System.IO.Path.Combine(_dir, "whole.sqlite");
				CopyAsACrashWould(_path, whole);
				CollectionAssert.AreEqual(second, Reload(whole));
			}
		}

		[Test]
		public void HundredThousandPacketsTest()
		{
			const int bots = 100;
			const int packets = 1000;

			// the same tree built by hand, to tell what the model costs from what the store adds
			long empty = GC.GetTotalMemory(true);
			var watch = Stopwatch.StartNew();
			Server server = NewServer("irc.big", 10, bots / 10, packets);
			long built = watch.ElapsedMilliseconds;
			long builtHeap = GC.GetTotalMemory(true) - empty;

			watch.Restart();
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(server);
				store.Flush();
			}
			long written = watch.ElapsedMilliseconds;
			server = null;

			long before = GC.GetTotalMemory(true);
			long rssBefore = Process.GetCurrentProcess().WorkingSet64;

			watch.Restart();
			using (var store = new SqliteStore(_path, "test", Never))
			{
				long loaded = watch.ElapsedMilliseconds;
				long loadedHeap = GC.GetTotalMemory(true) - before;
				long rssAfter = Process.GetCurrentProcess().WorkingSet64;

				int count = store.Servers.All.Sum(s => s.Channels.Sum(c => c.Bots.Sum(b => b.ChildCount)));
				Assert.AreEqual(bots * packets, count);

				Console.WriteLine("100k packets: built by hand in {0} ms (heap {1} MB), written in {2} ms, loaded in {3} ms (heap {4} MB, RSS +{5} MB), file {6} MB",
					built, builtHeap / 1048576, written, loaded, loadedHeap / 1048576, (rssAfter - rssBefore) / 1048576,
					(new System.IO.FileInfo(_path).Length + WalLength(_path)) / 1048576);

				// generous bounds for a CI runner; the numbers above are what matters
				Assert.Less(loaded, 60000);
				Assert.Less(loadedHeap, builtHeap * 3 / 2, "loading costs about what the model costs");
			}

			// for the real XG in the image (test.yml): the file, closed
			string keep = Environment.GetEnvironmentVariable("XG_TEST_KEEP_SQLITE");
			if (!string.IsNullOrEmpty(keep))
			{
				Assert.IsFalse(System.IO.File.Exists(_path + "-wal"), "the store left its log");
				System.IO.File.Copy(_path, keep, true);
			}
		}
	}
}
