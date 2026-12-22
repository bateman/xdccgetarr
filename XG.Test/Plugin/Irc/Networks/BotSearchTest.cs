//
//  BotSearchTest.cs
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
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Irc.Networks;

namespace XG.Test.Plugin.Irc.Networks
{
	[TestFixture]
	public class BotSearchTest
	{
		const string Definition = @"{
  ""id"": ""lab"",
  ""server"": { ""host"": ""irc.lab"" },
  ""channels"": [ ""#lab"" ],
  ""search"": { ""noResult"": ""non ho trovato nulla"", ""jitterSeconds"": 0 },
  ""botGroups"": [
    { ""name"": ""serie"", ""nick"": ""^LAB\\|Serie\\|\\d+$"", ""categories"": [ ""tv"" ] },
    { ""name"": ""film"", ""nick"": ""^LAB\\|Film\\|\\d+$"", ""categories"": [ ""movies"" ] }
  ]
}";

		DateTime _now;
		BotSearch _search;
		Channel _channel;
		List<string> _users;
		List<KeyValuePair<string, string>> _sent;

		[SetUp]
		public void SetUp()
		{
			_now = new DateTime(2026, 12, 19, 12, 0, 0);
			_search = new BotSearch(NetworkDefinition.FromJson(Definition), () => _now, new Random(1));
			var servers = new Servers();
			var server = new Server { Name = "irc.lab" };
			servers.Add(server);
			_channel = new Channel { Name = "#lab" };
			server.AddChannel(_channel);
			_users = new List<string> { "xg", "someone", "LAB|Serie|01", "LAB|Serie|02", "LAB|Film|01" };
			_sent = new List<KeyValuePair<string, string>>();
		}

		void Tick()
		{
			_search.Tick(() => _users, (bot, text) => _sent.Add(new KeyValuePair<string, string>(bot, text)));
		}

		void Wait(int aSeconds)
		{
			_now = _now.AddSeconds(aSeconds);
			Tick();
		}

		string AskedBot
		{
			get { return _sent.Last().Key; }
		}

		[Test]
		public void FormatQueryTest()
		{
			Assert.AreEqual("mobland", _search.FormatQuery("MobLand"));
			Assert.AreEqual("marvels agents of s h i e l d", _search.FormatQuery("Marvel's Agents of S.H.I.E.L.D."));
			Assert.AreEqual("morbius 2022", _search.FormatQuery("  Morbius   2022 "));
			Assert.AreEqual("", _search.FormatQuery("!!"));
			Assert.AreEqual("", _search.FormatQuery(null));

			string query = _search.FormatQuery(string.Join(" ", Enumerable.Repeat("abcdefghi", 20)));
			Assert.LessOrEqual(query.Length, 100);
			Assert.IsTrue(query.EndsWith("abcdefghi", StringComparison.Ordinal), "cut between words: " + query);

			var dotted = NetworkDefinition.FromJson(Definition.Replace("\"jitterSeconds\": 0", "\"jitterSeconds\": 0, \"separator\": \".\""));
			Assert.AreEqual("alice.in.borderland", new BotSearch(dotted).FormatQuery("Alice in Borderland"));
		}

		[Test]
		public void SeasonIsAddedTest()
		{
			// ArA|SerieTv|02 needs 2 to 4 seconds a line: the whole series does not fit the answer, a season does
			var definition = NetworkDefinition.FromJson(Definition.Replace("\"channels\"", "\"season\": \"{season}x\", \"channels\""));
			var search = new BotSearch(definition, () => _now, new Random(1));
			Assert.AreEqual(1, search.Request("Alice in Borderland", new[] { "tv" }, 3).Count);
			Assert.AreEqual(1, search.Request("Alice in Borderland", new[] { "tv" }).Count);
			search.Tick(() => _users, (bot, text) => _sent.Add(new KeyValuePair<string, string>(bot, text)));
			Assert.AreEqual("xdcc search alice in borderland 3x", _sent.Single().Value);

			// without a season in the definition the title alone is asked
			Assert.AreEqual(1, _search.Request("Alice in Borderland", new[] { "tv" }, 3).Count);
			Tick();
			Assert.AreEqual("xdcc search alice in borderland", _sent.Last().Value);
		}

