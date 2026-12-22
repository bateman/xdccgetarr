//
//  ShowcaseFeedTest.cs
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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using log4net;
using log4net.Appender;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Newznab;
using XG.Plugin.Webserver.Compat.Nzb;

namespace XG.Test.Plugin.Webserver.Compat
{
	/// <summary>
	/// Showcase items in the RSS feed, and what a grab of one ends in: the NZB of a packet or a 404.
	/// </summary>
	[TestFixture]
	public class ShowcaseFeedTest
	{
		class Provider : ILiveSearchProvider
		{
			public readonly List<string> Asked = new List<string>();
			public Action OnSearch;
			public bool Answered = true;

			public bool Search(string aTitle, int? aSeason, ICollection<string> aCategories, TimeSpan aMaxWait, ICollection<string> aNetworks = null)
			{
				lock (Asked)
				{
					Asked.Add(aTitle + (aSeason.HasValue ? " s" + aSeason : "") + " [" + string.Join(",", aCategories) + "] " + (aNetworks != null ? string.Join(",", aNetworks) : "all"));
				}
				Assert.LessOrEqual(aMaxWait, aNetworks != null ? ShowcaseResolver.Wait : NewznabHandler.LiveSearchWait);
				if (OnSearch != null)
				{
					OnSearch();
				}
				return Answered;
			}
		}

		const string Show = "New.Show.1x04.Titolo.ITA.WEB.DLRip.x264.UBi.mkv";
		const string Film = "New.Film.2025.ITA.BDRip.x264.UBi.mkv";

		CompatTestData _data;
		NewznabHandler _handler;
		Provider _provider;
		string _path;
		DateTime _now;

		[SetUp]
		public void SetUp()
		{
			_data = new CompatTestData();
			_data.Servers.All.First().Connected = true;
			_handler = new NewznabHandler(CompatTestData.IsValidKey);
			_provider = new Provider();
			LiveSearch.Provider = _provider;
			_path = Path.Combine(Path.GetTempPath(), "xg-showcase-" + Guid.NewGuid().ToString("N") + ".json");
			_now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
			Showcases.Current = new Showcases(_path, 7, () => _now);
		}

		[TearDown]
		public void TearDown()
		{
			LiveSearch.Provider = null;
			Showcases.Current = null;
			System.IO.File.Delete(_path);
		}

		void Heard(string aTitle, int aDaysAgo = 0, string aHost = "irc.test", string aNetwork = "test")
		{
			var label = ReleaseLabel.Parse(aTitle, new string[0]);
			Showcases.Current.Heard(ReleaseLabel.JoinEpisode(aTitle), label.Label, label.Query, _now.ToLocalTime().Date.AddDays(-aDaysAgo), new ShowcaseSource { Network = aNetwork, Host = aHost, Channel = "#test", Nick = "Vetrina" });
		}

		NewznabResponse Handle(params string[] aPairs)
		{
			return _handler.Handle(CompatTestData.Query(aPairs.Concat(new[] { "apikey", CompatTestData.ApiKey }).ToArray()), CompatTestData.ApiUrl);
		}

		List<XmlNode> Items(params string[] aPairs)
		{
			var doc = CompatTestData.Xml(Handle(aPairs).Body);
			Assert.IsNull(doc.SelectSingleNode("/error"), doc.OuterXml);
			_total = doc.SelectSingleNode("//*[local-name()='response']/@total").Value;
			return doc.SelectNodes("/rss/channel/item").Cast<XmlNode>().ToList();
		}

		string _total;

		static string Titles(IEnumerable<XmlNode> aItems)
		{
			return string.Join(" ", aItems.Select(i => i.SelectSingleNode("title").InnerText));
		}

		static string Attribute(XmlNode aItem, string aName)
		{
			return string.Join(",", aItem.SelectNodes("*[local-name()='attr'][@name='" + aName + "']/@value").Cast<XmlNode>().Select(n => n.Value));
		}

		static Guid GuidOf(string aTitle)
		{
			return Showcases.GuidOf(ReleaseLabel.KeyOf(aTitle));
		}

		NewznabResponse Get(string aTitle, string aFingerprint = null)
		{
			return Handle("t", "get", "id", GuidOf(aTitle).ToString(), "v", aFingerprint);
		}

