//
//  ReleaseLabelTest.cs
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
using NUnit.Framework;
using XG.Business.Helper;

namespace XG.Test.Business.Helper
{
	[TestFixture]
	public class ReleaseLabelTest
	{
		static readonly string[] None = new string[0];

		[TestCase("Von.Fock.S01.E04.Episodio.4.ITA.WeB.DLMux.x264.ARH.mkv", "", "tv", "Von.Fock.S01.E04")]
		[TestCase("Von.Fock.1x04.Episodio.4.ITA.RAI.WEB.DLRip.x264.UBi.mkv", "movies", "tv", "Von.Fock.1x04")]
		[TestCase("American.Horror.Story.NYC.11x10.Requiem.1981.1987.Part.Two.ITA.DLMux.x264.UBi.mkv", "", "tv", "American.Horror.Story.NYC.11x10")]
		[TestCase("Doctor.Who.2005.S01E01E02.ITA.mkv", "", "tv", "Doctor.Who.2005.S01E01")]
		[TestCase("Some_Show_1x01-02_ITA.mkv", "", "tv", "Some.Show.1x01")]
		// cut by the bot: an episode is one without its extension
		[TestCase("Some.Show.1x04.ITA.WEB.DLRip.x264.U", "movies", "tv", "Some.Show.1x04")]
		[TestCase("Some.Show.1x04.ITA.part0", "", "tv", "Some.Show.1x04")]
		[TestCase("Some.Show.1x04.ITA.rar", "", "tv", "Some.Show.1x04")]
		// cut inside the episode, which may have been S01E10
		[TestCase("Some.Show.S01E1", "", "other", "")]
		// a season, a daily episode, a recorded broadcast
		[TestCase("Some.Show.S02.COMPLETE.ITA.1080p.mkv", "", "tv", "Some.Show.S02")]
		[TestCase("Some.Show.Stagione.2.ITA.mkv", "", "tv", "Some.Show.Stagione.2")]
		[TestCase("Daily.Show.2026.05.12.720p.WEB.mkv", "", "tv", "Daily.Show.2026.05.12")]
		[TestCase("Daily.Show.22.12.2026.WEB.mkv", "", "tv", "Daily.Show.22.12.2026")]
		// a date in words is a title, and Sonarr does not read it
		[TestCase("Nato.il.4.Luglio.1989.iTA.mkv", "", "movies", "Nato.il.4.Luglio.1989")]
		[TestCase("Open.Season.3.2010.iTA.mkv", "", "movies", "Open.Season.3.2010")]
		[TestCase("Open.Season.3.(2010).iTA.mkv", "", "movies", "Open.Season.3.(2010")]
		[TestCase("Some.Show.Season.3.1080p.mkv", "", "tv", "Some.Show.Season.3")]
		// Sonarr reads four digits
		[TestCase("Un.Posto.Al.Sole.29x6520.ITA.mkv", "", "tv", "Un.Posto.Al.Sole.29x6520")]
		[TestCase("Some.Movie.2026.1920x1080.x264.mkv", "", "movies", "Some.Movie.2026")]
		// digits of another script are no number int.Parse takes
		[TestCase("Some.Movie.20\u0661\u0662.mkv", "", "other", "")]
		// a resolution or a number next to a codec is no episode
		[TestCase("Ray.Gunn.2026.WebRip.1080x264.ITA.AC3.Sub.Ita.Silvan.mkv", "", "movies", "Ray.Gunn.2026")]
		[TestCase("Some.Movie.2020.AC3.5.1x264.10x265.mkv", "", "movies", "Some.Movie.2020")]
		[TestCase("Blade.Runner.2049.2017.1080p.mkv", "", "movies", "Blade.Runner.2049.2017")]
		[TestCase("2012.2009.1080p.mkv", "", "movies", "2012.2009")]
		// Radarr can not read a film without a year, or with nothing else
		[TestCase("1984.ITA.BDRip.mkv", "movies", "other", "")]
		[TestCase("Viaggio.nell.isola.misteriosa.ITALIAN.BDRIP.NST.avi", "movies", "other", "")]
		// Sonarr can not use a video of a tv channel without an episode
		[TestCase("Some.Special.2026.ITA.mkv", "tv", "other", "")]
		[TestCase("Some.Special.2026.ITA.mkv", "tv,movies", "movies", "Some.Special.2026")]
		// a year alone needs a video
		[TestCase("la.Regione.22.Dicembre.2026.pdf", "", "other", "")]
		[TestCase("la.Regione.22.Dicembre.2026", "movies", "other", "")]
		[TestCase("Il.Giornale.22.12.2026.par", "tv", "other", "")]
		[TestCase("Some.Movie.2026.ITA.WEB.DLRip.x26", "movies", "other", "")]
		[TestCase("Fumetto.1x02.cbr", "tv", "other", "")]
		[TestCase("Some.Show.1x02.srt", "tv", "other", "")]
		[TestCase("Some.System.2026.iso", "", "other", "")]
		[TestCase("Some.Movie.2026.iso", "movies", "movies", "Some.Movie.2026")]
		// music only where the channel says so
		[TestCase("Some.Band.Some.Album.2021.FLAC.zip", "music", "music", "Some.Band.Some.Album.")]
		[TestCase("Some.Band.Some.Album.2021.FLAC.zip", "", "other", "")]
		[TestCase("Some.Band.Song.mp3", "music", "music", "Some.Band.Song")]
		[TestCase("Some.Band.Song.mp3", "", "other", "")]
		// nothing before the episode is no title to look for
		[TestCase("1x02.mkv", "", "other", "")]
		[TestCase("", "tv", "other", "")]
		public void OfShowcaseTest(string aName, string aHints, string aLabel, string aQuery)
		{
			var label = ReleaseLabel.Parse(aName, aHints.Split(',', StringSplitOptions.RemoveEmptyEntries));
			Assert.AreEqual(aLabel, label.Label);
			Assert.AreEqual(aQuery, label.Query);
		}

