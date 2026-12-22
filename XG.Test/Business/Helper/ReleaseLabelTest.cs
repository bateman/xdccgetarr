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
		[TestCase("Il.Dibattito.22.Dicembre.2026.mkv", "", "tv", "Il.Dibattito.22.Dicembre.2026")]
		// a resolution or a number next to a codec is no episode
		[TestCase("Ray.Gunn.2026.WebRip.1080x264.ITA.AC3.Sub.Ita.Silvan.mkv", "", "movies", "Ray.Gunn.2026")]
		[TestCase("Some.Movie.2020.AC3.5.1x264.10x265.mkv", "", "movies", "Some.Movie.2020")]
		[TestCase("Blade.Runner.2049.2017.1080p.mkv", "", "movies", "Blade.Runner.2049.2017")]
		[TestCase("2012.2009.1080p.mkv", "", "movies", "2012.2009")]
		[TestCase("1984.ITA.BDRip.mkv", "", "movies", "1984.")]
		// only the channel tells
		[TestCase("Viaggio.nell.isola.misteriosa.ITALIAN.BDRIP.NST.avi", "movies", "movies", "Viaggio.nell.isola.misteriosa.")]
		[TestCase("Viaggio.nell.isola.misteriosa.ITALIAN.BDRIP.NST.avi", "", "other", "")]
		[TestCase("Viaggio.nell.isola.misteriosa.ITALIAN.BDRIP.NST.avi", "tv,movies", "other", "")]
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
			Assert.AreEqual("", ReleaseLabel.KeyOf(null));
			// a Korean syllable is up to three letters of three bytes here
			Assert.Less(System.Text.Encoding.UTF8.GetByteCount(ReleaseLabel.KeyOf(new string('\uac01', 4096))), 32766, "a word of the search index");
			Assert.AreEqual("Von.Fock.S01E04.Episodio.4", ReleaseLabel.JoinEpisode("Von.Fock.S01.E04.Episodio.4"));
		}
	}
}
