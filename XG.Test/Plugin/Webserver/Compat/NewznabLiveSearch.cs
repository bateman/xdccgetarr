//
//  NewznabLiveSearch.cs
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
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Newznab;

namespace XG.Test.Plugin.Webserver.Compat
{
	/// <summary>
	/// When the Newznab API asks the bots: title searches do, the RSS feed never.
	/// </summary>
	[TestFixture]
	public class NewznabLiveSearch
	{
		class Provider : ILiveSearchProvider
		{
			public readonly List<string> Asked = new List<string>();
			public Action OnSearch;

			public bool Search(string aTitle, int? aSeason, ICollection<string> aCategories, TimeSpan aMaxWait, ICollection<string> aNetworks = null)
			{
				Asked.Add(aTitle + (aSeason.HasValue ? " s" + aSeason : "") + " [" + string.Join(",", aCategories) + "]");
				Assert.AreEqual(NewznabHandler.LiveSearchWait, aMaxWait);
				Assert.IsNull(aNetworks, "a search asks every network");
				if (OnSearch != null)
				{
					OnSearch();
				}
				return true;
			}
		}

		CompatTestData _data;
		NewznabHandler _handler;
		Provider _provider;

		[SetUp]
		public void SetUp()
		{
			_data = new CompatTestData();
			_handler = new NewznabHandler(CompatTestData.IsValidKey);
			_provider = new Provider();
			LiveSearch.Provider = _provider;
		}

		[TearDown]
		public void TearDown()
		{
			LiveSearch.Provider = null;
		}

		XmlDocument Search(params string[] aPairs)
		{
			var pairs = new List<string>(aPairs) { "apikey", CompatTestData.ApiKey };
			var response = _handler.Handle(CompatTestData.Query(pairs.ToArray()), CompatTestData.ApiUrl);
			var doc = CompatTestData.Xml(response.Body);
			Assert.IsNull(doc.SelectSingleNode("/error"), "unexpected error: " + doc.OuterXml);
			return doc;
		}

		[Test]
		public void RssNeverAsksBotsTest()
		{
			Search("t", "search");
			Search("t", "tvsearch");
			Search("t", "movie");
			Search("t", "search", "cat", "5000");
			CollectionAssert.IsEmpty(_provider.Asked);
		}

		[Test]
		public void TitleSearchAsksBotsTest()
		{
			Search("t", "tvsearch", "q", "Altro Show", "season", "2", "ep", "5");
			Search("t", "movie", "q", "Some Movie 2014");
			Search("t", "search", "q", "Lioness");
			Search("t", "search", "q", "Lioness", "cat", "2000,5000");
			CollectionAssert.AreEqual(new[] { "Altro Show s2 [tv]", "Some Movie 2014 [movies]", "Lioness []", "Lioness [tv,movies]" }, _provider.Asked);
		}

		[Test]
		public void MusicSearchAsksMusicGroupsTest()
		{
			// Lidarr: t=music with the artist and the album, a self-titled album once, and its t=search tier
			Search("t", "music", "q", "", "artist", "Some Band", "album", "Some Album");
			Search("t", "music", "q", "", "artist", "Mono Lake", "album", "Mono Lake", "year", "2019");
			Search("t", "search", "q", "Some Band Some Album", "cat", "3000,3010");
			Search("t", "search", "q", "Lioness", "cat", "2000,3000,5000");
			// its RSS sync never asks
			Search("t", "music", "cat", "3000");
			CollectionAssert.AreEqual(new[] { "Some Band Some Album [music]", "Mono Lake [music]", "Some Band Some Album [music]", "Lioness [tv,movies,music]" }, _provider.Asked);
		}

		[Test]
		public void SeasonOfTvSearchTest()
		{
			// a season search and an episode search name the season; a daily episode's "season" is its year
			Search("t", "tvsearch", "q", "Altro Show", "season", "3");
			Search("t", "tvsearch", "q", "Daily Show", "season", "2024", "ep", "05/12");
			CollectionAssert.AreEqual(new[] { "Altro Show s3 [tv]", "Daily Show [tv]" }, _provider.Asked);
		}

		[Test]
		public void SideFilesAreNotResultsTest()
		{
			// bots offer the subtitles next to the episode
			_provider.OnSearch = () =>
			{
				_data.OnlineBot.AddPacket(new Packet { Id = 1549, Name = "Alice.In.Borderland.2x01.Episodio.1.iTALiAN.NFRip.XviD-Pir8.avi", Size = 367001600 });
				_data.OnlineBot.AddPacket(new Packet { Id = 1550, Name = "Alice.In.Borderland.2x01.Episodio.1.iTALiAN.NFRip.XviD-Pir8.it.srt", Size = 40960 });
				_data.OnlineBot.AddPacket(new Packet { Id = 1551, Name = "Alice.In.Borderland.2x01.Episodio.1.iTALiAN.NFRip.XviD-Pir8.srt", Size = 40960 });
			};
			var doc = Search("t", "tvsearch", "q", "Alice in Borderland", "season", "2", "ep", "1");
			var titles = doc.SelectNodes("/rss/channel/item/title").Cast<XmlNode>().Select(n => n.InnerText).ToList();
			CollectionAssert.AreEqual(new[] { "Alice.In.Borderland.2x01.Episodio.1.iTALiAN.NFRip.XviD-Pir8.avi" }, titles);
			// left out by the index, not after it: the total counts what is returned, a page is full
			Assert.AreEqual("1", doc.SelectSingleNode("//*[local-name()='response']/@total").Value);
			Assert.IsTrue(XG.Plugin.Webserver.Search.Packets.IsSideFile("a.NFO"));
			Assert.IsFalse(XG.Plugin.Webserver.Search.Packets.IsSideFile("Lab.Show.1x01.mkv"));
			Assert.IsFalse(XG.Plugin.Webserver.Search.Packets.IsSideFile("no extension"));
		}

		[Test]
		public void ExcludedWordsAreNotAskedTest()
		{
			Search("t", "search", "q", "Altro Show -ita");
			CollectionAssert.AreEqual(new[] { "Altro Show []" }, _provider.Asked);
		}

		[Test]
		public void FurtherPageDoesNotAskTest()
		{
			Search("t", "search", "q", "Lioness", "offset", "100");
			CollectionAssert.IsEmpty(_provider.Asked);
		}

		[Test]
		public void AnsweredPacketIsFoundTest()
		{
			// the bot answers while the request waits, the packet has no size yet
			_provider.OnSearch = () => _data.OnlineBot.AddPacket(new Packet { Id = 3281, Name = "MobLand.1x01.Stick.Or.Twist.ITA.AMZN.WEB-DLRip.x264-UBi.mkv" });
			var doc = Search("t", "tvsearch", "q", "MobLand", "season", "1", "ep", "1");
			var titles = doc.SelectNodes("/rss/channel/item/title").Cast<XmlNode>().Select(n => n.InnerText).ToList();
			CollectionAssert.AreEqual(new[] { "MobLand.1x01.Stick.Or.Twist.ITA.AMZN.WEB-DLRip.x264-UBi.mkv" }, titles);
		}
	}
}