		[Test]
		public void OfPacketTest()
		{
			// a packet's bot gives no hint, a song is music all the same
			Assert.AreEqual("music", ReleaseLabel.Parse("Some.Band-Song.flac").Label);
			Assert.AreEqual("music", ReleaseLabel.Parse("Some Band 1x02 Song.mp3").Label);
			Assert.AreEqual("other", ReleaseLabel.Parse("Some.Band-Album-2021.zip").Label);
			Assert.AreEqual("tv", ReleaseLabel.Parse("Some Show - S01E02.mkv").Label);
			Assert.AreEqual("other", ReleaseLabel.Parse(null).Label);
		}

		[Test]
		public void YearToComeTest()
		{
			int year = DateTime.UtcNow.Year;
			Assert.AreEqual("movies", ReleaseLabel.Parse("Some.Movie." + (year + 1) + ".mkv", None).Label);
			Assert.AreEqual("other", ReleaseLabel.Parse("Some.Movie." + (year + 2) + ".mkv", None).Label);
		}

		[Test]
		public void KeyTest()
		{
			string key = "pokemon.its.s01e04.web.dlrip.x264.ubi.mkv";
			Assert.AreEqual(key, ReleaseLabel.KeyOf("Pokémon.It's.S01E04.WEB-DLRip.x264-UBi.mkv"));
			Assert.AreEqual(key, ReleaseLabel.KeyOf("Pokemon Its S01 E04 WEB DLRip x264 UBi mkv"));
			Assert.AreEqual("a.b", ReleaseLabel.KeyOf("a\ud800b"), "half a surrogate pair does not throw");
			for (int c = 0; c <= char.MaxValue; c++)
			{
				Assert.DoesNotThrow(() => ReleaseLabel.KeyOf("a" + (char) c + "1x" + (char) c + "4"), "U+" + c.ToString("X4"));
			}
			foreach (string episode in new[] { "S05E03", "S5E3", "5x03", "05x03", "S005E03", "S05.E03", "s5 e03" })
			{
				Assert.AreEqual("some.show.s05e03.ita.mkv", ReleaseLabel.KeyOf("Some.Show." + episode + ".ITA.mkv"), episode);
			}
			Assert.AreEqual("un.posto.s29e6520", ReleaseLabel.KeyOf("Un.Posto.29x6520"));
			Assert.AreEqual("a.10x264.1920x1080", ReleaseLabel.KeyOf("a.10x264.1920x1080"));
			Assert.AreEqual("", ReleaseLabel.KeyOf(null));
			// a Korean syllable is up to three letters of three bytes here
			Assert.Less(System.Text.Encoding.UTF8.GetByteCount(ReleaseLabel.KeyOf(new string('\uac01', 4096))), 32766, "a word of the search index");
			Assert.AreEqual("Von.Fock.S01E04.Episodio.4", ReleaseLabel.JoinEpisode("Von.Fock.S01.E04.Episodio.4"));
		}
	}
}
