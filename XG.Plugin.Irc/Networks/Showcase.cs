//
//  Showcase.cs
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
using System.Text.RegularExpressions;
using XG.Business.Helper;

namespace XG.Plugin.Irc.Networks
{
	/// <summary>
	/// What a line of a showcase says.
	/// </summary>
	public class ShowcaseRelease
	{
		public string Title { get; set; }
		public string Label { get; set; }
		public string Query { get; set; }
		/// <summary>null when the line has no date</summary>
		public DateTime? Posted { get; set; }
	}

	/// <summary>
	/// Reads the lines of one showcase. Anybody can take the nick of the bot, so whatever a line
	/// says is bounded: its length, the time of each pattern and the characters of the name.
	/// </summary>
	public class Showcase
	{
		// an IRC line has at most 512 bytes
		const int MaxText = 512;
		const int MaxNick = 64;
		const int MaxName = 255;
		const int MaxNicks = 1000;
		// up to five patterns a line, on the thread that parses everything
		const int PatternMilliseconds = 100;

		static readonly Regex Unprintable = new Regex("[\\p{C}-[\\s]]", RegexOptions.CultureInvariant);
		static readonly Regex Blank = new Regex("\\s+", RegexOptions.CultureInvariant);
		static readonly Regex Dots = new Regex("[ .]+", RegexOptions.CultureInvariant);

		readonly NetworkDefinition _network;
		readonly ShowcaseDefinition _definition;
		readonly Regex _nick;
		readonly Regex _line;
		readonly Regex _exclude;
		readonly Regex _section;
		readonly Regex _skipSections;
		// the nicks whose last header is one of skipSections
		readonly HashSet<string> _skipping = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public Showcase(NetworkDefinition aNetwork, ShowcaseDefinition aDefinition)
		{
			_network = aNetwork;
			_definition = aDefinition;
			_nick = Compile(aDefinition.Nick);
			_line = Compile(aDefinition.Line);
			_exclude = Compile(aDefinition.Exclude);
			_section = Compile(aDefinition.Section);
			_skipSections = Compile(aDefinition.SkipSections);
		}

		static Regex Compile(string aPattern)
		{
			return aPattern != null ? NetworkDefinition.CompilePattern(aPattern, PatternMilliseconds) : null;
		}

		public NetworkDefinition Network
		{
			get { return _network; }
		}

		public ShowcaseDefinition Definition
		{
			get { return _definition; }
		}

		public bool IsFrom(string aChannel, string aNick)
		{
			return aNick != null && aNick.Length <= MaxNick && string.Equals(aChannel, _definition.Channel, StringComparison.OrdinalIgnoreCase) && Match(_nick, aNick).Success;
		}

		/// <summary>
		/// Reads a line of the bot. Runs on the parser thread only.
		/// </summary>
		/// <param name="aToday">the day it is, in the time zone of the machine</param>
		/// <param name="aRelease">the release to offer, null when the line has none</param>
		/// <returns>true when the line is one of the showcase, false for anything else the bot said</returns>
		public bool Read(string aNick, string aText, DateTime aToday, out ShowcaseRelease aRelease)
		{
			aRelease = null;
			if (aText == null || aText.Length > MaxText)
			{
				return false;
			}
			string text = Blank.Replace(Unprintable.Replace(aText, ""), " ").Trim();

			var line = Match(_line, text);
			if (!line.Success)
			{
				return _skipSections != null && ReadSection(aNick, text);
			}
			DateTime? posted;
			string heard = line.Groups["name"].Value.Trim();
			string name = Dots.Replace(heard, ".").Trim('.');
			if (_skipping.Contains(aNick) || name.Length > MaxName || IsExcluded(heard) || !ReadDate(line, aToday, out posted))
			{
				return true;
			}
			var label = ReleaseLabel.Parse(name, _definition.Categories ?? new List<string>());
			if (label.Label != ReleaseLabel.Other)
			{
				aRelease = new ShowcaseRelease { Title = ReleaseLabel.JoinEpisode(name), Label = label.Label, Query = label.Query, Posted = posted };
			}
			return true;
		}

		bool ReadSection(string aNick, string aText)
		{
			var header = Match(_section, aText);
			if (!header.Success)
			{
				return false;
			}
			if (_skipping.Count >= MaxNicks)
			{
				_skipping.Clear();
			}
			if (Match(_skipSections, aText).Success)
			{
				_skipping.Add(aNick);
			}
			else
			{
				_skipping.Remove(aNick);
			}
			return true;
		}

		// a name the pattern can not read in time may be one to leave out
		bool IsExcluded(string aName)
		{
			try
			{
				return _exclude != null && _exclude.IsMatch(aName);
			}
			catch (RegexMatchTimeoutException)
			{
				return true;
			}
		}

		/// <summary>
		/// The day of a line, null when it names none. Without a year it is the last such day up to
		/// tomorrow (a network east of here): 31/12 read on 1 January was last year.
		/// </summary>
		/// <returns>false for a day that does not exist or is still to come</returns>
		static bool ReadDate(Match aLine, DateTime aToday, out DateTime? aPosted)
		{
			aPosted = null;
			if (!aLine.Groups["day"].Success)
			{
				return true;
			}
			int day, month, year;
			if (!Number(aLine.Groups["day"], out day) || !Number(aLine.Groups["month"], out month))
			{
				return false;
			}
			if (aLine.Groups["year"].Success)
			{
				if (!Number(aLine.Groups["year"], out year))
				{
					return false;
				}
				aPosted = ToDate(year < 100 ? year + 2000 : year, month, day);
				return aPosted <= aToday.AddDays(1);
			}
			for (year = aToday.Year + 1; year >= aToday.Year - 1; year--)
			{
				aPosted = ToDate(year, month, day);
				if (aPosted <= aToday.AddDays(1))
				{
					return true;
				}
			}
			return false;
		}

		static bool Number(Group aGroup, out int aNumber)
		{
			return int.TryParse(aGroup.Value, NumberStyles.None, CultureInfo.InvariantCulture, out aNumber);
		}

		// null for a day that does not exist
		static DateTime? ToDate(int aYear, int aMonth, int aDay)
		{
			bool exists = aYear >= 1 && aYear <= 9998 && aMonth >= 1 && aMonth <= 12 && aDay >= 1 && aDay <= DateTime.DaysInMonth(aYear, aMonth);
			return exists ? new DateTime(aYear, aMonth, aDay) : (DateTime?) null;
		}

		static Match Match(Regex aRegex, string aText)
		{
			try
			{
				return aRegex.Match(aText);
			}
			catch (RegexMatchTimeoutException)
			{
				return System.Text.RegularExpressions.Match.Empty;
			}
		}
	}
}
