//
//  NewznabApi.cs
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
using System.Linq;
using System.Xml;
using NUnit.Framework;
using XG.Plugin.Webserver.Compat.Newznab;
using XG.Plugin.Webserver.Compat.Nzb;

namespace XG.Test.Plugin.Webserver.Compat
{
	[TestFixture]
	public class NewznabApi
	{
		CompatTestData _data;
		NewznabHandler _handler;

		[SetUp]
		public void SetUp()
		{
			_data = new CompatTestData();
			_handler = new NewznabHandler(CompatTestData.IsValidKey);
		}

		NewznabResponse Handle(params string[] aPairs)
		{
			return _handler.Handle(CompatTestData.Query(aPairs), CompatTestData.ApiUrl);
		}

		XmlDocument Search(params string[] aPairs)
		{
			var pairs = new List<string>(aPairs) { "apikey", CompatTestData.ApiKey };
			var response = Handle(pairs.ToArray());
			Assert.AreEqual(NewznabXml.ContentType, response.ContentType);
			var doc = CompatTestData.Xml(response.Body);
			Assert.IsNull(doc.SelectSingleNode("/error"), "unexpected error: " + doc.OuterXml);
			return doc;
		}

		static List<string> Titles(XmlDocument aDoc)
		{
			return aDoc.SelectNodes("/rss/channel/item/title").Cast<XmlNode>().Select(n => n.InnerText).ToList();
		}

		static List<string> Categories(XmlDocument aDoc)
		{
			return aDoc.SelectNodes("/rss/channel/item/newznab:attr[@name='category']/@value", CompatTestData.Namespaces(aDoc)).Cast<XmlNode>().Select(n => n.Value).Distinct().ToList();
		}

		static void AssertError(NewznabResponse aResponse, int aCode)
		{
			var error = CompatTestData.Xml(aResponse.Body).SelectSingleNode("/error");
			Assert.IsNotNull(error, "expected an error");
			Assert.AreEqual(aCode.ToString(), error.Attributes["code"].Value);
			Assert.IsNotNull(error.Attributes["description"]);
		}

		[Test]
		public void CapabilitiesTest()
		{
			var doc = Search("t", "caps");
			Assert.AreEqual("yes", doc.SelectSingleNode("/caps/searching/search/@available").Value);
			Assert.AreEqual("q", doc.SelectSingleNode("/caps/searching/search/@supportedParams").Value);
			Assert.AreEqual("q,season,ep", doc.SelectSingleNode("/caps/searching/tv-search/@supportedParams").Value);
			Assert.AreEqual("q", doc.SelectSingleNode("/caps/searching/movie-search/@supportedParams").Value);
			// Lidarr searches with t=music only when q, artist and album are all named
			Assert.AreEqual("yes", doc.SelectSingleNode("/caps/searching/audio-search/@available").Value);
			Assert.AreEqual("q,artist,album", doc.SelectSingleNode("/caps/searching/audio-search/@supportedParams").Value);
			Assert.AreEqual("no", doc.SelectSingleNode("/caps/searching/book-search/@available").Value);
			Assert.AreEqual("100", doc.SelectSingleNode("/caps/limits/@max").Value);

			// Prowlarr syncs an indexer to Lidarr only with one of its categories (3000)
			var categories = doc.SelectNodes("/caps/categories/category/@id").Cast<XmlNode>().Select(n => n.Value).ToList();
			CollectionAssert.AreEqual(new[] { "2000", "3000", "5000", "8000" }, categories);
			Assert.AreEqual("Audio", doc.SelectSingleNode("/caps/categories/category[@id='3000']/@name").Value);
		}

		[Test]
		public void AuthenticationTest()
		{
			AssertError(Handle("t", "caps"), NewznabException.IncorrectCredentials);
			AssertError(Handle("t", "search", "q", "some", "apikey", "wrong"), NewznabException.IncorrectCredentials);
			AssertError(Handle("t", "get", "id", _data.Movie.Guid.ToString(), "apikey", Guid.NewGuid().ToString()), NewznabException.IncorrectCredentials);
		}

