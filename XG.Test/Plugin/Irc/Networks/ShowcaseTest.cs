//
//  ShowcaseTest.cs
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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Irc.Networks;
using XG.Plugin.Irc.Parser;

namespace XG.Test.Plugin.Irc.Networks
{
	/// <summary>
	/// The lines of showcase bots, most of them as networks post them.
	/// </summary>
	[TestFixture]
	public class ShowcaseTest
	{
		static readonly DateTime Today = new DateTime(2026, 12, 22);

		static Showcase Create(Action<ShowcaseDefinition> aChange = null, params string[] aCategories)
		{
			var definition = new ShowcaseDefinition { Channel = "#lab", Nick = "^Vetrina$", Categories = aCategories.ToList() };
			if (aChange != null)
			{
				aChange(definition);
			}
			return new Showcase(new NetworkDefinition { Id = "lab" }, definition);
		}

		static ShowcaseRelease Read(Showcase aShowcase, string aText, DateTime? aToday = null)
		{
			ShowcaseRelease release;
			aShowcase.Read("Vetrina", aText, aToday ?? Today, out release);
			return release;
		}

		static bool IsLine(Showcase aShowcase, string aText)
		{
			ShowcaseRelease release;
			return aShowcase.Read("Vetrina", aText, Today, out release);
		}

		[TestCase("[21/12] Von Fock S01 E04 Episodio 4 ITA WeB DLMux x264 ARH mkv", "", "tv", "Von.Fock.S01E04.Episodio.4.ITA.WeB.DLMux.x264.ARH.mkv")]
		[TestCase("[21/12] Ray Gunn 2026 WebRip 1080x264 ITA AC3 Sub Ita Silvan mkv", "", "movies", "Ray.Gunn.2026.WebRip.1080x264.ITA.AC3.Sub.Ita.Silvan.mkv")]
		[TestCase("[22/12] Von Fock 1x04 Episodio 4 ITA RAI WEB DLRip x264 UBi mkv", "movies", "tv", "Von.Fock.1x04.Episodio.4.ITA.RAI.WEB.DLRip.x264.UBi.mkv")]
		[TestCase("[22/12] American Horror Story NYC 11x10 Requiem 1981 1987 Part Two ITA DLMux x264 UBi mkv", "", "tv", "American.Horror.Story.NYC.11x10.Requiem.1981.1987.Part.Two.ITA.DLMux.x264.UBi.mkv")]
		[TestCase("[22/12] la Regione 22 Dicembre 2026 pdf", "", null, null)]
		[TestCase("[22/12] la Regione 22 Dicembre 2026 pdf", "movies", null, null)]
		[TestCase("[20/12] Viaggio nell isola misteriosa ITALIAN BDRIP NST avi", "movies", null, null)]
		[TestCase("[22/12]   Some.Show.1x04.ITA..WEB-DLRip.x264-UBi.mkv.. ", "", "tv", "Some.Show.1x04.ITA.WEB-DLRip.x264-UBi.mkv")]
		[TestCase("[22/12] Some\u001d Show\t1x04 I\u200bTA\u202e mkv", "", "tv", "Some.Show.1x04.ITA.mkv")]
		public void LineTest(string aText, string aHint, string aLabel, string aTitle)
		{
			var showcase = Create(null, aHint.Split(',', StringSplitOptions.RemoveEmptyEntries));
			var release = Read(showcase, aText);
			Assert.AreEqual(aLabel, release != null ? release.Label : null);
			Assert.AreEqual(aTitle, release != null ? release.Title : null);
			Assert.IsTrue(IsLine(showcase, aText), "a line of the showcase means nothing else");
		}

		[Test]
		public void SplitEpisodeIsAskedAsWrittenTest()
		{
			// the file of the bot has two words
			Assert.AreEqual("Von.Fock.S01.E04", Read(Create(), "[21/12] Von Fock S01 E04 Episodio 4 ITA mkv").Query);
		}

		[Test]
		public void OtherLinesTest()
		{
			var showcase = Create();
			// goes on to the other parsers: the bot may offer packets itself
			Assert.IsFalse(IsLine(showcase, "[XDCCManage PerlBot v1.1]"));
			Assert.IsFalse(IsLine(showcase, "[#LAB Novità Serie TV]"));
			Assert.IsFalse(IsLine(showcase, "#3281  267x [684M] MobLand.1x01.mkv"));
			Assert.IsFalse(IsLine(showcase, "[22/12] Some Show 1x04 " + new string('a', 500) + " mkv"));
			Assert.IsFalse(IsLine(showcase, null));
			Assert.IsNull(Read(showcase, "[22/12] Some Show 1x04 " + new string('a', 250) + " mkv"), "over 255 characters");
		}

		[Test]
		public void OwnFormatTest()
		{
			var showcase = Create(d => d.Line = "^\\[Richieste\\]\\s+(?<year>\\d{4})-(?<month>\\d{2})-(?<day>\\d{2})\\.\\d{2}-\\d{2}\\.#\\.(?<name>.+?)\\.*$");
			var release = Read(showcase, "[Richieste] 2026-12-20.21-30.#.Some.Show.1x04.ITA.mkv...");
			Assert.AreEqual("Some.Show.1x04.ITA.mkv", release.Title);
			Assert.AreEqual(new DateTime(2026, 12, 20), release.Posted);
			Assert.IsNull(Read(showcase, "[Richieste] 2026-12-24.21-30.#.Some.Show.1x04.ITA.mkv"), "still to come");

			showcase = Create(d => d.Line = "^NEW (?<name>.+)$");
			Assert.IsNull(Read(showcase, "NEW Some Show 1x04 mkv").Posted);
		}

