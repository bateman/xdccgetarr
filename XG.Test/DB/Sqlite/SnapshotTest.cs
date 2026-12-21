//
//  SnapshotTest.cs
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
using System.Linq;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using XG.DB;

namespace XG.Test.DB.Sqlite
{
	/// <summary>
	/// The statistics samples of the Stats page: appended every 5 minutes, read by time range.
	/// </summary>
	[TestFixture]
	public class SnapshotTest
	{
		string _dir;
		string _path;

		[SetUp]
		public void SetUp()
		{
			_dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-snapshot-" + Guid.NewGuid().ToString("N"));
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

		static Snapshot Sample(DateTime aTime, long aBytes, params bool[] aConnected)
		{
			var snapshot = new Snapshot { Time = aTime, BytesReceived = aBytes, BotsOnline = (int) (aBytes % 1000), Packets = (int) aBytes * 2 };
			for (int a = 0; a < aConnected.Length; a++)
			{
				snapshot.Networks.Add(new NetworkSnapshot { Server = Networks[a], Name = "irc.net" + a, Connected = aConnected[a] });
			}
			return snapshot;
		}

		static readonly Guid[] Networks = { Guid.NewGuid(), Guid.NewGuid() };

		[Test]
		public void AddAndReadTest()
		{
			var start = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
			using (var store = new SqliteStore(_path, "test", TimeSpan.FromHours(1)))
			{
				Assert.AreEqual(0, store.Snapshots(DateTime.MinValue, DateTime.MaxValue).Count);
				Assert.IsNull(store.FirstSnapshotTime());

				store.AddSnapshot(Sample(start, 100, true, false));
				store.AddSnapshot(Sample(start.AddMinutes(5), 200, true, true));
				// XG was off for an hour: no samples in between
				store.AddSnapshot(Sample(start.AddMinutes(70), 300, false, true));
				// a sample with no network, and one taken as local time with milliseconds
				store.AddSnapshot(Sample(start.AddMinutes(75), 400));
				store.AddSnapshot(Sample(start.AddMinutes(80).AddMilliseconds(999).ToLocalTime(), 500, true));
			}

			using (var store = new SqliteStore(_path, "test", TimeSpan.FromHours(1)))
			{
				var all = store.Snapshots(start, start.AddDays(1));
				Assert.AreEqual(start, store.FirstSnapshotTime());
				CollectionAssert.AreEqual(new long[] { 100, 200, 300, 400, 500 }, all.Select(s => s.BytesReceived).ToArray());
				CollectionAssert.AreEqual(new[] { 0, 5, 70, 75, 80 }, all.Select(s => (int) (s.Time - start).TotalMinutes).ToArray());
				Assert.IsTrue(all.All(s => s.Time.Kind == DateTimeKind.Utc));
				Assert.AreEqual(start.AddMinutes(80), all[4].Time, "kept to the second");
				Assert.AreEqual(200, all[1].BotsOnline);
				Assert.AreEqual(400, all[1].Packets);

				// the timeline of each network
				CollectionAssert.AreEqual(new[] { "irc.net0:True", "irc.net1:False" }, all[0].Networks.Select(n => n.Name + ":" + n.Connected).ToArray());
				CollectionAssert.AreEqual(new[] { Networks[0], Networks[1] }, all[2].Networks.Select(n => n.Server).ToArray());
				Assert.IsFalse(all[2].Networks[0].Connected);
				Assert.AreEqual(0, all[3].Networks.Count);
				Assert.AreEqual(1, all[4].Networks.Count);

				// a range: both ends included
				var some = store.Snapshots(start.AddMinutes(5), start.AddMinutes(75));
				CollectionAssert.AreEqual(new long[] { 200, 300, 400 }, some.Select(s => s.BytesReceived).ToArray());
				Assert.AreEqual(2, some[0].Networks.Count);
				Assert.AreEqual(0, store.Snapshots(start.AddMinutes(10), start.AddMinutes(60)).Count);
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

		[Test]
		public void NetworkKeptOnceTest()
		{
			var start = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
			using (var store = new SqliteStore(_path, "test", TimeSpan.FromHours(1)))
			{
				store.AddSnapshot(Sample(start, 1, true, false));
				store.AddSnapshot(Sample(start.AddMinutes(5), 2, true, true));

				// renamed: every sample shows the name it has now
				var renamed = Sample(start.AddMinutes(10), 3, false);
				renamed.Networks[0].Name = "irc.renamed";
				store.AddSnapshot(renamed);

				var all = store.Snapshots(start, start.AddMinutes(10));
				CollectionAssert.AreEqual(new[] { "irc.renamed:True", "irc.net1:False" }, all[0].Networks.Select(n => n.Name + ":" + n.Connected).ToArray());
				CollectionAssert.AreEqual(new[] { "irc.renamed:False" }, all[2].Networks.Select(n => n.Name + ":" + n.Connected).ToArray());
			}

			// a GUID and a name per network, three integers per network and sample, no rowid
			Assert.AreEqual(2L, Sql(_path, "SELECT COUNT(*) FROM snapshot_server"));
			Assert.AreEqual(5L, Sql(_path, "SELECT COUNT(*) FROM snapshot_network"));
			StringAssert.Contains("WITHOUT ROWID", (string) Sql(_path, "SELECT sql FROM sqlite_master WHERE name = 'snapshot_network'"));
			Assert.IsNull(Sql(_path, "PRAGMA foreign_key_check"));
		}

		[Test]
		public void SizeTest()
		{
			// a month of samples, one every 5 minutes, with 5 networks
			var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
			const int samples = 30 * 24 * 12;
			var networks = Enumerable.Range(0, 5).Select(a => Guid.NewGuid()).ToArray();
			var random = new Random(1);
			using (var store = new SqliteStore(_path, "test", TimeSpan.FromHours(1)))
			{
				long empty = new System.IO.FileInfo(_path).Length;
				for (int a = 0; a < samples; a++)
				{
					var snapshot = new Snapshot
					{
						Time = start.AddMinutes(5 * a),
						BytesReceived = random.Next(0, 2000000000),
						BotsOnline = random.Next(0, 500),
						Packets = random.Next(50000, 200000)
					};
					for (int n = 0; n < networks.Length; n++)
					{
						snapshot.Networks.Add(new NetworkSnapshot { Server = networks[n], Name = "irc.network" + n + ".example", Connected = random.Next(10) > 0 });
					}
					store.AddSnapshot(snapshot);
				}
				Assert.AreEqual(samples, store.Snapshots(start, start.AddDays(31)).Count);
			}
			// the log folded into the file
			Sql(_path, "PRAGMA wal_checkpoint(TRUNCATE)");
			Sql(_path, "VACUUM");
			double year = new System.IO.FileInfo(_path).Length * 365.0 / 30 / 1048576;
			Console.WriteLine("statistics samples, 5 networks: {0:0.0} MB a year", year);
			Assert.Less(year, 15);
		}
	}
}