		[Test]
		public void ProtocolErrorTest()
		{
			AssertError(Handle("apikey", CompatTestData.ApiKey), NewznabException.MissingParameter);
			AssertError(Handle("t", "register", "apikey", CompatTestData.ApiKey), NewznabException.NoSuchFunction);
			AssertError(Handle("t", "search", "q", "some", "limit", "many", "apikey", CompatTestData.ApiKey), NewznabException.IncorrectParameter);
			AssertError(Handle("t", "tvsearch", "q", "some", "season", "x", "apikey", CompatTestData.ApiKey), NewznabException.IncorrectParameter);
		}

		[Test]
		public void AccentAndApostropheInsensitiveSearchTest()
		{
			var cafe = new XG.Model.Domain.Packet { Id = 20, Name = "Café.Déjà.Vu.S01E02.720p.mkv", Size = 100 };
			var quotes = new XG.Model.Domain.Packet { Id = 21, Name = "It's.Someone's.Show.S01E03.720p.mkv", Size = 100 };
			_data.OnlineBot.AddPacket(cafe);
			_data.OnlineBot.AddPacket(quotes);

			foreach (string query in new[] { "Cafe Deja Vu", "Café Déjà Vu", "cafe deja vu s01e02" })
			{
				Assert.AreEqual(new[] { cafe.Name }, Titles(Search("t", "search", "q", query)).ToArray(), query);
			}
			foreach (string query in new[] { "Its Someones Show", "It's Someone's Show" })
			{
				Assert.AreEqual(new[] { quotes.Name }, Titles(Search("t", "search", "q", query)).ToArray(), query);
			}
		}

		[Test]
		public void ElidedArticleSearchTest()
		{
			// Radarr writes L'esorcista II - L'eretico as "lesorcista ii leretico", the bots keep the words apart
			var split = new XG.Model.Domain.Packet { Id = 22, Name = "L.Esorcista.II.L.Eretico.1977.iTALiAN.BDRip.x264-LAB.mkv", Size = 100 };
			var lake = new XG.Model.Domain.Packet { Id = 23, Name = "Il.Lago.Nero.2010.iTALiAN.mkv", Size = 100 };
			_data.OnlineBot.AddPacket(split);
			_data.OnlineBot.AddPacket(lake);

			foreach (string query in new[] { "lesorcista ii leretico 1977", "L'esorcista II L'eretico", "esorcista eretico" })
			{
				Assert.AreEqual(new[] { split.Name }, Titles(Search("t", "movie", "q", query)).ToArray(), query);
			}
			// a word that only looks like a joint still matches itself
			Assert.AreEqual(new[] { lake.Name }, Titles(Search("t", "movie", "q", "il lago nero")).ToArray());
		}

		[Test]
		public void PassiveBotsHiddenUnlessSupportedTest()
		{
			try
			{
				_data.OnlineBot.PassiveDccTime = DateTime.Now;
				_data.OnlineBot.Commit();
				Assert.IsEmpty(Titles(Search("t", "search", "q", "Some Movie 2024")), "XG can not download from this bot");

				XG.Business.Helper.PassiveDcc.Configure("50000-50004", null, "127.0.0.1", null);
				Assert.AreEqual(new[] { _data.Movie.Name }, Titles(Search("t", "search", "q", "Some Movie 2024")).ToArray());
			}
			finally
			{
				XG.Business.Helper.PassiveDcc.Configure(null, null, null, null);
			}
		}

