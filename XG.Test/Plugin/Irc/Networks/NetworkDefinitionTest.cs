//
//  NetworkDefinitionTest.cs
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
using Newtonsoft.Json;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Irc.Networks;

namespace XG.Test.Plugin.Irc.Networks
{
	[TestFixture]
	public class NetworkDefinitionTest
	{
		public const string Arabaphenix = @"{
  ""id"": ""arabaphenix"",
  ""name"": ""ArabaPhenix"",
  ""server"": { ""host"": ""irc.arabaphenix.it"", ""port"": 6667 },
  ""channels"": [ ""#arabafenice"" ],
  ""search"": { ""noResult"": ""non ho trovato nulla"" },
  ""botGroups"": [ { ""name"": ""serie"", ""nick"": ""^ArA\\|SerieTv\\|\\d+$"", ""categories"": [ ""tv"" ] } ]
}";

		static NetworkDefinition Valid()
		{
			return NetworkDefinition.FromJson(Arabaphenix);
		}

		static void AssertInvalid(NetworkDefinition aDefinition, string aExpected)
		{
			var errors = aDefinition.Validate();
			Assert.IsTrue(errors.Any(e => e.Contains(aExpected)), "expected an error with '" + aExpected + "', got: " + string.Join("; ", errors));
		}

		[Test]
		public void DefaultsTest()
		{
			var definition = Valid();
			CollectionAssert.IsEmpty(definition.Validate());
			Assert.IsTrue(definition.Enabled);
			Assert.AreEqual("irc.arabaphenix.it", definition.Server.Host);
			Assert.AreEqual(6667, definition.Server.Port);
			Assert.AreEqual("xdcc search {query}", definition.Search.Command);
			Assert.AreEqual(" ", definition.Search.Separator);
			Assert.AreEqual(120, definition.Search.WarmupSeconds);
			Assert.AreEqual(60, definition.Search.MinIntervalSeconds);
			Assert.AreEqual(30, definition.Search.JitterSeconds);
			Assert.AreEqual(100, definition.Search.MaxPerDay);
			Assert.AreEqual(5, definition.Search.QueueLimit);
			Assert.AreEqual(6, definition.Search.CacheHours);
			Assert.AreEqual("non ho trovato nulla", definition.Search.NoResult);
		}

		[Test]
		public void MusicBotGroupTest()
		{
			// Lidarr's searches ask the music groups
			var definition = Valid();
			definition.BotGroups[0].Categories[0] = "music";
			CollectionAssert.IsEmpty(definition.Validate());
			definition.BotGroups[0].Categories.Add("tv");
			definition.BotGroups[0].Categories.Add("movies");
			CollectionAssert.IsEmpty(definition.Validate());
		}

		[Test]
		public void ResultPatternMatchesIrofferTest()
		{
			var result = NetworkDefinition.CompilePattern(new SearchDefinition().Result);

			// as ArA|SerieTv|01 on irc.arabaphenix.it answered on 2026-12-19
			var match = result.Match(" - Pack #3281 matches, \"MobLand.1x01.Stick.Or.Twist.ITA.AMZN.WEB-DLRip.x264-UBi.mkv\"");
			Assert.IsTrue(match.Success);
			Assert.AreEqual("3281", match.Groups["id"].Value);
			Assert.AreEqual("MobLand.1x01.Stick.Or.Twist.ITA.AMZN.WEB-DLRip.x264-UBi.mkv", match.Groups["name"].Value);

			Assert.IsFalse(result.Match("Sto cercando per \"mobland\"...").Success);
			Assert.IsFalse(result.Match("Mi spiace, non ho trovato nulla. Prova con XDCC LIST").Success);
			Assert.IsFalse(result.Match("#3281  267x [684M] MobLand.1x01.mkv").Success);
		}

		static NetworkDefinition WithShowcase(string aShowcase)
		{
			return NetworkDefinition.FromJson(Arabaphenix.Replace("\"channels\"", "\"showcases\": [ " + aShowcase + " ], \"channels\""));
		}

