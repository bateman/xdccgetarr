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
			public readonly List<TimeSpan> Waits = new List<TimeSpan>();

			public bool Search(string aTitle, int? aSeason, ICollection<string> aCategories, TimeSpan aMaxWait, ICollection<string> aNetworks = null)
			{
				lock (Asked)
				{
					Asked.Add(aTitle + (aSeason.HasValue ? " s" + aSeason : "") + " [" + string.Join(",", aCategories) + "] " + (aNetworks != null ? string.Join(",", aNetworks) : "all"));
					Waits.Add(aMaxWait);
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
			Showcases.Current.Heard(ReleaseLabel.JoinEpisode(aTitle), label.Label, _now.ToLocalTime().Date.AddDays(-aDaysAgo), new ShowcaseSource { Network = aNetwork, Host = aHost, Channel = "#test", Nick = "Vetrina", Query = label.Query });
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
			// when XG heard of it, not the day the bot wrote: Sonarr reads no further than an older date
			Assert.AreEqual(NewznabXml.FormatDate(_now.AddMinutes(-10)), show.SelectSingleNode("pubDate").InnerText);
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
			// under the name of the packet, whoever listed it first
			var item = items.Single(i => i.SelectSingleNode("title").InnerText == "Some.Show.S02E05.720p.HDTV.x264-GRP.mkv");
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
			// back, it is newer than what came meanwhile: Sonarr reads the first page only
			_now = _now.AddHours(1);
			Heard("Other.Show.1x01.mkv");
			_now = _now.AddHours(5);
			var first = Items("t", "tvsearch")[0];
			Assert.AreEqual(Show, first.SelectSingleNode("title").InnerText);
			Assert.AreEqual(NewznabXml.FormatDate(_now), first.SelectSingleNode("pubDate").InnerText);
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

		[TestCase("Some.Serial.1x04.ITA.WEB.x264.mkv", "Some.Serial.1x04.ITA.2160p.WEB.x264.mkv")]
		[TestCase("Some.Serial.1x04.ITA.WEB.x264.mkv", "Some.Serial.1x04.ITA.WEB.x264.2160p.mkv")]
		[TestCase("Some.Serial.1x04.ITA.mkv", "Some.Serial.1x04.SUB.ITA.mkv")]
		[TestCase("Some.Serial.Stagione.2.mkv", "Some.Serial.Stagione.2.Episodio.5.mkv")]
		[TestCase("Some.Serial.Stagione.2.ITA.mkv", "Some.Serial.Stagione.2.Episodio.5.ITA.mkv")]
		[TestCase("Alien.ITA.1080p.BluRay.mkv", "Alien.Romulus.2024.ITA.1080p.BluRay.mkv")]
		[TestCase("Big.Show.S05E03.1080p.mkv", "Big.Show.S05E03.S05E04.1080p.CAM.mkv")]
		[TestCase("Big.Show.S05E03.mkv", "Big.Show.S05E03.S05E04.mkv")]
		[TestCase("Some.Serial.Stagione.2.mkv", "Some.Serial.Stagione.2.E05.mkv")]
		[TestCase("Some.Serial.Stagione.2.mkv", "Some.Serial.Stagione.2.Ep05.mkv")]
		[TestCase("Some.Serial.S02.ITA.mkv", "Some.Serial.S02.ITA.E05.mkv")]
		[TestCase("Some.Serial.S02.ITA.mkv", "Some.Serial.S02.ITA.S03.mkv")]
		[TestCase("Big.Show.S05E03.mkv", "Big.Show.S05E03-E04.mkv")]
		[TestCase("Some.Film.2025.ITA.mkv", "Some.Film.2025.ITA.4K.HDR.mkv")]
		[TestCase("Some.Film.2025.ITA.mkv", "Some.Film.2025.ITA.CD1.mkv")]
		// a name without an extension, whose last word is not that of the pack
		[TestCase("Some.Serial.1x04.ITA.1080p", "Some.Serial.1x04.ITA.2160p.WEB.mkv")]
		[TestCase("Some.Serial.1x04.ITA", "Some.Serial.1x04.SUB.ENG.CAM.mkv")]
		[TestCase("Some.Serial.1x04.ITA.WEB.x264.UBi", "Some.Serial.1x04.ITA.WEB.x264-NovaRip.mkv")]
		// cut inside the word of the episode, and a cut name whose only pack is no video
		[TestCase("Some.Serial.1x04v", "Some.Serial.1x05.mkv")]
		[TestCase("Some.Serial.1x04.ITA.U", "Some.Serial.1x04.ITA.UBi.pdf")]
		public void GetOtherReleaseTest(string aTitle, string aPacket)
		{
			Add(aPacket);
			var showcases = Showcases.Current;
			showcases.Heard(aTitle, "tv", null, new ShowcaseSource { Network = "test", Host = "irc.test", Channel = "#test", Nick = "Vetrina", Query = ReleaseLabel.Parse(aTitle, new string[0]).Query });
			AssertGone(Get(aTitle));
			Assert.AreEqual(1, _provider.Asked.Count);
		}

		[Test]
		public void GetAsksBeforeALongerNameTest()
		{
			// a bot has the very one
			Heard("New.Show.1x04.ITA.x264.mkv");
			Add("New.Show.1x04.ITA.x264-UBi.mkv");
			Packet packet = null;
			_provider.OnSearch = () => packet = Add("New.Show.1x04.ITA.x264.mkv");
			var response = Get("New.Show.1x04.ITA.x264.mkv");
			AssertPacket(packet, response);
		}

		[Test]
		public void GetCutNameTest()
		{
			// the bot cut the group and the extension; the file writes the episode as two words
			Heard("New.Show.S01.E04.ITA.WEB.DLRip.x264.U");
			Add("New.Show.S01.E04.ITA.WEB-DLRip.x264-NovaRip.1080p.mkv");
			var packet = Add("New.Show.S01.E04.ITA.WEB-DLRip.x264-UBi.mkv");
			AssertPacket(packet, Get("New.Show.S01E04.ITA.WEB.DLRip.x264.U"));
			Add("New.Show.S01.E04.ITA.WEB-DLRip.x264-UGo.mkv");
			AssertGone(Get("New.Show.S01E04.ITA.WEB.DLRip.x264.U"));
		}

		[Test]
		public void SpellingsOfAnEpisodeAreOneItemTest()
		{
			foreach (string episode in new[] { "S05E03", "S5E3", "5x03", "S005E03" })
			{
				Heard("New.Show." + episode + ".ITA.mkv");
			}
			Assert.AreEqual(1, Showcases.Current.Offered().Count);
			AssertGone(Get("New.Show.5x03.ITA.mkv"));
			AssertGone(Get("New.Show.S5E3.ITA.mkv"));
			CollectionAssert.AreEqual(new[] { "New.Show.S005E03 [tv] test" }, _provider.Asked, "one question, as it was last written");
		}

		[Test]
		public void EachNetworkIsAskedInItsSpellingTest()
		{
			Heard("New.Show.1x04.ITA.mkv");
			Heard("New.Show.S01E04.ITA.mkv", 0, "irc.other", "other");
			Heard("New.Show.1x04.ITA.mkv", 0, "irc.third", "third");
			AssertGone(Get("New.Show.1x04.ITA.mkv"));
			CollectionAssert.AreEqual(new[] { "New.Show.1x04 [tv] test,third", "New.Show.S01E04 [tv] other" }, _provider.Asked);
			Assert.LessOrEqual(_provider.Waits[0], ShowcaseResolver.Wait / 2, "a silent network leaves time for the other");
			Assert.Greater(_provider.Waits[1], ShowcaseResolver.Wait / 2);

			// nobody else is asked once a bot has it
			_now = _now.AddHours(24);
			Packet packet = null;
			_provider.OnSearch = () => packet = Add("New.Show.1x04.ITA.mkv");
			var response = Get("New.Show.1x04.ITA.mkv");
			AssertPacket(packet, response);
			Assert.AreEqual(3, _provider.Asked.Count);
		}

		[Test]
		public void PackThatCameLaterIsNewTest()
		{
			Heard(Show);
			_now = _now.AddDays(1);
			Heard("Other.Show.1x01.mkv");
			_now = _now.AddDays(1);
			Add(Show);
			var items = Items("t", "tvsearch");
			Assert.AreEqual(Show, items[0].SelectSingleNode("title").InnerText);
			Assert.AreEqual(NewznabXml.FormatDate(_now), items[0].SelectSingleNode("pubDate").InnerText);
		}

		[Test]
		public void TooManyGrabsTest()
		{
			// each holds a thread for up to 45 seconds
			using (var asked = new CountdownEvent(ShowcaseResolver.MaxWaiting))
			using (var go = new ManualResetEventSlim())
			{
				_provider.OnSearch = () => { asked.Signal(); go.Wait(); };
				var titles = Enumerable.Range(0, ShowcaseResolver.MaxWaiting + 1).Select(a => "New.Show.1x04." + a + ".mkv").ToList();
				titles.ForEach(t => Heard(t));
				var grabs = titles.Take(ShowcaseResolver.MaxWaiting).Select(t => Task.Factory.StartNew(() => Get(t), TaskCreationOptions.LongRunning)).ToArray();
				try
				{
					Assert.IsTrue(asked.Wait(TimeSpan.FromSeconds(30)));
					AssertGone(Get(titles.Last()));
					Assert.AreEqual(ShowcaseResolver.MaxWaiting, _provider.Asked.Count);
					// a pack XG has needs no wait
					Heard("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv");
					AssertPacket(_data.Episode205, Get("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv"));
				}
				finally
				{
					go.Set();
					Task.WaitAll(grabs);
				}
				StringAssert.Contains(titles.Last(), Titles(Items("t", "tvsearch")), "not hidden");
				_provider.OnSearch = null;
				AssertGone(Get(titles.Last()));
				Assert.AreEqual(ShowcaseResolver.MaxWaiting + 1, _provider.Asked.Count);
			}
		}

		[Test]
		public void DeepPageTest()
		{
			for (int a = 0; a < NewznabHandler.MaxFeedOffset + 10; a++)
			{
				if (a % Showcases.MaxNewPerHour == 0)
				{
					_now = _now.AddHours(1);
				}
				Heard("New.Show.1x04." + a + ".mkv");
			}
			Assert.AreEqual(14, Items("t", "tvsearch", "offset", "10000").Count);
			CollectionAssert.IsEmpty(Items("t", "tvsearch", "offset", "10001"));
			Assert.AreEqual("10014", _total);
			CollectionAssert.IsEmpty(Items("t", "tvsearch", "offset", int.MaxValue.ToString()));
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