		[Test]
		public void GenericSearchTest()
		{
			var doc = Search("t", "search", "q", "Some Movie 2024");
			CollectionAssert.AreEqual(new[] { _data.Movie.Name }, Titles(doc));
			// no requested category: neutral fallback instead of a guess
			CollectionAssert.AreEqual(new[] { "8000" }, Categories(doc));

			var item = doc.SelectSingleNode("/rss/channel/item");
			Assert.AreEqual(_data.Movie.Guid.ToString(), item.SelectSingleNode("guid").InnerText);
			Assert.AreEqual("false", item.SelectSingleNode("guid/@isPermaLink").Value);
			Assert.AreEqual("1000", item.SelectSingleNode("enclosure/@length").Value);
			Assert.AreEqual(SyntheticNzb.ContentType, item.SelectSingleNode("enclosure/@type").Value);
			Assert.AreEqual("1000", item.SelectSingleNode("newznab:attr[@name='size']/@value", CompatTestData.Namespaces(doc)).Value);
			Assert.AreEqual("Thu, 01 Jan 2026 12:01:00 +0000", item.SelectSingleNode("pubDate").InnerText);

			string link = item.SelectSingleNode("link").InnerText;
			Assert.AreEqual(link, item.SelectSingleNode("enclosure/@url").Value);
			StringAssert.StartsWith(CompatTestData.ApiUrl + "?t=get&id=" + _data.Movie.Guid, link);
			StringAssert.Contains("&v=" + NewznabHandler.Fingerprint(_data.Movie), link);
			StringAssert.EndsWith("&apikey=" + CompatTestData.ApiKey, link);
		}

		[Test]
		public void CategoryFromRequestTest()
		{
			CollectionAssert.AreEqual(new[] { "2000" }, Categories(Search("t", "search", "q", "some movie", "cat", "2000,2040")));
			CollectionAssert.AreEqual(new[] { "5000" }, Categories(Search("t", "search", "q", "some movie", "cat", "5030,5040")));
			CollectionAssert.AreEqual(new[] { "2000", "5000" }, Categories(Search("t", "search", "q", "some movie", "cat", "2000,5000")));
			CollectionAssert.AreEqual(new[] { "8000" }, Categories(Search("t", "search", "q", "some movie", "cat", "7000")));
			_data.AddMusic();
			CollectionAssert.AreEqual(new[] { "3000" }, Categories(Search("t", "search", "q", "some band", "cat", "3000")));
			CollectionAssert.AreEqual(new[] { "3000" }, Categories(Search("t", "search", "q", "some band", "cat", "3010,3040")));
			CollectionAssert.AreEqual(new[] { "3000" }, Categories(Search("t", "music", "q", "some band", "cat", "5000")));
			CollectionAssert.AreEqual(new[] { "2000" }, Categories(Search("t", "movie", "q", "some movie", "cat", "5000")));
			CollectionAssert.AreEqual(new[] { "5000" }, Categories(Search("t", "tvsearch", "q", "some show")));
		}

		// the categories of the item titled aTitle
		static List<string> CategoriesOf(XmlDocument aDoc, string aTitle)
		{
			var item = aDoc.SelectNodes("/rss/channel/item").Cast<XmlNode>().Single(i => i.SelectSingleNode("title").InnerText == aTitle);
			return item.SelectNodes("newznab:attr[@name='category']/@value", CompatTestData.Namespaces(aDoc)).Cast<XmlNode>().Select(n => n.Value).ToList();
		}

		[Test]
		public void MusicArtistAlbumTest()
		{
			// as Lidarr asks: an empty q, then the artist and the album
			_data.AddMusic();
			var doc = Search("t", "music", "cat", "3000,3010,3030,3040", "extended", "1", "offset", "0", "limit", "100", "q", "", "artist", "Some Band", "album", "Some Album");
			CollectionAssert.AreEqual(new[] { _data.Album.Name }, Titles(doc), "every word required, no music video");
			CollectionAssert.AreEqual(new[] { "3000" }, Categories(doc));

			// no match without a word of the album
			CollectionAssert.IsEmpty(Titles(Search("t", "music", "artist", "Some Band", "album", "Other Album")));
		}