		[Test]
		public void ShowcaseTest()
		{
			CollectionAssert.IsEmpty(Valid().Showcases);
			CollectionAssert.IsEmpty(WithShowcase(@"{ ""channel"": ""#ArabaFenice"", ""nick"": ""^Vetrina$"", ""categories"": [ ""tv"", ""movies"", ""music"" ], ""exclude"": ""x"", ""skipSections"": ""y"" }").Validate());

			AssertInvalid(WithShowcase("null"), "empty entry");
			AssertInvalid(WithShowcase(@"{ ""channel"": ""#other"", ""nick"": ""a"" }"), "one of channels");
			AssertInvalid(WithShowcase(@"{ ""nick"": ""a"" }"), "one of channels");
			AssertInvalid(WithShowcase(@"{ ""channel"": ""#arabafenice"" }"), "nick is missing");
			AssertInvalid(WithShowcase(@"{ ""channel"": ""#arabafenice"", ""nick"": ""a"", ""line"": ""(?<day>.)(?<month>.)"" }"), "(?<name>...)");
			AssertInvalid(WithShowcase(@"{ ""channel"": ""#arabafenice"", ""nick"": ""a"", ""line"": ""(?<day>.)(?<name>.)"" }"), "(?<month>...)");
			AssertInvalid(WithShowcase(@"{ ""channel"": ""#arabafenice"", ""nick"": ""a"", ""categories"": [ ""books"" ] }"), "categories");
			foreach (string field in new[] { "line", "exclude", "section", "skipSections" })
			{
				AssertInvalid(WithShowcase(@"{ ""channel"": ""#arabafenice"", ""nick"": ""a"", """ + field + @""": ""("" }"), field + " is not a valid regular expression");
			}
		}

		[Test]
		public void MisspelledFieldTest()
		{
			// a typo must not fall back to a default silently
			Assert.Catch<JsonException>(() => NetworkDefinition.FromJson(Arabaphenix.Replace("\"channels\"", "\"channel\"")));
			Assert.Catch<JsonException>(() => NetworkDefinition.FromJson(Arabaphenix.Replace("\"noResult\"", "\"noresults\"")));
		}

		[Test]
		public void InvalidDefinitionTest()
		{
			var definition = Valid();
			definition.Id = "Araba Phenix";
			AssertInvalid(definition, "id");

			definition = Valid();
			definition.Server.Port = 0;
			AssertInvalid(definition, "server.port");

			definition = Valid();
			definition.Server.Host = " ";
			AssertInvalid(definition, "server.host");

			definition = Valid();
			definition.Channels.Clear();
			AssertInvalid(definition, "channels");

			definition = Valid();
			definition.Channels[0] = "arabafenice";
			AssertInvalid(definition, "#");

			definition = Valid();
			definition.BotGroups[0].Nick = "^ArA|SerieTv|(";
			AssertInvalid(definition, "not a valid regular expression");

			definition = Valid();
			definition.BotGroups[0].Categories[0] = "books";
			AssertInvalid(definition, "categories");

			definition = Valid();
			definition.BotGroups.Clear();
			AssertInvalid(definition, "botGroups");

			definition = Valid();
			definition.Search.Result = "Pack #(\\d+) matches";
			AssertInvalid(definition, "(?<id>");

			definition = Valid();
			definition.Search.Command = "xdcc search";
			AssertInvalid(definition, "{query}");

			definition = Valid();
			definition.Search.Command = "xdcc search {query}\r\nQUIT";
			AssertInvalid(definition, "control characters");

			definition = Valid();
			definition.Search.Separator = "";
			AssertInvalid(definition, "search.separator");

			definition = Valid();
			definition.Search.MinIntervalSeconds = 0;
			AssertInvalid(definition, "minIntervalSeconds");

			definition = Valid();
			definition.XdccEu = new XdccEuDefinition();
			AssertInvalid(definition, "exclude each other");

			foreach (string season in new[] { "x", "{season} x", "{season}.x", "{season}xxxxxxxxx" })
			{
				definition = Valid();
				definition.Season = season;
				AssertInvalid(definition, "season must");
			}
		}

		[Test]
		public void XdccEuTest()
		{
			// arabaphenix as it is meant to run: searched on xdcc.eu, its bots never asked
			var definition = NetworkDefinition.FromJson(@"{
  ""id"": ""arabaphenix"",
  ""server"": { ""host"": ""irc.arabaphenix.it"" },
  ""channels"": [ ""#arabafenice"" ],
  ""season"": ""{season}x"",
  ""xdccEu"": {}
}");
			CollectionAssert.IsEmpty(definition.Validate());
			Assert.IsNull(definition.Search);
			Assert.AreEqual("https://www.xdcc.eu/search.php", definition.XdccEu.Url);
			Assert.AreEqual("Alice in Borderland 3x", definition.SearchTitle("Alice in Borderland", 3));
			Assert.AreEqual("Alice in Borderland", definition.SearchTitle("Alice in Borderland", null));

			definition.Season = "s{season:2}e";
			CollectionAssert.IsEmpty(definition.Validate());
			Assert.AreEqual("The Diplomat s04e", definition.SearchTitle("The Diplomat", 4));
			Assert.AreEqual("The Diplomat s12e", definition.SearchTitle("The Diplomat", 12));

			foreach (string url in new[] { "", "ftp://www.xdcc.eu/search.php", "https://www.xdcc.eu/search.php?searchkey=x", "search.php" })
			{
				definition.XdccEu.Url = url;
				AssertInvalid(definition, "xdccEu.url");
			}
		}

		[Test]
		public void LoadTest()
		{
			string folder = Path.Combine(Path.GetTempPath(), "xg-networks-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			try
			{
				System.IO.File.WriteAllText(Path.Combine(folder, "a-arabaphenix.json"), Arabaphenix);
				System.IO.File.WriteAllText(Path.Combine(folder, "b-broken.json"), "{ \"id\": ");
				System.IO.File.WriteAllText(Path.Combine(folder, "c-disabled.json"), Arabaphenix.Replace("\"arabaphenix\"", "\"other\"").Replace("irc.arabaphenix.it", "irc.other.net").Replace("\"name\": \"ArabaPhenix\"", "\"name\": \"Other\", \"enabled\": false"));
				System.IO.File.WriteAllText(Path.Combine(folder, "d-same-host.json"), Arabaphenix.Replace("\"arabaphenix\"", "\"copy\""));
				System.IO.File.WriteAllText(Path.Combine(folder, "e-invalid.json"), Arabaphenix.Replace("\"arabaphenix\"", "\"invalid\"").Replace("irc.arabaphenix.it", "irc.invalid.net").Replace("[ \"tv\" ]", "[ \"books\" ]"));
				System.IO.File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a definition");

				var definitions = NetworkDefinitions.Load(folder);
				Assert.AreEqual(1, definitions.Count);
				Assert.AreEqual("arabaphenix", definitions[0].Id);

				Assert.AreEqual(0, NetworkDefinitions.Load(Path.Combine(folder, "missing")).Count);
			}
			finally
			{
				Directory.Delete(folder, true);
			}
		}

		[Test]
		public void ApplyTest()
		{
			var servers = new Servers();
			var other = new Server { Name = "irc.other.net", Port = 6667, Enabled = false };
			servers.Add(other);
			var otherChannel = new Channel { Name = "#other", Enabled = false, AskForVersion = true };
			other.AddChannel(otherChannel);

			var arabaphenix = Valid();
			var known = NetworkDefinition.FromJson(Arabaphenix.Replace("\"arabaphenix\"", "\"other\"").Replace("irc.arabaphenix.it", "irc.other.net").Replace("6667", "6697").Replace("#arabafenice", "#other"));
			NetworkDefinitions.Apply(servers, new[] { arabaphenix, known });

			var server = servers.Server("irc.arabaphenix.it");
			Assert.IsNotNull(server);
			Assert.IsTrue(server.Enabled);
			Assert.AreEqual(6667, server.Port);
			var channel = server.Channel("#arabafenice");
			Assert.IsNotNull(channel);
			Assert.IsTrue(channel.Enabled);
			Assert.IsFalse(channel.AskForVersion);

			// what the user disabled stays disabled, asking every bot for its version is turned off
			Assert.IsFalse(other.Enabled);
			Assert.AreEqual(6697, other.Port);
			Assert.IsFalse(otherChannel.Enabled);
			Assert.IsFalse(otherChannel.AskForVersion);
			Assert.AreEqual(1, other.Channels.Count);

			// applying again changes nothing
			NetworkDefinitions.Apply(servers, new[] { arabaphenix });
			Assert.AreEqual(2, servers.All.Count());
			Assert.AreEqual(1, server.Channels.Count);
		}

		[Test]
		public void ApplyMovedHostTest()
		{
			string state = Path.Combine(Path.GetTempPath(), "xg-networks-" + Guid.NewGuid().ToString("N") + ".hosts");
			try
			{
				var servers = new Servers();
				foreach (string host in new[] { "irc.old.net", "irc.shared.net", "irc.disabled.net", "irc.hand.net" })
				{
					servers.Add(host);
				}
				System.IO.File.WriteAllLines(state, new[] { "arabaphenix IRC.Old.net", "copy irc.shared.net", "disabled irc.disabled.net", "broken" });

				var arabaphenix = Valid();
				var copy = NetworkDefinition.FromJson(Arabaphenix.Replace("\"arabaphenix\"", "\"copy\"").Replace("irc.arabaphenix.it", "irc.copy.net"));
				var other = NetworkDefinition.FromJson(Arabaphenix.Replace("\"arabaphenix\"", "\"other\"").Replace("irc.arabaphenix.it", "irc.shared.net"));
				NetworkDefinitions.Apply(servers, new[] { arabaphenix, copy, other }, state);

				// the host arabaphenix had is gone; copy's old host is other's now, and stays
				Assert.IsNull(servers.Server("irc.old.net"));
				Assert.IsNotNull(servers.Server("irc.arabaphenix.it"));
				Assert.IsNotNull(servers.Server("irc.copy.net"));
				Assert.IsNotNull(servers.Server("irc.shared.net"));
				// a definition not loaded now, and a server no definition added, stay
				Assert.IsNotNull(servers.Server("irc.disabled.net"));
				Assert.IsNotNull(servers.Server("irc.hand.net"));
				CollectionAssert.AreEquivalent(
					new[] { "arabaphenix irc.arabaphenix.it", "copy irc.copy.net", "other irc.shared.net", "disabled irc.disabled.net" },
					System.IO.File.ReadAllLines(state));

				// applying again removes nothing
				NetworkDefinitions.Apply(servers, new[] { arabaphenix, copy, other }, state);
				Assert.AreEqual(5, servers.All.Count());

				// no state file yet, or none that can be written: nothing removed, no exception
				System.IO.File.Delete(state);
				NetworkDefinitions.Apply(servers, new[] { arabaphenix }, Path.Combine(state, "missing", "networks.hosts"));
				Assert.AreEqual(5, servers.All.Count());
			}
			finally
			{
				System.IO.File.Delete(state);
			}
		}
	}
}
