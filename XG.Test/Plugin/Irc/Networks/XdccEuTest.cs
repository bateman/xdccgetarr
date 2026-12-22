//
//  XdccEuTest.cs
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
using System.Net;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Irc.Networks;

namespace XG.Test.Plugin.Irc.Networks
{
	[TestFixture]
	public class XdccEuTest
	{
		// rows as xdcc.eu wrote them in 2026, one of them cut short
		const string Page = @"<table cellpadding=""0"" cellspacing=""0"" border=""0"" id=""table"" class=""pinakaki "">
<thead><tr><th data-sort=""string-ins"" data-sort-dir=""asc"">Network<span class=""arrow up""></span></th><th data-sort=""string-ins"">Channel</th><th data-sort=""string-ins"">Bot</th><th data-sort=""slot"">Slot #</th><th data-sort=""int"">Gets</th><th data-sort=""size"">Size</th><th data-sort=""string-ins"">Name</th></tr></thead><tbody>
<tr><td>Abjects</td><td>#beast-xdcc<br/><a href=""irc://irc.abjects.net/beast-xdcc"" rel=""nofollow"" title=""Connect to server and channel""><img src=""https://cdn.xdcc.eu/img/connect.png""></a> <a href=""#"" title=""Information on how to connect to server"" onclick=""ibox(this);return false;"" data-s=""irc.abjects.net"" data-c=""#beast-xdcc"" data-p=""BEAST-X-ABYSS xdcc send #1384""><img src=""https://cdn.xdcc.eu/img/info.png""></a> <a href=""#"" title=""Remove this record"" class=""delme""><img src=""https://cdn.xdcc.eu/img/delete.png""></a></td><td>BEAST-X-ABYSS</td><td>#1384</td><td>27x</td><td>1.6G</td><td><span class=""hit"">Casablanca</span>.1942.REMASTERED.1080p.BluRay.x265-LAMA.mp4</td></tr>
<tr><td>iRC.arabaphenix.it<div class=""itaserver""><img src=""https://cdn.xdcc.eu/img/ita.png"" title=""This is an italian server""></div></td><td>#arabafenice<br/><a href=""irc://irc.arabaphenix.it/arabafenice"" rel=""nofollow"" title=""Connect to server and channel""><img src=""https://cdn.xdcc.eu/img/connect.png""></a> <a href=""#"" title=""Information on how to connect to server"" onclick=""ibox(this);return false;"" data-s=""irc.arabaphenix.it"" data-c=""#arabafenice"" data-p=""ArA|SerieTv|02 xdcc send #1541""><img src=""https://cdn.xdcc.eu/img/info.png""></a> <a href=""#"" title=""Remove this record"" class=""delme""><img src=""https://cdn.xdcc.eu/img/delete.png""></a></td><td>ArA|SerieTv|02</td><td>#1541</td><td>0x</td><td>449M</td><td><span class=""hit"">Alice</span>.<span class=""hit"">In</span>.<span class=""hit"">Borderland</span>.1x01.Episodio.1.iTA.AC3.WEBMux.x264-ADE.CreW.mkv</td></tr>
<tr><td>OpenJoke</td><td>#William&amp;Carola<br/><a href=""#"" data-s=""irc.openjoke.org"" data-c=""#William&amp;Carola"" data-p=""Joke|Serie|01 xdcc send #12""></a></td><td>Joke|Serie|01</td><td>#12</td><td>3x</td><td>850K</td><td>Show &amp; Tell.1x01.mkv</td></tr>
<tr><td>Broken</td><td>#nowhere</td><td>NoServer</td><td>#1</td><td>0x</td><td>1M</td><td>no.server.mkv</td></tr>
<tr><td>iRC.arabaphenix.it</td><td>#arabafenice<br/><a data-s=""irc.arabaphenix.it"" data-c=""#arabafenice""></a></td><td>ArA|SerieTv|01</td><td>#7</td>
</tbody></table>";

		[Test]
		public void ParsePageTest()
		{
			bool truncated;
			var rows = XdccEuPage.Parse(Page, out truncated);
			Assert.IsFalse(truncated);
			Assert.AreEqual(3, rows.Count, "the header, the row without server and the cut row are left out");

			var ara = rows[1];
			Assert.AreEqual("irc.arabaphenix.it", ara.Host);
			Assert.AreEqual("#arabafenice", ara.Channel);
			Assert.AreEqual("ArA|SerieTv|02", ara.Bot);
			Assert.AreEqual(1541, ara.Pack);
			Assert.AreEqual(449L * 1024 * 1024, ara.Size);
			Assert.AreEqual("Alice.In.Borderland.1x01.Episodio.1.iTA.AC3.WEBMux.x264-ADE.CreW.mkv", ara.Name);

			Assert.AreEqual("#William&Carola", rows[2].Channel);
			Assert.AreEqual("Show & Tell.1x01.mkv", rows[2].Name);
			Assert.AreEqual(850L * 1024, rows[2].Size);

			// a line break in a cell stays out of the log line that names hosts and bots
			var forged = XdccEuPage.Parse(@"<tr><td>Net</td><td>#c<br/><a data-s=""irc.x.net&#10;ERROR forged"" data-c=""#c""></a></td><td>Bot&#13;&#10;ERROR&#9;forged&#27;</td><td>#1</td><td>0x</td><td>1M</td><td>a&#10;b.mkv</td></tr>", out truncated);
			Assert.AreEqual(1, forged.Count);
			Assert.AreEqual("irc.x.net ERROR forged", forged[0].Host);
			Assert.AreEqual("Bot ERROR forged", forged[0].Bot);
			Assert.AreEqual("a b.mkv", forged[0].Name);

			XdccEuPage.Parse("<p>I found more than 1000 results for your search term, but there is no point to show them all.</p>" + Page, out truncated);
			Assert.IsTrue(truncated);
			CollectionAssert.IsEmpty(XdccEuPage.Parse("<html><body>I found 0 results</body></html>", out truncated));
		}