		[Test]
		public void MusicSelfTitledTest()
		{
			// Lidarr adds the year to a self-titled album; release names may not have one
			_data.AddMusic();
			var request = NewznabRequest.Parse(CompatTestData.Query("t", "music", "q", "", "artist", "Mono Lake", "album", "Mono Lake", "year", "2018"));
			CollectionAssert.AreEqual(new[] { "Mono", "Lake" }, request.Title, "asked once");
			CollectionAssert.AreEqual(new[] { _data.SelfTitled.Name }, Titles(Search("t", "music", "q", "", "artist", "Mono Lake", "album", "Mono Lake", "year", "2018")));
			// label, genre and track are accepted and left out too
			CollectionAssert.AreEqual(new[] { _data.SelfTitled.Name }, Titles(Search("t", "music", "artist", "Mono Lake", "label", "Nowhere", "genre", "Rock", "track", "Lake")));
		}

		[Test]
		public void MusicArtistOnlyTest()
		{
			_data.AddMusic();
			var doc = Search("t", "music", "q", "", "artist", "Some Band");
			CollectionAssert.AreEquivalent(new[] { _data.Album.Name, _data.Song.Name }, Titles(doc));
			// a dash in a name is no exclusion
			var request = NewznabRequest.Parse(CompatTestData.Query("t", "music", "artist", "-M-", "album", "Le Tour"));
			CollectionAssert.IsEmpty(request.Excluded);
			CollectionAssert.AreEqual(new[] { "-M-", "Le", "Tour" }, request.Title);
		}

		[Test]
		public void MusicRssTest()
		{
			// Lidarr's RSS sync, and its test: t=music without artist, album or q, no videos
			_data.AddMusic();
			Assert.IsTrue(NewznabRequest.Parse(CompatTestData.Query("t", "music", "q", "")).IsRecent);
			var doc = Search("t", "music", "cat", "3000,3010,3030,3040", "extended", "1", "offset", "0", "limit", "100");
			CollectionAssert.AreEqual(new[] { _data.Song.Name, _data.SelfTitled.Name, _data.Album.Name }, Titles(doc));
			Assert.AreEqual("3", doc.SelectSingleNode("/rss/channel/newznab:response/@total", CompatTestData.Namespaces(doc)).Value, "left out by the index, a page is full");
		}

		[Test]
		public void MusicTextSearchTest()
		{
			// Lidarr's second tier, and Prowlarr without audio-search: t=search in 3000 with artist and album as q
			_data.AddMusic();
			var doc = Search("t", "search", "cat", "3000,3010,3030,3040", "extended", "1", "q", "Some Band Some Album");
			CollectionAssert.AreEqual(new[] { _data.Album.Name }, Titles(doc));
			CollectionAssert.AreEqual(new[] { "3000" }, Categories(doc));
		}

		[Test]
		public void KindExclusionTest()
		{
			_data.AddMusic();
			// no song for Sonarr or Radarr, an archive may be anything
			CollectionAssert.AreEquivalent(new[] { _data.Album.Name, _data.MusicVideo.Name }, Titles(Search("t", "tvsearch", "q", "some band")));
			CollectionAssert.AreEquivalent(new[] { _data.Album.Name, _data.MusicVideo.Name }, Titles(Search("t", "movie", "q", "some band")));
			CollectionAssert.AreEquivalent(new[] { _data.Album.Name, _data.MusicVideo.Name }, Titles(Search("t", "search", "q", "some band", "cat", "2000,5000")));
			// no video for Lidarr
			CollectionAssert.AreEquivalent(new[] { _data.Album.Name, _data.Song.Name }, Titles(Search("t", "music", "q", "some band")));
			// Other leaves nothing out
			var doc = Search("t", "search", "q", "some band");
			CollectionAssert.AreEquivalent(new[] { _data.Album.Name, _data.Song.Name, _data.MusicVideo.Name }, Titles(doc));
			CollectionAssert.AreEqual(new[] { "8000" }, Categories(doc));
		}