		[Test]
		public void AsksOneBotOfTheGroupTest()
		{
			var requests = _search.Request("MobLand", new[] { "tv" });
			Assert.AreEqual(1, requests.Count);

			Tick();
			Assert.AreEqual(1, _sent.Count);
			StringAssert.StartsWith("LAB|Serie|", AskedBot);
			Assert.AreEqual("xdcc search mobland", _sent[0].Value);

			// the other bot of the group is not asked
			Wait(5);
			Assert.AreEqual(1, _sent.Count);
		}

		[Test]
		public void CategoriesChooseTheGroupsTest()
		{
			Assert.AreEqual("film", _search.Request("Morbius 2022", new[] { "movies" }).Single().Group);
			Assert.AreEqual(2, _search.Request("Lioness", new string[0]).Count, "a search without category asks every group");
		}

		[Test]
		public void AnswerBecomesPacketsTest()
		{
			var request = _search.Request("MobLand", new[] { "tv" }).Single();
			Tick();
			string bot = AskedBot;
			string other = bot == "LAB|Serie|01" ? "LAB|Serie|02" : "LAB|Serie|01";

			// the header keeps the answer open, but is left to the other parsers
			Assert.IsFalse(_search.OnMessage(_channel, bot, "Sto cercando per \"mobland\"..."));
			Assert.IsTrue(_search.OnMessage(_channel, bot, " - Pack #3281 matches, \"MobLand.1x01.Stick.Or.Twist.ITA.AMZN.WEB-DLRip.x264-UBi.mkv\""));
			Assert.IsTrue(_search.OnMessage(_channel, bot.ToLower(), " - Pack #5661 matches, \"MobLand.2x03.Bonzo.Goes.To.Bitburg.ITA.AMZN.WEB-DLRip.x264-UBi.mkv\""));
			// lines of others are not part of the answer
			Assert.IsFalse(_search.OnMessage(_channel, other, " - Pack #1 matches, \"Fake.mkv\""));

			var packet = _channel.Bot(bot).Packet(3281);
			Assert.IsNotNull(packet);
			Assert.AreEqual("MobLand.1x01.Stick.Or.Twist.ITA.AMZN.WEB-DLRip.x264-UBi.mkv", packet.Name);
			Assert.AreEqual(0, packet.Size, "a search answer has no size, the DCC offer brings it");
			Assert.IsNotNull(_channel.Bot(bot).Packet(5661));
			Assert.IsNull(_channel.Bot(other));

			// the answer is complete when the bot stays silent
			Wait(10);
			Assert.IsFalse(request.IsDone);
			Wait(5);
			Assert.IsTrue(request.IsDone);
			Assert.IsTrue(request.Answered);
			Assert.IsFalse(_search.OnMessage(_channel, bot, " - Pack #9 matches, \"Late.mkv\""));

			// the title is not asked again, its packets are known
			CollectionAssert.IsEmpty(_search.Request("mobland", new[] { "tv" }));
			Wait(120);
			Assert.AreEqual(1, _sent.Count);
		}

		[Test]
		public void NoResultEndsTheAnswerTest()
		{
			var request = _search.Request("Nothing Here", new[] { "tv" }).Single();
			Tick();
			Assert.IsFalse(_search.OnMessage(_channel, AskedBot, "Sto cercando per \"nothing here\"..."));
			Assert.IsTrue(_search.OnMessage(_channel, AskedBot, "Mi spiace, non ho trovato nulla. Prova con XDCC LIST"));
			Assert.IsTrue(request.IsDone);
			Assert.IsTrue(request.Answered, "nothing found is an answer");
			CollectionAssert.IsEmpty(_search.Request("Nothing Here", new[] { "tv" }));
		}

		[Test]
		public void GrabsUseAThirdOfTheDayTest()
		{
			var search = new BotSearch(NetworkDefinition.FromJson(Definition.Replace("\"jitterSeconds\": 0", "\"jitterSeconds\": 0, \"maxPerDay\": 3")), () => _now, new Random(1));
			Assert.AreEqual(1, search.Request("One", new[] { "tv" }, null, true).Count);
			search.Tick(() => _users, (bot, text) => {});
			CollectionAssert.IsEmpty(search.Request("Two", new[] { "tv" }, null, true));
			Assert.AreEqual(1, search.Request("Two", new[] { "tv" }).Count);
		}

