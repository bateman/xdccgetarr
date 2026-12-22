//
//  ReleaseLabel.cs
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
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace XG.Business.Helper
{
	/// <summary>
	/// The kinds of files by the extension of their name.
	/// </summary>
	public static class FileKind
	{
		public const string Audio = "audio";
		public const string Video = "video";
		public const string Archive = "archive";
		public const string Other = "other";

		static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		static FileKind()
		{
			// Lidarr's audio files (MediaFileExtensions), then music it does not import (.aac .mka .alac .ac3
			// .dsf .dff), which is no episode or movie either
			foreach (string extension in new[] { ".mp2", ".mp3", ".m4a", ".m4b", ".m4p", ".ogg", ".oga", ".opus", ".wma", ".wav", ".wv", ".flac", ".ape", ".aif", ".aiff", ".aifc",
				".aac", ".mka", ".alac", ".ac3", ".dsf", ".dff" })
			{
				Kinds[extension] = Audio;
			}
			foreach (string extension in new[] { ".mkv", ".avi", ".mp4", ".m4v", ".mov", ".wmv", ".mpg", ".mpeg", ".ts", ".m2ts", ".webm", ".flv", ".divx", ".ogm", ".iso", ".vob", ".rmvb", ".3gp" })
			{
				Kinds[extension] = Video;
			}
			foreach (string extension in new[] { ".zip", ".rar", ".7z", ".tar" })
			{
				Kinds[extension] = Archive;
			}
		}

		// they come next to the videos of a release, an *Arr must not take one for an episode or a movie
		static readonly HashSet<string> SideFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			".srt", ".sub", ".idx", ".ass", ".ssa", ".vtt", ".sup", ".nfo", ".sfv", ".md5", ".jpg", ".jpeg", ".png"
		};

		/// <summary>
		/// The last extension of a name with its dot, empty without one.
		/// </summary>
		public static string Extension(string aName)
		{
			int dot = (aName ?? "").LastIndexOf('.');
			return dot >= 0 ? aName.Substring(dot).Trim() : "";
		}

		/// <summary>
		/// audio, video, archive or other, by the last extension of a name.
		/// </summary>
		public static string Of(string aName)
		{
			string kind;
			return Kinds.TryGetValue(Extension(aName), out kind) ? kind : Other;
		}

		/// <summary>
		/// A subtitle, an info file or a picture, by the extension of its name.
		/// </summary>
		public static bool IsSideFile(string aName)
		{
			return SideFiles.Contains(Extension(aName));
		}
	}

	/// <summary>
	/// What a release is by its name alone: an episode, a film, music or none of these. The RSS feed
	/// needs it, where no search says what is wanted.
	/// </summary>
	public class ReleaseLabel
	{
		// as the categories of a network definition write them
		public const string Tv = "tv";
		public const string Movies = "movies";
		public const string Music = "music";
		public const string Other = "other";

		const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;
		// between two parts of a name; Parse has made every space and underscore a dot
		const string Start = "(?<![\\p{L}\\p{N}])";
		const string End = "(?![\\p{L}\\p{N}])";
		const string FourDigitYear = "(?:19|20)[0-9][0-9]";

		// S01E04, S01.E04, 1x04 and 01x04, the first one of a double episode, up to 29x6520; never a
		// codec after a number (10x265). [0-9] and not \d, which other scripts' digits match too
		static readonly Regex Episode = new Regex(Start + "(?:s([0-9]{1,4})[ ._-]{0,3}e([0-9]{1,4})|([0-9]{1,2})x(?!26[45](?![0-9]))([0-9]{2,4}))(?![0-9])", Options);
		static readonly Regex SplitEpisode = new Regex(Start + "(s[0-9]{1,4})[ ._-]{1,3}(e[0-9]{1,4})(?![0-9])", Options);
		// Open.Season.3.2010 is a film
		static readonly Regex Season = new Regex(Start + "(?:s[0-9]{1,2}|(?:season|stagione)\\.[0-9]{1,2}(?![^\\p{L}\\p{N}]+" + FourDigitYear + End + "))" + End, Options);
		// a daily episode: 2026.12.22, 22.12.2026
		static readonly Regex Date = new Regex(Start + "(?:" + FourDigitYear + "[.-](?:0[1-9]|1[0-2])[.-](?:0[1-9]|[12][0-9]|3[01])"
			+ "|(?:0[1-9]|[12][0-9]|3[01])[.-](?:0[1-9]|1[0-2])[.-]" + FourDigitYear + ")" + End, Options);
		static readonly Regex Year = new Regex(Start + "(?:19[2-9][0-9]|20[0-9][0-9])" + End, Options);
		// a word that is more than the group: a number, a resolution (2160p, 4K), an episode (S05E04, E04, Ep04), a part (CD1)
		static readonly Regex Numbered = new Regex("^(?:s[0-9]+)?(?:e|ep|episodio|episode|cd|part|parte)?[0-9]+[pik]?$", Options);

		// an episode of these is a comic, a book or a program; an ending of no known kind may be a cut name
		static readonly HashSet<string> Documents = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			".pdf", ".epub", ".mobi", ".azw3", ".cbr", ".cbz", ".txt", ".doc", ".docx", ".exe", ".apk"
		};

		const int MaxKey = 1024;

		/// <summary>
		/// tv, movies, music or other.
		/// </summary>
		public string Label { get; private set; }

		/// <summary>
		/// What a network is asked to find the release: the name up to its episode, season, date or
		/// year; empty for other.
		/// </summary>
		public string Query { get; private set; }

		ReleaseLabel(string aLabel, string aQuery)
		{
			Label = aLabel;
			Query = aQuery;
		}

		/// <param name="aName">the release name, its words separated by dots, spaces, dashes or underscores</param>
		/// <param name="aHints">what the channel of the name carries (tv, movies, music), empty when it does not say; null for a packet, whose bot does not say either but whose songs are music</param>
		public static ReleaseLabel Parse(string aName, ICollection<string> aHints = null)
		{
			string name = (aName ?? "").Replace(' ', '.').Replace('_', '.');
			string kind = FileKind.Of(name);
			var hints = aHints ?? new string[0];

			// an episode always wins, also over the channel and in a name cut before its extension
			if (kind != FileKind.Audio && !FileKind.IsSideFile(name) && !Documents.Contains(FileKind.Extension(name)))
			{
				string episode = UpTo(name, Episode);
				// a channel's name cut in its episode: E1 may have been E10
				if (episode != null && (aHints == null || episode.Length < name.Length))
				{
					return new ReleaseLabel(Tv, episode);
				}
			}

			if (kind == FileKind.Audio ? aHints == null || hints.Contains(Music) : kind == FileKind.Archive && hints.Contains(Music))
			{
				return new ReleaseLabel(Music, UpToYear(name, false) ?? name.Substring(0, name.Length - FileKind.Extension(name).Length));
			}

			bool video = kind == FileKind.Video;
			// an .iso is as often a program
			if (string.Equals(FileKind.Extension(name), ".iso", StringComparison.OrdinalIgnoreCase) && !hints.Contains(Movies))
			{
				video = false;
			}
			if (video || kind == FileKind.Archive)
			{
				string season = UpTo(name, Season);
				if (season != null)
				{
					return new ReleaseLabel(Tv, season);
				}
			}
			if (video)
			{
				string date = UpTo(name, Date);
				if (date != null)
				{
					return new ReleaseLabel(Tv, date);
				}
				// what a tv channel posts without an episode is of no use to Sonarr, and no film either
				if (!hints.Contains(Tv) || hints.Contains(Movies))
				{
					string year = UpToYear(name, true);
					if (year != null)
					{
						return new ReleaseLabel(Movies, year);
					}
				}
			}
			return new ReleaseLabel(Other, "");
		}

		// the name up to and with the first match that has a title before it, null without one
		static string UpTo(string aName, Regex aRegex)
		{
			var match = aRegex.Match(aName);
			while (match.Success && !aName.Take(match.Index).Any(char.IsLetterOrDigit))
			{
				match = match.NextMatch();
			}
			return match.Success ? aName.Substring(0, match.Index + match.Length) : null;
		}

		// the name up to the first year that can be one of a release, 2049 is part of a title; null without one
		static string UpToYear(string aName, bool aWithYear)
		{
			var year = Year.Matches(aName).FirstOrDefault(m => int.Parse(m.Value, CultureInfo.InvariantCulture) <= DateTime.UtcNow.Year + 1 && aName.Take(m.Index).Any(char.IsLetterOrDigit));
			return year == null ? null : aName.Substring(0, aWithYear ? year.Index + year.Length : year.Index);
		}

		/// <summary>
		/// A word that makes another release of a name, and not only names its group: an episode, a
		/// number (Episodio 5, Part 2, a year) or a resolution.
		/// </summary>
		public static bool IsOtherRelease(string aWord)
		{
			return Numbered.IsMatch(aWord);
		}

		/// <summary>
		/// The name with S01 E04 written S01E04, which Sonarr reads.
		/// </summary>
		public static string JoinEpisode(string aName)
		{
			return SplitEpisode.Replace(aName ?? "", "$1$2");
		}

		/// <summary>
		/// The words of a name in lower case without accents, joined by dots: the same for every way
		/// to write the name, with dots, dashes or spaces, S05E03, S5 E3 or 5x03. Never throws.
		/// </summary>
		public static string KeyOf(string aName)
		{
			// no release name is as long, and the search index takes no word over 32,766 bytes
			string name = aName ?? "";
			name = name.Length > MaxKey ? name.Substring(0, MaxKey) : name;
			try
			{
				// half a surrogate pair is no text Normalize takes
				name = new string(name.Select(c => char.IsSurrogate(c) ? ' ' : c).ToArray()).Normalize(NormalizationForm.FormD);
			}
			catch (ArgumentException)
			{
				// nor are some other characters, like U+FFFE: then the accents stay
			}
			var key = new StringBuilder();
			foreach (char c in name)
			{
				if (char.IsLetterOrDigit(c))
				{
					key.Append(char.ToLowerInvariant(c));
				}
				else if (c != '\'' && c != '\u2019' && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && key.Length > 0 && key[key.Length - 1] != '.')
				{
					key.Append('.');
				}
			}
			return Episode.Replace(key.ToString().TrimEnd('.'), m => m.Groups[1].Success
				? "s" + TwoDigits(m.Groups[1].Value) + "e" + TwoDigits(m.Groups[2].Value)
				: "s" + TwoDigits(m.Groups[3].Value) + "e" + TwoDigits(m.Groups[4].Value));
		}

		static string TwoDigits(string aNumber)
		{
			return aNumber.TrimStart('0').PadLeft(2, '0');
		}
	}
}