		[Test]
		public void MixedCategoriesTest()
		{
			_data.AddMusic();
			var doc = Search("t", "search", "q", "some band", "cat", "5000,3000,2000");
			CollectionAssert.AreEquivalent(new[] { _data.Album.Name, _data.Song.Name, _data.MusicVideo.Name }, Titles(doc));
			CollectionAssert.AreEqual(new[] { "2000", "5000" }, CategoriesOf(doc, _data.MusicVideo.Name));
			CollectionAssert.AreEqual(new[] { "3000" }, CategoriesOf(doc, _data.Song.Name));
			CollectionAssert.AreEqual(new[] { "2000", "3000", "5000" }, CategoriesOf(doc, _data.Album.Name));
		}

		[Test]
		public void PacketKindTest()
		{
			Assert.AreEqual("audio", XG.Plugin.Webserver.Search.Packets.KindOf("a.FLAC"));
			Assert.AreEqual("audio", XG.Plugin.Webserver.Search.Packets.KindOf("Some.Band-Song.mp3"));
			Assert.AreEqual("video", XG.Plugin.Webserver.Search.Packets.KindOf("a.flac.mkv"));
			Assert.AreEqual("archive", XG.Plugin.Webserver.Search.Packets.KindOf("Album.mp3.zip"));
			Assert.AreEqual("archive", XG.Plugin.Webserver.Search.Packets.KindOf("Album.7z"));
			Assert.AreEqual("audio", XG.Plugin.Webserver.Search.Packets.KindOf("Album.aac"));
			Assert.AreEqual("audio", XG.Plugin.Webserver.Search.Packets.KindOf("Album.DSF"));
			Assert.AreEqual("video", XG.Plugin.Webserver.Search.Packets.KindOf("Movie.vob"));
			Assert.AreEqual("video", XG.Plugin.Webserver.Search.Packets.KindOf("Movie.rmvb"));
			Assert.AreEqual("other", XG.Plugin.Webserver.Search.Packets.KindOf("Album.part1.r00"));
			Assert.AreEqual("other", XG.Plugin.Webserver.Search.Packets.KindOf("no extension"));
			Assert.AreEqual("other", XG.Plugin.Webserver.Search.Packets.KindOf(null));
		}

		[Test]
		public void MovieSearchTest()
		{
			var doc = Search("t", "movie", "q", "Some Movie 2024");
			CollectionAssert.AreEqual(new[] { _data.Movie.Name }, Titles(doc));
		}

		[Test]
		public void TvSearchEpisodeTest()
		{
			var doc = Search("t", "tvsearch", "q", "Some Show", "season", "2", "ep", "5");
			CollectionAssert.AreEqual(new[] { _data.Episode205.Name }, Titles(doc));
		}

		[Test]
		public void TvSearchSeasonTest()
		{
			var doc = Search("t", "tvsearch", "q", "Some Show", "season", "2");
			CollectionAssert.AreEquivalent(new[] { _data.Episode205.Name, _data.Episode206.Name }, Titles(doc));
		}

		[Test]
		public void TvSearchNumberXNumberTest()
		{
			// many non-English release names write S02E05 as 2x05 or 02x05
			var bot = new XG.Model.Domain.Bot { Name = "[XG]Ita", Connected = true };
			_data.Servers.All.First().Channels.First().AddBot(bot);
			string e205 = AddPacket(bot, 1, "Altro.Show.2x05.ITA.WEB-DL.1080p.mkv");
			string e206 = AddPacket(bot, 2, "Altro.Show.02x06.ITA.WEB-DL.1080p.mkv");
			string e110 = AddPacket(bot, 3, "Altro.Show.1x10.ITA.WEB-DL.1080p.mkv");
			string e1001 = AddPacket(bot, 4, "Altro.Show.10x01.ITA.WEB-DL.1080p.mkv");

			CollectionAssert.AreEqual(new[] { e205 }, Titles(Search("t", "tvsearch", "q", "Altro Show", "season", "2", "ep", "5")));
			CollectionAssert.AreEqual(new[] { e206 }, Titles(Search("t", "tvsearch", "q", "Altro Show", "season", "2", "ep", "6")));
			CollectionAssert.AreEquivalent(new[] { e205, e206 }, Titles(Search("t", "tvsearch", "q", "Altro Show", "season", "2")));

			// season 1 is not season 10, and the other way round
			CollectionAssert.AreEqual(new[] { e110 }, Titles(Search("t", "tvsearch", "q", "Altro Show", "season", "1")));
			CollectionAssert.AreEqual(new[] { e1001 }, Titles(Search("t", "tvsearch", "q", "Altro Show", "season", "10")));
			CollectionAssert.AreEqual(new[] { e110 }, Titles(Search("t", "tvsearch", "q", "Altro Show", "season", "1", "ep", "10")));
			CollectionAssert.AreEqual(new[] { e1001 }, Titles(Search("t", "tvsearch", "q", "Altro Show", "season", "10", "ep", "1")));

			// the S02E05 spelling is still found next to them
			CollectionAssert.AreEqual(new[] { _data.Episode205.Name }, Titles(Search("t", "tvsearch", "q", "Some Show", "season", "2", "ep", "5")));
		}