		[Test]
		public void SilentBotTest()
		{
			var request = _search.Request("MobLand", new[] { "tv" }).Single();
			Tick();
			string first = AskedBot;

			// no answer in replySeconds: the other bot of the group is asked, once the interval passed
			Wait(30);
			Assert.IsFalse(request.IsDone);
			Assert.AreEqual(1, _sent.Count);
			Wait(30);
			Assert.AreEqual(2, _sent.Count);
			Assert.AreNotEqual(first, AskedBot);
			StringAssert.StartsWith("LAB|Serie|", AskedBot);

			// nobody left to ask: given up, and not cached
			Wait(30);
			Assert.IsTrue(request.IsDone);
			Assert.IsFalse(request.Answered);
			Assert.AreEqual(1, _search.Request("MobLand", new[] { "tv" }).Count);
		}

		[Test]
		public void NoBotOnlineTest()
		{
			_users.RemoveAll(u => u.StartsWith("LAB|Serie|", StringComparison.Ordinal));
			var request = _search.Request("MobLand", new[] { "tv" }).Single();
			Tick();
			Assert.IsTrue(request.IsDone);
			CollectionAssert.IsEmpty(_sent);
			Assert.AreEqual(1, _search.Request("MobLand", new[] { "tv" }).Count, "not cached, the bots may come back");
		}

		[Test]
		public void SendFailureTest()
		{
			var request = _search.Request("MobLand", new[] { "tv" }).Single();
			_search.Tick(() => _users, (bot, text) => { throw new InvalidOperationException("not connected"); });
			Assert.IsTrue(request.IsDone);
			Assert.IsNull(_search.Queue.Running);
		}

		[Test]
		public void ChannelLinesAreNotTheAnswerTest()
		{
			var parser = new XG.Plugin.Irc.Parser.Types.Info.SearchAnswer { FindSearch = s => s == _channel.Parent ? _search : null };
			var request = _search.Request("MobLand", new[] { "tv" }).Single();
			Tick();
			string bot = AskedBot;

			// somebody typed !list, the asked bot posts its summary in the channel: that is no answer
			Assert.IsFalse(parser.Parse(new XG.Plugin.Irc.Parser.Message { Channel = _channel, Nick = bot, Text = "(XDCC) Packs:(6101) Sends:(0/5) Queues:(0/30) Record:(6736.3kB/s) =iroffer=" }));
			Assert.IsFalse(parser.Parse(new XG.Plugin.Irc.Parser.Message { Channel = _channel, Nick = bot, Text = " - Pack #1 matches, \"Channel.mkv\"" }));
			Assert.IsNull(_channel.Bot(bot));

			// so the bot counts as silent, and the other bot of the group is asked
			Wait(30);
			Wait(30);
			Assert.AreEqual(2, _sent.Count);
			Assert.IsFalse(request.IsDone);
			Assert.IsTrue(parser.Parse(new XG.Plugin.Irc.Parser.Message { Channel = _channel, Nick = AskedBot, Text = " - Pack #3281 matches, \"MobLand.1x01.mkv\"", Private = true }));
			Assert.IsNotNull(_channel.Bot(AskedBot).Packet(3281));
			// the no-result line is taken too, so no other parser reads its "try XDCC LIST"
			Assert.IsTrue(parser.Parse(new XG.Plugin.Irc.Parser.Message { Channel = _channel, Nick = AskedBot, Text = "Mi spiace, non ho trovato nulla. Prova con XDCC LIST", Private = true }));
			Assert.IsTrue(request.IsDone);
		}

		[Test]
		public void StopTest()
		{
			var request = _search.Request("MobLand", new[] { "tv" }).Single();
			Tick();
			_search.Stop();
			Assert.IsTrue(request.IsDone);
			Assert.IsFalse(_search.OnMessage(_channel, AskedBot, " - Pack #1 matches, \"A.mkv\""));
		}
	}
}