		void AssertPacket(Packet aPacket, NewznabResponse aResponse)
		{
			Assert.AreEqual(200, aResponse.StatusCode, System.Text.Encoding.UTF8.GetString(aResponse.Body));
			var nzb = SyntheticNzb.Parse(aResponse.Body);
			Assert.AreEqual(aPacket.Guid, nzb.PacketGuid);
			Assert.AreEqual(aPacket.Name, nzb.Title);
		}

		static void AssertGone(NewznabResponse aResponse)
		{
			Assert.AreEqual(404, aResponse.StatusCode);
			Assert.AreEqual("300", CompatTestData.Xml(aResponse.Body).SelectSingleNode("/error/@code").Value);
		}

		Packet Add(string aName, Int64 aSize = 100, Bot aBot = null)
		{
			var packet = new Packet { Id = 100 + (aBot ?? _data.OnlineBot).Packets.Count(), Name = aName, Size = aSize, LastUpdated = _now };
			(aBot ?? _data.OnlineBot).AddPacket(packet);
			return packet;
		}

		[Test]
		public void FeedTest()
		{
			// packets of 12:01 to 12:06, the items between and after them
			_now = _now.AddSeconds(270);
			Heard(Show, 2);
			var posted = _now.ToLocalTime().Date.AddDays(-2);
			_now = _now.AddMinutes(10);
			Heard(Film);

			var items = Items("t", "tvsearch", "cat", "5000");
			Assert.AreEqual(string.Join(" ", _data.Daily.Name, Show, _data.Episode301.Name, _data.Episode206.Name, _data.Episode205.Name), Titles(items));
			Assert.AreEqual("5", _total);
			var show = items[1];
			Assert.AreEqual("5000", Attribute(show, "category"));
			Assert.AreEqual("0", Attribute(show, "size"), "Prowlarr drops an item without a size");
			Assert.AreEqual("0", show.SelectSingleNode("enclosure/@length").Value);
			Assert.AreEqual(GuidOf(Show).ToString(), show.SelectSingleNode("guid").InnerText);
			// heard two days after it was posted: the end of that day
			Assert.AreEqual(NewznabXml.FormatDate(posted.AddDays(1).AddSeconds(-1)), show.SelectSingleNode("pubDate").InnerText);
			Assert.AreEqual("Showcase Vetrina in #test on irc.test, posted " + posted.ToString("dd'/'MM"), show.SelectSingleNode("description").InnerText);
			string link = show.SelectSingleNode("link").InnerText;
			Assert.AreEqual(CompatTestData.ApiUrl + "?t=get&id=" + GuidOf(Show) + "&v=" + NewznabHandler.Fingerprint(Showcases.Current.Find(GuidOf(Show))) + "&apikey=" + CompatTestData.ApiKey, link);

			items = Items("t", "movie", "cat", "2000");
			Assert.AreEqual(Film + " " + _data.Movie.Name, Titles(items));
			Assert.AreEqual("2000", Attribute(items[0], "category"));
			Assert.AreEqual(NewznabXml.FormatDate(_now), items[0].SelectSingleNode("pubDate").InnerText);

			Assert.AreEqual(8, Items("t", "search").Count);
			Assert.AreEqual(7, Items("t", "search", "cat", "2000,5000").Count);
			Assert.AreEqual(0, Items("t", "music", "cat", "3000").Count);
			CollectionAssert.IsEmpty(_provider.Asked, "a feed asks nobody");
		}

		[Test]
		public void PagesTest()
		{
			for (int a = 0; a < 5; a++)
			{
				_now = _now.AddSeconds(50);
				Heard("Show." + a + ".1x04.mkv");
			}
			string all = Titles(Items("t", "search"));
			Assert.AreEqual("11", _total);
			var pages = new List<string>();
			for (int offset = 0; offset < 12; offset += 3)
			{
				pages.Add(Titles(Items("t", "search", "limit", "3", "offset", offset.ToString())));
				Assert.AreEqual("11", _total);
			}
			Assert.AreEqual(all, string.Join(" ", pages));
		}

		[Test]
		public void TextSearchHasNoItemsTest()
		{
			Heard(Show);
			CollectionAssert.IsEmpty(Items("t", "tvsearch", "q", "New Show", "season", "1", "ep", "4"));
			CollectionAssert.IsEmpty(Items("t", "tvsearch", "season", "1", "ep", "4"));
			CollectionAssert.IsEmpty(Items("t", "search", "q", "New Show"));
			StringAssert.DoesNotContain("New.Show", Titles(Items("t", "tvsearch", "q", "-hdtv")));
		}