		static string AddPacket(XG.Model.Domain.Bot aBot, int aId, string aName)
		{
			aBot.AddPacket(new XG.Model.Domain.Packet { Id = aId, Name = aName, Size = 100, LastMentioned = DateTime.UtcNow });
			return aName;
		}

		[Test]
		public void TvSearchDailyTest()
		{
			var doc = Search("t", "tvsearch", "q", "Daily Show", "season", "2024", "ep", "05/12");
			CollectionAssert.AreEqual(new[] { _data.Daily.Name }, Titles(doc));
		}

		[Test]
		public void QueryNormalizationTest()
		{
			// punctuation and separators are treated like the indexed packet names
			CollectionAssert.AreEqual(new[] { _data.Episode205.Name }, Titles(Search("t", "search", "q", "Some-Show: s02e05!")));
			CollectionAssert.AreEqual(new[] { _data.Special.Name }, Titles(Search("t", "search", "q", "tom jerry special")));
		}

		[Test]
		public void ExclusionTest()
		{
			var doc = Search("t", "search", "q", "some show -s02e05");
			CollectionAssert.AreEquivalent(new[] { _data.Episode206.Name, _data.Episode301.Name }, Titles(doc));
		}

		[Test]
		public void RecentTest()
		{
			// no query: newest packets of online bots, used by the Prowlarr test and RSS sync
			var doc = Search("t", "search");
			var titles = Titles(doc);
			Assert.AreEqual(6, titles.Count);
			Assert.AreEqual(_data.Special.Name, titles.First());
			Assert.AreEqual(_data.Movie.Name, titles.Last());
			Assert.AreEqual("6", doc.SelectSingleNode("/rss/channel/newznab:response/@total", CompatTestData.Namespaces(doc)).Value);

		}

		[Test]
		public void FeedLabelTest()
		{
			// no search says what is wanted, so each packet is what its name says
			_data.AddMusic();
			var doc = Search("t", "tvsearch", "cat", "5000");
			CollectionAssert.AreEqual(new[] { _data.Daily.Name, _data.Episode301.Name, _data.Episode206.Name, _data.Episode205.Name }, Titles(doc));
			CollectionAssert.AreEqual(new[] { "5000" }, Categories(doc));
			Assert.AreEqual("4", doc.SelectSingleNode("/rss/channel/newznab:response/@total", CompatTestData.Namespaces(doc)).Value);

			doc = Search("t", "movie", "cat", "2000");
			CollectionAssert.AreEqual(new[] { _data.MusicVideo.Name, _data.Movie.Name }, Titles(doc));
			CollectionAssert.AreEqual(new[] { "2000" }, Categories(doc));
			CollectionAssert.AreEqual(new[] { "5000" }, Categories(Search("t", "search", "cat", "5030,5040")));

			// one category each, not every one of the request
			doc = Search("t", "search", "cat", "2000,5000,3000");
			CollectionAssert.AreEqual(new[] { "5000" }, CategoriesOf(doc, _data.Episode205.Name));
			CollectionAssert.AreEqual(new[] { "2000" }, CategoriesOf(doc, _data.Movie.Name));
			CollectionAssert.AreEqual(new[] { "3000" }, CategoriesOf(doc, _data.Song.Name));
			CollectionAssert.AreEqual(new[] { "3000" }, CategoriesOf(doc, _data.Album.Name), "most albums are archives");
			CollectionAssert.DoesNotContain(Titles(doc), _data.Special.Name);

			// without a category everything, as the test of Prowlarr asks
			doc = Search("t", "search");
			Assert.AreEqual(10, Titles(doc).Count);
			CollectionAssert.AreEqual(new[] { "8000" }, CategoriesOf(doc, _data.Special.Name));
			CollectionAssert.AreEqual(new[] { "8000" }, CategoriesOf(doc, _data.Album.Name));
			CollectionAssert.AreEqual(new[] { "2000" }, CategoriesOf(doc, _data.Movie.Name));
		}

