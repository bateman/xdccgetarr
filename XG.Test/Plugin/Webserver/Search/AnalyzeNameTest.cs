//
//  AnalyzeNameTest.cs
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

using System.Linq;
using NUnit.Framework;

namespace XG.Test.Plugin.Webserver.Search
{
	/// <summary>
	/// The words a name is indexed and searched by. They were taken from Lucene.Net 3.0.3,
	/// so a new Lucene, or a change to the analyzer, must give exactly the same ones:
	/// a search that found a packet before has to find it after.
	/// </summary>
	[TestFixture]
	public class AnalyzeNameTest
	{
		static readonly string[,] Names =
		{
			{ "Under.the.Dome.S01E04.720p.HDTV.x264-LOL.mkv", "under the dome s01e04 720p hdtv x264 lol mkv" },
			{ "Compat.Show.S01E01.720p.mkv", "compat show s01e01 720p mkv" },
			{ "Tom.&.Jerry's.Café.2019.720p.mkv", "tom jerrys cafe 2019 720p mkv" },
			{ "L'Esorcista.II.L'Eretico.1977.iTALiAN.DVDRip.XviD.avi", "lesorcista ii leretico 1977 italian dvdrip xvid avi" },
			{ "Dell'Amore.e.Altri.Demoni.2010.ITA.BDRip.1080p.x265.mkv", "dellamore e altri demoni 2010 ita bdrip 1080p x265 mkv" },
			{ "Un'altra.Storia.S02E05.WEBRip.ITA.AAC.H264-[Group].mp4", "unaltra storia s02e05 webrip ita aac h264 group mp4" },
			{ "[SubsPlease] Frieren - 05 (1080p) [ABCD1234].mkv", "subsplease frieren 05 1080p abcd1234 mkv" },
			{ "Pokémon.The.Movie.2019.MULTi.1080p.BluRay.x264.mkv", "pokemon the movie 2019 multi 1080p bluray x264 mkv" },
			{ "Ünder_the_Dome_1x05_[HDTV]_ITA.avi", "under the dome 1x05 hdtv ita avi" },
			{ "Alice.in.Borderland.3x01.1080p.NF.WEB-DL.DDP5.1.Atmos.H.264.mkv", "alice in borderland 3x01 1080p nf web dl ddp5 1 atmos h 264 mkv" },
			{ "Show.Name.2024.05.12.Daily.720p.mkv", "show name 2024 05 12 daily 720p mkv" },
			{ "Il.Commissario.Montalbano.(2021).S01E02.L'Amico.d'Infanzia.mkv", "il commissario montalbano 2021 s01e02 lamico dinfanzia mkv" },
			{ "AT&T.Documentary.2015.mkv", "at&t documentary 2015 mkv" },
			{ "contact someone@example.com now", "contact someone@example com now" },
			{ "Cyberpunk_2077_v1.6_GOG.zip", "cyberpunk 2077 v1 6 gog zip" },
			{ "MOVIE NAME 1080p BluRay DTS-HD MA 5.1 x264-GRP", "movie name 1080p bluray dts hd ma 5 1 x264 grp" },
			{ "Straße.Der.Ölmühle.2020.GERMAN.720p.mkv", "strasse der olmuhle 2020 german 720p mkv" },
			{ "Æon.Flux.2005.mkv", "aeon flux 2005 mkv" },
			{ "Ça.va.1999.FRENCH.mkv", "ca va 1999 french mkv" },
			{ "Naïve.Cœur.Œuvre.mkv", "naive coeur oeuvre mkv" },
			{ "\u65E5\u672C\u8A9E\u30BF\u30A4\u30C8\u30EB.\u7B2C01\u8A71.mkv", "\u65E5 \u672C \u8A9E \u30BF \u30A4 \u30C8 \u30EB \u7B2C 01 \u8A71 mkv" },
			{ "\u0421\u0435\u0440\u0438\u0430\u043B.\u041D\u0430\u0437\u0432\u0430\u043D\u0438\u0435.S01E01.RUS.mkv", "\u0441\u0435\u0440\u0438\u0430\u043B \u043D\u0430\u0437\u0432\u0430\u043D\u0438\u0435 s01e01 rus mkv" },
			{ "\u0395\u03BB\u03BB\u03B7\u03BD\u03B9\u03BA\u03AC.2020.mkv", "\u03B5\u03BB\u03BB\u03B7\u03BD\u03B9\u03BA\u03AC 2020 mkv" },
			{ "Dune.Part.Two.2024.2160p.UHD.BluRay.REMUX.HDR.HEVC.TrueHD.7.1.Atmos-FGT.mkv", "dune part two 2024 2160p uhd bluray remux hdr hevc truehd 7 1 atmos fgt mkv" },
			{ "the.office.us.s05e14-15.720p.web.h264.mkv", "the office us s05e14 15 720p web h264 mkv" },
			{ "Breaking Bad 5x16 Felina [720p].mkv", "breaking bad 5x16 felina 720p mkv" },
			{ "Show 05/12/2024", "show 05/12/2024" },
			{ "Size 1,5 GB", "size 1,5 gb" },
			{ "file+name=test!.mkv", "file name test mkv" },
			{ "It\u2019s.Always.Sunny.S16E01.mkv", "its always sunny s16e01 mkv" },
			{ "Rock'n'Roll.mkv", "rocknroll mkv" },
			{ "x264 X265 H.264 HEVC 10bit", "x264 x265 h 264 hevc 10bit" },
			{ "S01E04 1x05 01x05 1080p 720P 4K", "s01e04 1x05 01x05 1080p 720p 4k" },
			{ "Movie.2021.iTA-ENG.Bluray.1080p.x264-Dr4gon.mkv", "movie 2021 ita eng bluray 1080p x264 dr4gon mkv" },
			{ "C#.Programming.Guide.pdf", "c programming guide pdf" },
			{ "Señor.Ávila.S01.mkv", "senor avila s01 mkv" },
			{ "THE.ITALIAN.JOB.2003.mkv", "the italian job 2003 mkv" },
			{ "\uFF21\uFF22\uFF23\uFF11\uFF12\uFF13 \uFF83\uFF7D\uFF84", "abc123 \uFF83 \uFF7D \uFF84" },
			{ "Movie \uD83C\uDFAC 2020", "movie 2020" },
			{ "\u05E9\u05DC\u05D5\u05DD.\u05E2\u05D5\u05DC\u05DD.2019.mkv", "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD 2019 mkv" },
			{ "\uD55C\uAD6D\uC5B4.\uB4DC\uB77C\uB9C8.E01.mkv", "\uD55C\uAD6D\uC5B4 \uB4DC\uB77C\uB9C8 e01 mkv" },
			{ "\u0E20\u0E32\u0E29\u0E32\u0E44\u0E17\u0E22.2020.mkv", "\u0E20\u0E32\u0E29\u0E32\u0E44\u0E17\u0E22 2020 mkv" },
			{ "\u0939\u093F\u0928\u094D\u0926\u0940.\u092B\u093C\u093F\u0932\u094D\u092E.2021.mkv", "\u0939 \u0928 \u0926 \u092B \u0932 \u092E 2021 mkv" },
			{ "Ti\u1EBFng.Vi\u1EC7t.2022.mkv", "tieng viet 2022 mkv" },
			{ "\u0641\u064A\u0644\u0645.\u0662\u0660\u0662\u0660.mkv", "\u0641\u064A\u0644\u0645 \u0662\u0660\u0662\u0660 mkv" },
			{ "Ünder the Dome: S01E04", "under the dome s01e04" },
			{ "\"Show:\" Pokémon [Group]", "show pokemon group" },
			{ "L\u2019Esorcista dell'amore un'altra", "lesorcista dellamore unaltra" },
			{ "one_two-three.four'five", "one two three fourfive" },
			{ "Q&A.Session.2020", "q&a session 2020" },
			{ "R&D-Dept_Report", "r&d dept report" },
			{ "v1,2,3 1/2 3:4", "v1,2,3 1/2 3 4" },
			{ "\u2167 \u00BD \u2122 \u00A9 \u00AE", "" },
			// .NET lowers the title case letter U+01C5 (Dz with caron), Mono left it as it was;
			// names and search terms go through the same analysis, so they still match
			{ "\uFB01le \uFB02ow \u01C5ungla", "file flow dzungla" },
			{ "İstanbul.Iğdır.ı.2020.mkv", "Istanbul igdir i 2020 mkv" },
			{ "Der.Untergang.2004.German.DL.1080p.BluRay.x264-DETAiLS.mkv", "der untergang 2004 german dl 1080p bluray x264 details mkv" },
			{ "  ", "" },
			{ "-", "" },
			{ "...", "" },
			{ "[a]_(b)_{c}", "a b c" },
			{ "tab\there\nnewline", "tab here newline" },
			{ "Ö.Ä.Ü.ö.ä.ü.ß.é.è.ê.à.ç.ñ.ø.å", "o a u o a u ss e e e a c n o a" },
			// a word longer than 255 characters is left out
			{ "A" + new string('b', 300) + " short", "short" },
		};

		[Test]
		public void SameWordsAsLucene303()
		{
			var wrong = Enumerable.Range(0, Names.GetLength(0))
				.Select(i => new { Name = Names[i, 0], Expected = Names[i, 1], Actual = string.Join(" ", XG.Plugin.Webserver.Search.Packets.AnalyzeName(Names[i, 0])) })
				.Where(c => c.Actual != c.Expected)
				.Select(c => c.Name + " => \"" + c.Actual + "\", expected \"" + c.Expected + "\"")
				.ToArray();
			CollectionAssert.IsEmpty(wrong, string.Join("\n", wrong));
		}

		[Test]
		public void NothingToAnalyze()
		{
			CollectionAssert.IsEmpty(XG.Plugin.Webserver.Search.Packets.AnalyzeName(null));
			CollectionAssert.IsEmpty(XG.Plugin.Webserver.Search.Packets.AnalyzeName(""));
		}
	}
}