		[Test]
		public void OfflineNetworkTest()
		{
			Heard(Show, 0, "irc.away", "away");
			StringAssert.DoesNotContain(Show, Titles(Items("t", "tvsearch")));
			StringAssert.Contains(Show, Titles(Items("t", "tvsearch", "offline", "1")));
			// one connected network of several is enough
			Heard(Show);
			StringAssert.Contains(Show, Titles(Items("t", "tvsearch")));
			_data.Servers.All.First().Connected = false;
			StringAssert.DoesNotContain(Show, Titles(Items("t", "tvsearch")));
		}

		[Test]
		public void KnownPacketIsOneItemTest()
		{
			var second = new Bot { Name = "[XG]Second", Connected = true };
			_data.OnlineBot.Parent.AddBot(second);
			Add("Some.Show.S02E05.720p.HDTV.x264-GRP.mkv", 2000, second);
			Heard("Some.Show.S02.E05.720p.HDTV.x264.GRP.mkv");
			var items = Items("t", "tvsearch");
			Assert.AreEqual("4", _total);
			Assert.AreEqual(4, items.Count);
			var item = items.Single(i => i.SelectSingleNode("title").InnerText.Contains("S02E05"));
			Assert.AreEqual(GuidOf("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv").ToString(), item.SelectSingleNode("guid").InnerText);
			Assert.AreEqual("2000", Attribute(item, "size"));
		}

		[Test]
		public void GetKnownPacketTest()
		{
			Heard("Some.Show.S02.E05.720p.HDTV.x264.GRP.mkv");
			string title = "Some.Show.S02E05.720p.HDTV.x264.GRP.mkv";
			AssertPacket(_data.Episode205, Get(title));
			AssertPacket(_data.Episode205, Get(title, NewznabHandler.Fingerprint(Showcases.Current.Find(GuidOf(title)))));
			AssertGone(Get(title, "000000000000"));
			CollectionAssert.IsEmpty(_provider.Asked, "XG knew the packet");
		}

		[Test]
		public void GetAsksTheNetworksOfTheItemTest()
		{
			Heard("New.Show.S01.E04.ITA.mkv");
			Heard("New.Show.S01.E04.ITA.mkv", 0, "irc.other", "other");
			Packet packet = null;
			_provider.OnSearch = () => packet = Add("New.Show.S01.E04.iTA.mkv", 0);
			var response = Get("New.Show.S01E04.ITA.mkv");
			AssertPacket(packet, response);
			// the words as the bot writes them, up to the episode
			CollectionAssert.AreEqual(new[] { "New.Show.S01.E04 [tv] test,other" }, _provider.Asked);
			AssertPacket(packet, Get("New.Show.S01E04.ITA.mkv"));
			Assert.AreEqual(1, _provider.Asked.Count);
		}

		[Test]
		public void GetNothingFoundTest()
		{
			Heard(Show);
			var response = Get(Show);
			AssertGone(response);
			StringAssert.Contains("No pack found for '" + Show + "' on irc.test", System.Text.Encoding.UTF8.GetString(response.Body));
			StringAssert.DoesNotContain(Show, Titles(Items("t", "tvsearch")), "every network answered: hidden");
			// a grab with the earlier link asks nobody, but finds what came since
			AssertGone(Get(Show));
			Assert.AreEqual(1, _provider.Asked.Count);
			AssertPacket(Add(Show), Get(Show));
			// what no bot lists any more
			_now = _now.AddDays(4);
			AssertGone(Get("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv"));
			AssertGone(Get(Show));
		}

		[Test]
		public void GetWithoutAnswerTest()
		{
			Heard(Show);
			_provider.Answered = false;
			for (int a = 0; a < 3; a++)
			{
				StringAssert.Contains(Show, Titles(Items("t", "tvsearch")));
				AssertGone(Get(Show));
			}
			StringAssert.DoesNotContain(Show, Titles(Items("t", "tvsearch")), "the third time");
			Assert.AreEqual(3, _provider.Asked.Count);
		}

