//
//  StatsSamplerTest.cs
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
using NUnit.Framework;
using XG.Business.Helper;
using XG.Business.Job;
using XG.DB;
using XG.Model.Domain;

namespace XG.Test.DB.Sqlite
{
	/// <summary>
	/// The samples of the Stats page: what one holds, the DCC bytes counted between two of them, and
	/// how long they are kept.
	/// </summary>
	[TestFixture]
	[Timeout(120000)]
	public class StatsSamplerTest
	{
		static readonly TimeSpan Never = TimeSpan.FromHours(1);
		static readonly DateTime Noon = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

		string _dir;
		string _path;

		[SetUp]
		public void SetUp()
		{
			_dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xg-stats-" + Guid.NewGuid().ToString("N"));
			System.IO.Directory.CreateDirectory(_dir);
			_path = System.IO.Path.Combine(_dir, "xgobjects.sqlite");
			ReceivedBytes.Take();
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

		static Bot NewBot(string aName, bool aConnected, int aPackets)
		{
			var bot = new Bot { Name = aName, Connected = aConnected };
			for (int p = 1; p <= aPackets; p++)
			{
				bot.AddPacket(new Packet { Id = p, Name = aName + "." + p + ".mkv" });
			}
			return bot;
		}

		[Test]
		public void SampleTest()
		{
			using (var store = new SqliteStore(_path, "test", Never))
			{
				// connected, with a bot that sits in two of its channels and one that is offline
				var one = new Server { Name = "irc.one", Enabled = true, Connected = true };
				var a = new Channel { Name = "#a" };
				a.AddBot(NewBot("Bot-1", true, 3));
				a.AddBot(NewBot("Bot-2", false, 1));
				var b = new Channel { Name = "#b" };
				b.AddBot(NewBot("bot-1", true, 2));
				b.AddBot(NewBot("Bot-3", true, 1));
				one.AddChannel(a);
				one.AddChannel(b);
				// enabled, not connected
				var two = new Server { Name = "irc.two", Enabled = true };
				var c = new Channel { Name = "#c" };
				c.AddBot(NewBot("Bot-1", false, 4));
				two.AddChannel(c);
				// disabled: no row of its own, its packets still count
				var off = new Server { Name = "irc.off", Enabled = false };
				var d = new Channel { Name = "#d" };
				d.AddBot(NewBot("Bot-9", false, 5));
				off.AddChannel(d);
				store.Servers.Add(one);
				store.Servers.Add(two);
				store.Servers.Add(off);

				// what the DCC connections read since the sample before
				ReceivedBytes.Add(1000);
				ReceivedBytes.Add(234);
				StatsSampler.Take(store, store.Servers, Noon, null);
				ReceivedBytes.Add(1);
				StatsSampler.Take(store, store.Servers, Noon.AddMinutes(5), null);
				StatsSampler.Take(store, store.Servers, Noon.AddMinutes(10), null);

				var samples = store.Snapshots(Noon, Noon.AddMinutes(10));
				Assert.AreEqual(3, samples.Count);
				CollectionAssert.AreEqual(new[] { 1234L, 1L, 0L }, samples.Select(s => s.BytesReceived).ToArray());
				var first = samples[0];
				Assert.AreEqual(Noon, first.Time);
				Assert.AreEqual(2, first.BotsOnline, "Bot-1 and Bot-3 of irc.one");
				Assert.AreEqual(16, first.Packets);
				CollectionAssert.AreEqual(new[] { "irc.one True", "irc.two False" }, first.Networks.Select(n => n.Name + " " + n.Connected).ToArray());
				CollectionAssert.AreEqual(new[] { one.Guid, two.Guid }, first.Networks.Select(n => n.Server).ToArray());

				// a network that connects is seen by the next sample
				two.Connected = true;
				off.Enabled = true;
				StatsSampler.Take(store, store.Servers, Noon.AddMinutes(15), null);
				CollectionAssert.AreEqual(new[] { "irc.one True", "irc.two True", "irc.off False" },
					store.Snapshots(Noon.AddMinutes(15), Noon.AddMinutes(15)).Single().Networks.Select(n => n.Name + " " + n.Connected).ToArray());
			}
		}

		[Test]
		public void RetentionTest()
		{
			using (var store = new SqliteStore(_path, "test", Never))
			{
				store.Servers.Add(new Server { Name = "irc.one", Enabled = true });
				StatsSampler.Take(store, store.Servers, Noon.AddDays(-3), null);
				StatsSampler.Take(store, store.Servers, Noon.AddDays(-1).AddMinutes(-1), null);
				StatsSampler.Take(store, store.Servers, Noon.AddDays(-1), null);

				// kept: a day back from the new sample, that moment included
				StatsSampler.Take(store, store.Servers, Noon, TimeSpan.FromDays(1));
				CollectionAssert.AreEqual(new[] { Noon.AddDays(-1), Noon },
					store.Snapshots(Noon.AddYears(-1), Noon).Select(s => s.Time).ToArray());
				Assert.AreEqual(2L, (long) Count("snapshot_network"), "the networks of the deleted samples go with them");
			}

			// no retention set yet: nothing is ever deleted
			Assert.IsNull(StatsSampler.Retention);
		}

		[Test]
		public void SampleWhileStoppingTest()
		{
			var store = new SqliteStore(_path, "test", Never);
			store.Dispose();
			ReceivedBytes.Add(10);
			// the sample that comes after the store is closed is dropped, quietly
			Assert.DoesNotThrow(() => StatsSampler.Take(store, new Servers(), Noon, null));
		}

		object Count(string aTable)
		{
			using (var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + _path + ";Pooling=False"))
			{
				connection.Open();
				using (var command = connection.CreateCommand())
				{
					command.CommandText = "SELECT COUNT(*) FROM " + aTable;
					return command.ExecuteScalar();
				}
			}
		}
	}
}