		[Test]
		public void ParseSizeTest()
		{
			Assert.AreEqual((long) Math.Round(7.7 * 1024 * 1024 * 1024), XdccEuPage.ParseSize("7.7G"));
			Assert.AreEqual(745L * 1024 * 1024, XdccEuPage.ParseSize("745M"));
			Assert.AreEqual(123L, XdccEuPage.ParseSize("123"));
			Assert.AreEqual(2L * 1024 * 1024 * 1024, XdccEuPage.ParseSize("2 GB"));
			Assert.IsNull(XdccEuPage.ParseSize(""));
			Assert.IsNull(XdccEuPage.ParseSize("big"));
		}

		DateTime _now;
		List<string> _fetched;
		List<TimeSpan> _slept;
		Func<string, string> _answer;
		XdccEuSearch _search;

		[SetUp]
		public void SetUp()
		{
			_now = new DateTime(2026, 12, 19, 12, 0, 0);
			_fetched = new List<string>();
			_slept = new List<TimeSpan>();
			_answer = url => Page;
			_search = new XdccEuSearch((url, timeout) =>
			{
				_fetched.Add(url);
				Assert.LessOrEqual(timeout, XdccEuSearch.RequestTimeout);
				return _answer(url);
			}, () => _now, wait =>
			{
				_slept.Add(wait);
				_now += wait;
			});
		}

		List<XdccEuRow> Search(string aQuery)
		{
			return _search.Search(XdccEuDefinition.DefaultUrl, aQuery, TimeSpan.FromSeconds(60));
		}

		[Test]
		public void GrabsUseAThirdOfTheDayTest()
		{
			Func<string, List<XdccEuRow>> grab = query => _search.Search(XdccEuDefinition.DefaultUrl, query, TimeSpan.FromSeconds(60), true);
			for (int a = 0; a < XdccEuSearch.MaxPerDay / 3; a++)
			{
				Assert.IsNotNull(grab("grab " + a));
			}
			Assert.IsNull(grab("one more"));
			for (int a = XdccEuSearch.MaxPerDay / 3; a < XdccEuSearch.MaxPerDay; a++)
			{
				Assert.IsNotNull(Search("own " + a), "the rest is for the user's searches");
			}
			Assert.IsNull(Search("one more"));
			_now = _now.AddDays(1);
			Assert.IsNotNull(grab("one more"));
		}

		[Test]
		public void QueryIsCachedTest()
		{
			Assert.AreEqual(3, Search("alice in borderland 3x").Count);
			CollectionAssert.AreEqual(new[] { "https://www.xdcc.eu/search.php?searchkey=alice%20in%20borderland%203x" }, _fetched);

			// the next episode of the season comes from the same page
			_now = _now.AddHours(5);
			Assert.IsNull(Search("alice in borderland 3x"));
			Assert.AreEqual(1, _fetched.Count);

			_now = _now.AddHours(1);
			Assert.IsNotNull(Search("alice in borderland 3x"));
			Assert.AreEqual(2, _fetched.Count);
		}

		[Test]
		public void RequestsAreSpacedTest()
		{
			Search("gomorra 1x");
			_now = _now.AddSeconds(2);
			Assert.IsNotNull(Search("gomorra 2x"));
			CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(3) }, _slept);