		[Test]
		public void TextWithoutWordsIsNoFeedTest()
		{
			// q is there, so the answer is that of a search: labelled by the request
			var doc = Search("t", "tvsearch", "q", "-hdtv");
			CollectionAssert.AreEqual(new[] { _data.Special.Name, _data.Daily.Name, _data.Movie.Name }, Titles(doc));
			CollectionAssert.AreEqual(new[] { "5000" }, Categories(doc));
			Assert.AreEqual(6, Titles(Search("t", "movie", "q", "???")).Count);
		}

		[Test]
		public void OfflineBotTest()
		{
			CollectionAssert.AreEqual(new[] { _data.Movie.Name }, Titles(Search("t", "search", "q", "some movie")));
			CollectionAssert.AreEquivalent(new[] { _data.Movie.Name, _data.OfflineMovie.Name }, Titles(Search("t", "search", "q", "some movie", "offline", "1")));
		}

		[Test]
		public void PaginationTest()
		{
			var doc = Search("t", "search", "limit", "2", "offset", "1");
			var titles = Titles(doc);
			CollectionAssert.AreEqual(new[] { _data.Daily.Name, _data.Episode301.Name }, titles);
			var response = doc.SelectSingleNode("/rss/channel/newznab:response", CompatTestData.Namespaces(doc));
			Assert.AreEqual("1", response.Attributes["offset"].Value);
			Assert.AreEqual("6", response.Attributes["total"].Value);

			doc = Search("t", "search", "limit", "2", "offset", "6");
			Assert.AreEqual(0, Titles(doc).Count);

			// limits above the advertised maximum are capped
			doc = Search("t", "search", "limit", "5000");
			Assert.AreEqual(6, Titles(doc).Count);
		}

		[Test]
		public void XmlEscapingTest()
		{
			var doc = Search("t", "search", "q", "tom");
			CollectionAssert.AreEqual(new[] { "Tom & Jerry <Special> \"Quoted\".mkv" }, Titles(doc));
		}

		[Test]
		public void GetTest()
		{
			var response = Handle("t", "get", "id", _data.Episode205.Guid.ToString(), "v", NewznabHandler.Fingerprint(_data.Episode205), "apikey", CompatTestData.ApiKey);
			Assert.AreEqual(SyntheticNzb.ContentType, response.ContentType);
			StringAssert.EndsWith(".nzb", response.FileName);

			// valid xml with a file entry, as the *Arr nzb validation requires
			var doc = CompatTestData.Xml(response.Body);
			var manager = new XmlNamespaceManager(doc.NameTable);
			manager.AddNamespace("nzb", SyntheticNzb.Namespace);
			Assert.IsNotNull(doc.SelectSingleNode("/nzb:nzb/nzb:file", manager));

			var nzb = SyntheticNzb.Parse(response.Body);
			Assert.AreEqual(_data.Episode205.Guid, nzb.PacketGuid);
			Assert.AreEqual(_data.Episode205.Name, nzb.Title);
			Assert.AreEqual(2000, nzb.Size);
		}