		[TestCase("31/12", "2027-01-01", "2026-12-31")]
		[TestCase("01/01", "2026-12-31", "2027-01-01")]
		[TestCase("23/12", "2026-12-22", "2026-12-23")]
		[TestCase("24/12", "2026-12-22", "2025-12-24")]
		[TestCase("29/02", "2028-03-01", "2028-02-29")]
		[TestCase("29/02", "2026-03-01", null)]
		[TestCase("31/11", "2026-12-22", null)]
		[TestCase("00/12", "2026-12-22", null)]
		public void DateTest(string aDate, string aToday, string aPosted)
		{
			var release = Read(Create(), "[" + aDate + "] Some Show 1x04 mkv", DateTime.Parse(aToday));
			Assert.AreEqual(aPosted, release != null ? release.Posted.Value.ToString("yyyy-MM-dd") : null);
		}

		[Test]
		public void ExcludeTest()
		{
			var showcase = Create(d => d.Exclude = "\\b(x86|portable)\\b");
			Assert.IsNull(Read(showcase, "[22/12] Some Tool S01 2026 Portable zip"));
			Assert.IsNotNull(Read(showcase, "[22/12] Some Show 1x04 mkv"));
			// not read in time: it may be one to leave out
			showcase = Create(d => d.Exclude = "^(a+)+$");
			Assert.IsNull(Read(showcase, "[22/12] " + new string('a', 60) + " 1x04 mkv"));
		}

		[Test]
		public void SkipSectionsTest()
		{
			var showcase = Create(d => d.SkipSections = "edicola|software");
			Assert.IsNotNull(Read(showcase, "[22/12] Some Show 1x04 mkv"));
			Assert.IsTrue(IsLine(showcase, "[#LAB Novità Edicola]"));
			Assert.IsNull(Read(showcase, "[22/12] Some Show 1x04 mkv"));
			ShowcaseRelease release;
			showcase.Read("Vetrina2", "[22/12] Some Show 1x04 mkv", Today, out release);
			Assert.IsNotNull(release, "the sections of another nick");
			Assert.IsTrue(IsLine(showcase, "[#LAB Novità Serie TV]"));
			Assert.IsNotNull(Read(showcase, "[22/12] Some Show 1x04 mkv"));
		}

		[Test]
		public void SlowPatternTest()
		{
			// a bad pattern and a line made for it: the thread that parses everything goes on
			var showcase = Create(d => d.Line = "^(?<name>(a+)+)$");
			var watch = Stopwatch.StartNew();
			Assert.IsFalse(IsLine(showcase, new string('a', 60) + "!"));
			Assert.Less(watch.ElapsedMilliseconds, 900);
		}

		[Test]
		public void SourceTest()
		{
			var showcase = Create();
			Assert.IsTrue(showcase.IsFrom("#LAB", "vetrina"));
			Assert.IsFalse(showcase.IsFrom("#lab", "Vetrina2"));
			Assert.IsFalse(showcase.IsFrom("#other", "Vetrina"));
			Assert.IsFalse(Create(d => d.Nick = "a").IsFrom("#lab", new string('a', 65)));
		}

		[Test]
		public void ParserTest()
		{
			string path = Path.Combine(Path.GetTempPath(), "xg-showcase-" + Guid.NewGuid().ToString("N") + ".json");
			var server = new Server { Name = "irc.lab" };
			var channel = new Channel { Name = "#lab" };
			server.AddChannel(channel);
			var showcases = new List<Showcase> { Create() };
			var parser = new XG.Plugin.Irc.Parser.Parser { FindShowcases = s => s == server ? showcases : null };
			Showcases.Current = new Showcases(path, 7);
			parser.Initialize();
			try
			{
				string day = "[" + DateTime.Today.ToString("dd'/'MM") + "] ";
				Action<string, string, bool> say = (nick, text, isPrivate) => parser.Parse(new Message { Channel = channel, Nick = nick, Text = text, Private = isPrivate });
				say("someone", day + "Fake Show 1x01 mkv", false);
				say("Vetrina", day + "Private Show 1x01 mkv", true);
				say("Vetrina", "[" + DateTime.Today.AddDays(-8).ToString("dd'/'MM") + "] Old Show 1x01 mkv", false);
				say("Vetrina", "\u000304" + day + "\u0002Some\u0002 Show \u000312,011x04\u000f mkv", false);
				// the bot offers a packet too, the other parsers read it
				say("Vetrina", "#7   0x [684M] Own.Show.1x01.mkv", false);
				for (int a = 0; a < 300 && channel.Bot("Vetrina") == null; a++)
				{
					Thread.Sleep(10);
				}
				Assert.IsNotNull(channel.Bot("Vetrina"));
				var item = Showcases.Current.Offered().Single();
				Assert.AreEqual("Some.Show.1x04.mkv", item.Title);
				Assert.AreEqual("lab irc.lab #lab Vetrina", item.Sources.Single().Network + " " + item.Sources[0].Host + " " + item.Sources[0].Channel + " " + item.Sources[0].Nick);
				Showcases.Current.Save();
				StringAssert.DoesNotContain("Old.Show", System.IO.File.ReadAllText(path), "not kept either");
			}
			finally
			{
				parser.DeInitialize();
				Showcases.Current = null;
				System.IO.File.Delete(path);
			}
		}
	}
}