			// a turn after the wait is not taken
			_now = _now.AddSeconds(1);
			Assert.IsNull(_search.Search(XdccEuDefinition.DefaultUrl, "gomorra 3x", TimeSpan.FromSeconds(2)));
			Assert.AreEqual(2, _fetched.Count);
		}

		[Test]
		public void DailyLimitTest()
		{
			for (int i = 0; i < XdccEuSearch.MaxPerDay; i++)
			{
				Assert.IsNotNull(Search("title " + i), "request " + i);
				_now += XdccEuSearch.MinInterval;
			}
			Assert.IsNull(Search("one more"));
			Assert.AreEqual(XdccEuSearch.MaxPerDay, _fetched.Count);

			_now = _now.AddHours(24);
			Assert.IsNotNull(Search("one more"));
		}

		[Test]
		public void FailureIsNotCachedTest()
		{
			_answer = url => { throw new WebException("The remote server returned an error: (503) Service Unavailable."); };
			Assert.IsNull(Search("mobland"));

			_answer = url => Page;
			_now += XdccEuSearch.MinInterval;
			Assert.IsNotNull(Search("mobland"));
			Assert.AreEqual(2, _fetched.Count);
		}

		[Test]
		public void AddPacksTest()
		{
			var definition = NetworkDefinition.FromJson(@"{ ""id"": ""arabaphenix"", ""server"": { ""host"": ""IRC.arabaphenix.it"" }, ""channels"": [ ""#ArabaFenice"" ], ""xdccEu"": {} }");
			var servers = new Servers();
			var server = new Server { Name = "irc.arabaphenix.it" };
			servers.Add(server);
			var channel = new Channel { Name = "#arabafenice" };
			server.AddChannel(channel);

			var rows = new List<XdccEuRow>
			{
				Row("irc.arabaphenix.it", "#arabafenice", "ArA|SerieTv|02", 1541, "Alice.In.Borderland.1x01.Episodio.1.iTA.AC3.WEBMux.x264-ADE.CreW.mkv"),
				// xdcc.eu keeps bots that left for days
				Row("irc.arabaphenix.it", "#arabafenice", "ArA|SerieTv|09", 1546, "Alice.In.Borderland.1x01.Episodio.1.iTA.AC3.WEBMux.x264-ADE.CreW.mkv"),
				// the same files on another network and in a channel XG does not join
				Row("irc.williamgattone.it", "#FENICE", "Araba|SerieTV|01", 1628, "Alice.In.Borderland.1x01.Episodio.1.iTA.AC3.WEBMux.x264-ADE.CreW.mkv"),
				Row("irc.arabaphenix.it", "#altro", "ArA|SerieTv|02", 1, "Alice.In.Borderland.1x01.mkv")
			};
			var asked = new List<string>();
			var absent = new List<string>();
			int added = XdccEuSearch.AddPacks(rows, definition, server, name =>
			{
				asked.Add(name);
				return new List<string> { "xg", "ara|serietv|02" };
			}, new XG.Plugin.Irc.Parser.Types.Info.Packet(), absent);

			Assert.AreEqual(1, added);
			// only the network's own rows: another network or channel is not an absent bot
			CollectionAssert.AreEqual(new[] { "ArA|SerieTv|09 in #arabafenice" }, absent);
			CollectionAssert.AreEqual(new[] { "#arabafenice" }, asked, "the nicks of a channel are read once");
			var bot = channel.Bot("ArA|SerieTv|02");
			Assert.IsNotNull(bot);
			Assert.IsTrue(bot.Connected);
			var packet = bot.Packet(1541);
			Assert.AreEqual("Alice.In.Borderland.1x01.Episodio.1.iTA.AC3.WEBMux.x264-ADE.CreW.mkv", packet.Name);
			Assert.AreEqual(449L * 1024 * 1024, packet.Size);
			Assert.IsNull(channel.Bot("ArA|SerieTv|09"));
		}

		[Test]
		public void OtherHostsTest()
		{
			var definition = NetworkDefinition.FromJson(@"{ ""id"": ""irc-files"", ""server"": { ""host"": ""irc.irc-files.org"" }, ""channels"": [ ""#FILM"", ""#SERIE-TV"" ], ""xdccEu"": {} }");
			var rows = new List<XdccEuRow>
			{
				// other networks: the network just does not have the title
				Row("irc.arabaphenix.it", "#arabafenice", "ArA|SerieTv|01", 1540, "Alice.In.Borderland.1x01.mkv"),
				Row("irc.coreirc.net", "#idlekings", "Core|01", 7, "Alice.In.Borderland.1x01.mkv")
			};
			CollectionAssert.IsEmpty(XdccEuSearch.OtherHosts(rows, definition));

			// the network's channels under another host: that host is the hint, once
			rows.Add(Row("irc.Irc-Files.net", "#film", "Film|Rich-Tv|01", 12, "Alice.In.Borderland.1x01.mkv"));
			rows.Add(Row("irc.irc-files.net", "#SERIE-TV", "Serie|01", 13, "Alice.In.Borderland.1x02.mkv"));
			// and not the host it already has
			rows.Add(Row("IRC.irc-files.org", "#FILM", "Film|Rich-Tv|02", 14, "Alice.In.Borderland.1x01.mkv"));
			CollectionAssert.AreEqual(new[] { "irc.Irc-Files.net" }, XdccEuSearch.OtherHosts(rows, definition));
		}

		static XdccEuRow Row(string aHost, string aChannel, string aBot, int aPack, string aName)
		{
			return new XdccEuRow { Host = aHost, Channel = aChannel, Bot = aBot, Pack = aPack, Name = aName, Size = 449L * 1024 * 1024 };
		}
	}
}