		[Test]
		public void GetErrorTest()
		{
			AssertError(Handle("t", "get", "apikey", CompatTestData.ApiKey), NewznabException.MissingParameter);
			AssertError(Handle("t", "get", "id", "../../etc/passwd", "apikey", CompatTestData.ApiKey), NewznabException.IncorrectParameter);
			var gone = Handle("t", "get", "id", Guid.NewGuid().ToString(), "apikey", CompatTestData.ApiKey);
			AssertError(gone, NewznabException.NoSuchItem);
			Assert.AreEqual(404, gone.StatusCode, "Prowlarr takes an error in a 200 for a broken indexer");
			Assert.AreEqual(200, Handle("t", "get", "apikey", CompatTestData.ApiKey).StatusCode);
			Assert.AreEqual(200, Handle("t", "get", "id", _data.Movie.Guid.ToString(), "apikey", CompatTestData.ApiKey).StatusCode);
		}

		[Test]
		public void BotAppearingAfterStartupTest()
		{
			// like the IRC parser: a new bot gets its first packet before it is attached to the channel
			var bot = new XG.Model.Domain.Bot { Name = "[XG]Late", Connected = true };
			var first = new XG.Model.Domain.Packet { Id = 1, Name = "", LastMentioned = DateTime.UtcNow };
			bot.AddPacket(first);
			_data.Servers.All.First().Channels.First().AddBot(bot);
			first.Name = "Late.Arrival.S01E01.mkv";
			first.Size = 100;
			first.Commit();

			var second = new XG.Model.Domain.Packet { Id = 2, Name = "Late.Arrival.S01E02.mkv", Size = 100, LastMentioned = DateTime.UtcNow };
			bot.AddPacket(second);

			CollectionAssert.AreEquivalent(new[] { first.Name, second.Name }, Titles(Search("t", "search", "q", "late arrival")));
			Assert.AreSame(first, XG.Plugin.Webserver.Search.Packets.GetPacket(first.Guid));

			var response = Handle("t", "get", "id", first.Guid.ToString(), "apikey", CompatTestData.ApiKey);
			Assert.AreEqual(SyntheticNzb.ContentType, response.ContentType);
		}

		[Test]
		public void PacketAnnouncedAfterStartupTest()
		{
			// like the IRC parser for an existing bot: add the empty packet, then fill and commit it
			var packet = new XG.Model.Domain.Packet { Id = 42 };
			_data.OnlineBot.AddPacket(packet);
			packet.LastMentioned = DateTime.UtcNow;
			packet.Name = "Fresh.Announcement.S05E05.mkv";
			packet.Size = 100;
			packet.Commit();

			// searches before and after must both see it
			Search("t", "search", "q", "some");
			CollectionAssert.AreEqual(new[] { packet.Name }, Titles(Search("t", "search", "q", "fresh announcement")));
			CollectionAssert.AreEqual(new[] { packet.Name }, Titles(Search("t", "search", "q", "fresh announcement")));
		}

		[Test]
		public void RemovedBotLeavesIndexTest()
		{
			var channel = _data.Servers.All.First().Channels.First();
			channel.RemoveBot(_data.OnlineBot);
			Assert.IsNull(XG.Plugin.Webserver.Search.Packets.GetPacket(_data.Movie.Guid));
			Assert.AreEqual(0, Titles(Search("t", "search", "q", "some movie", "offline", "1")).Count(t => t == _data.Movie.Name));
		}

		[Test]
		public void GetChangedPacketTest()
		{
			string fingerprint = NewznabHandler.Fingerprint(_data.Episode205);
			// the bot now offers a different file under the same pack number
			_data.Episode205.Name = "Other.Show.S01E01.mkv";
			var changed = Handle("t", "get", "id", _data.Episode205.Guid.ToString(), "v", fingerprint, "apikey", CompatTestData.ApiKey);
			AssertError(changed, NewznabException.NoSuchItem);
			Assert.AreEqual(404, changed.StatusCode);
		}
	}
}
