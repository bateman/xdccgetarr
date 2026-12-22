//
//  ShowcasesTest.cs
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
using System.IO;
using System.Linq;
using NUnit.Framework;
using XG.Business.Helper;

namespace XG.Test.Business.Helper
{
	[TestFixture]
	public class ShowcasesTest
	{
		const string Title = "Some.Show.1x04.ITA.mkv";

		string _path;
		DateTime _now;
		Showcases _showcases;

		[SetUp]
		public void SetUp()
		{
			_path = Path.Combine(Path.GetTempPath(), "xg-showcase-" + Guid.NewGuid().ToString("N") + ".json");
			_now = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
			_showcases = Open();
		}

		[TearDown]
		public void TearDown()
		{
			File.Delete(_path);
		}

		Showcases Open()
		{
			return new Showcases(_path, 7, () => _now);
		}

		bool Heard(string aTitle, int aDaysAgo = 0, string aNetwork = "lab", string aChannel = "#lab", string aNick = "Vetrina")
		{
			return _showcases.Heard(aTitle, "tv", "Some.Show.1x04", _now.ToLocalTime().Date.AddDays(-aDaysAgo), new ShowcaseSource { Network = aNetwork, Host = "irc." + aNetwork, Channel = aChannel, Nick = aNick });
		}

		[Test]
		public void SameReleaseIsOneItemTest()
		{
			Assert.IsTrue(Heard(Title, 0));
			_now = _now.AddHours(1);
			Assert.IsFalse(Heard("Some Show 1x04 iTA.MKV", 1, "other", "#tv", "Bot"));
			Assert.IsFalse(Heard(Title, 0, "other", "#tv", "Bot2"));

			var item = _showcases.Offered().Single();
			Assert.AreEqual(Title, item.Title);
			Assert.AreEqual(_now.AddHours(-1), item.FirstHeard);
			Assert.AreEqual(_now, item.LastHeard);
			Assert.AreEqual(_now.ToLocalTime().Date.AddDays(-1), item.Posted, "the earliest day");
			// one source a channel, or a pattern of many nicks would make the list grow
			CollectionAssert.AreEqual(new[] { "lab #lab Vetrina", "other #tv Bot2" }, item.Sources.Select(s => s.Network + " " + s.Channel + " " + s.Nick));
			Assert.AreEqual('5', item.Guid.ToString("D")[14], "a version 5 UUID, no packet has one");
		}

		[Test]
		public void RetentionTest()
		{
			Heard(Title, 7);
			Assert.AreEqual(1, _showcases.Offered().Count);
			var guid = _showcases.Offered()[0].Guid;
			_now = _now.AddDays(1);
			CollectionAssert.IsEmpty(_showcases.Offered(), "posted 8 days ago");
			Assert.IsNull(_showcases.Find(guid));
			Assert.IsTrue(_showcases.IsOld(_now.ToLocalTime().Date.AddDays(-8)));
			Assert.IsFalse(_showcases.IsOld(_now.ToLocalTime().Date.AddDays(-7)));
			// a bot that lists it with no date for longer does not make it new again
			Assert.IsFalse(Heard(Title));
			CollectionAssert.IsEmpty(_showcases.Offered());
		}

		[Test]
		public void UnheardTest()
		{
			Heard(Title);
			_now = _now.AddDays(2);
			Heard("Other.Show.1x01.mkv");
			_now = _now.AddDays(1).AddMinutes(1);
			Assert.AreEqual("Other.Show.1x01.mkv", _showcases.Offered().Single().Title, "the bot does not list the other any more");
			_showcases.Save();
			StringAssert.DoesNotContain(Title, File.ReadAllText(_path));
		}

		[Test]
		public void LimitTest()
		{
			for (int a = 0; a < Showcases.MaxItems + 5; a++)
			{
				Heard("Show.1x04." + a + ".mkv");
				_now = _now.AddMilliseconds(1);
			}
			var offered = _showcases.Offered();
			Assert.AreEqual(Showcases.MaxItems, offered.Count);
			Assert.AreEqual("Show.1x04.5.mkv", offered.Last().Title, "the oldest went");
		}

		[Test]
		public void RestartTest()
		{
			Heard(Title, 1);
			var before = _showcases.Offered().Single();
			_showcases.NotFound(before.Guid, false);
			_showcases.Save();
			_now = _now.AddHours(1);

			_showcases = Open();
			var after = _showcases.Offered().Single();
			Assert.AreEqual(before.Guid, after.Guid);
			Assert.AreEqual(before.FirstHeard, after.FirstHeard);
			Assert.AreEqual(DateTimeKind.Utc, after.FirstHeard.Kind);
			Assert.AreEqual(before.Posted, after.Posted);
			Assert.AreEqual("Some.Show.1x04", after.Query);
			Assert.AreEqual("irc.lab", after.Sources.Single().Host);
			Assert.AreEqual(1, after.Attempts);
			Assert.IsFalse(File.Exists(_path + ".tmp"));

			_showcases.NotFound(after.Guid, true);
			_showcases.Save();
			_showcases = Open();
			CollectionAssert.IsEmpty(_showcases.Offered(), "still hidden");
			Assert.IsTrue(_showcases.IsHidden(after.Guid));
		}

		[Test]
		public void SavedWhileListeningTest()
		{
			Heard(Title);
			Assert.IsFalse(File.Exists(_path));
			_now = _now.AddMinutes(5);
			Heard(Title);
			StringAssert.Contains(Title, File.ReadAllText(_path));
		}

		[Test]
		public void BrokenFileTest()
		{
			File.WriteAllText(_path, "[ {");
			CollectionAssert.IsEmpty(Open().Offered());
			File.WriteAllText(_path, "[ null, { \"Title\": \"Some.Show.1x04.mkv\" }, { \"Title\": \"a\", \"Label\": \"tv\", \"Query\": \"a\", \"Sources\": [] } ]");
			CollectionAssert.IsEmpty(Open().Offered());
		}

		[Test]
		public void HiddenTest()
		{
			Heard(Title);
			var guid = _showcases.Offered()[0].Guid;

			// every network answered: a day
			_showcases.NotFound(guid, true);
			CollectionAssert.IsEmpty(_showcases.Offered());
			Assert.IsNotNull(_showcases.Find(guid), "an earlier link still finds it");
			_now = _now.AddHours(24);
			Assert.AreEqual(1, _showcases.Offered().Count);

			// no answer: the third time, for 6 hours
			_showcases.NotFound(guid, false);
			_showcases.NotFound(guid, false);
			Assert.AreEqual(1, _showcases.Offered().Count);
			_showcases.NotFound(guid, false);
			CollectionAssert.IsEmpty(_showcases.Offered());
			_now = _now.AddHours(6);
			Assert.AreEqual(1, _showcases.Offered().Count);

			_showcases.NotFound(guid, true);
			_showcases.Found(guid);
			Assert.AreEqual(1, _showcases.Offered().Count);
		}

		[Test]
		public void DaysTest()
		{
			Assert.AreEqual(7, Showcases.DaysFrom(null));
			Assert.AreEqual(14, Showcases.DaysFrom("14"));
			Assert.AreEqual(7, Showcases.DaysFrom("0"));
			Assert.AreEqual(7, Showcases.DaysFrom("91"));
			Assert.AreEqual(7, Showcases.DaysFrom("a week"));
		}
	}
}