		[Test]
		public void GetOnlyWhatCanDeliverTest()
		{
			// an offline bot, and one that only offers passive DCC: a job of them can not finish
			Heard(Show);
			Add(Show, 100, _data.OfflineBot);
			AssertGone(Get(Show));
			Add(Show);
			_data.OnlineBot.PassiveDccTime = DateTime.Now;
			_data.OnlineBot.Commit();
			AssertGone(Get(Show));
		}

		[Test]
		public void GetLongerNameTest()
		{
			// the showcase leaves out the group
			Heard("New.Show.1x04.ITA.x264.mkv");
			Add("The.New.Show.1x04.ITA.x264-UBi.mkv");
			Add("New.Show.1x05.ITA.x264-UBi.mkv");
			Add("New.Show.1x04.ITA.x264-UBi.avi");
			AssertGone(Get("New.Show.1x04.ITA.x264.mkv"));
			var packet = Add("New.Show.1x04.ITA.x264-UBi.mkv");
			AssertPacket(packet, Get("New.Show.1x04.ITA.x264.mkv"));
			// two releases: which one is not known
			Add("New.Show.1x04.ITA.x264-Other.mkv");
			AssertGone(Get("New.Show.1x04.ITA.x264.mkv"));
		}

		[Test]
		public void GetCutNameTest()
		{
			// the bot cut the group and the extension; the file writes the episode as two words
			Heard("New.Show.S01.E04.ITA.WEB.DLRip.x264.U");
			var packet = Add("New.Show.S01.E04.ITA.WEB-DLRip.x264-NovaRip.mkv");
			AssertPacket(packet, Get("New.Show.S01E04.ITA.WEB.DLRip.x264.U"));
		}

		[Test]
		public void BestCopyTest()
		{
			// the channel of the showcase, then its network, then the newest
			var server = _data.Servers.All.First();
			var otherChannel = new Channel { Name = "#other" };
			server.AddChannel(otherChannel);
			var otherServer = new Server { Name = "irc.other" };
			_data.Servers.Add(otherServer);
			var farChannel = new Channel { Name = "#test" };
			otherServer.AddChannel(farChannel);
			var bots = new[] { farChannel, otherChannel, _data.OnlineBot.Parent }.Select((c, i) =>
			{
				var bot = new Bot { Name = "Copy" + i, Connected = true };
				c.AddBot(bot);
				return bot;
			}).ToList();
			Heard(Show);
			AssertPacket(Add(Show, 1, bots[0]), Get(Show));
			_now = _now.AddMinutes(-1);
			AssertPacket(Add(Show, 2, bots[1]), Get(Show));
			_now = _now.AddMinutes(-1);
			AssertPacket(Add(Show, 3, bots[2]), Get(Show));
			_now = _now.AddMinutes(1);
			AssertPacket(Add(Show, 4), Get(Show));
		}

		[Test]
		public void TwoGrabsAreOneSearchTest()
		{
			Heard(Show);
			_provider.Answered = false;
			_provider.OnSearch = () => Thread.Sleep(500);
			var grabs = Enumerable.Range(0, 3).Select(i => Task.Factory.StartNew(() => Get(Show), TaskCreationOptions.LongRunning)).ToArray();
			Task.WaitAll(grabs);
			foreach (var grab in grabs)
			{
				AssertGone(grab.Result);
			}
			Assert.AreEqual(1, _provider.Asked.Count);
			StringAssert.Contains(Show, Titles(Items("t", "tvsearch")), "one attempt, not three");
		}

		[Test]
		public void EveryGrabIsLoggedTest()
		{
			var appender = new MemoryAppender();
			var logger = (log4net.Repository.Hierarchy.Logger) LogManager.GetLogger(typeof(ShowcaseResolver)).Logger;
			logger.Level = log4net.Core.Level.Info;
			logger.AddAppender(appender);
			logger.Repository.Configured = true;
			try
			{
				Heard(Show);
				Heard("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv");
				Get(Show);
				Get("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv");
				CollectionAssert.AreEqual(new[] { "WARN Showcase: not found test " + Show, "INFO Showcase: resolved test Some.Show.S02E05.720p.HDTV.x264.GRP.mkv" },
					appender.GetEvents().Select(e => e.Level + " " + e.RenderedMessage));
			}
			finally
			{
				logger.RemoveAppender(appender);
			}
		}
	}
}
