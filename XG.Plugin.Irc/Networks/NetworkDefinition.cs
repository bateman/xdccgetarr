//
//  NetworkDefinition.cs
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
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace XG.Plugin.Irc.Networks
{
	/// <summary>
	/// One IRC network, read from a JSON file of the networks folder: where it is, which
	/// channels to join and how a title search finds its packs: by asking its bots (the live
	/// search, with the limits that keep XG from flooding them) or on xdcc.eu.
	/// A definition never holds credentials.
	/// </summary>
	public class NetworkDefinition
	{
		public const string CategoryTv = "tv";
		public const string CategoryMovies = "movies";
		public const string CategoryMusic = "music";

		const string SeasonPlain = "{season}";
		const string SeasonPadded = "{season:2}";

		static readonly Regex ValidId = new Regex("^[a-z0-9][a-z0-9_-]{0,63}$");

		[JsonProperty("id")]
		public string Id { get; set; }

		[JsonProperty("name")]
		public string Name { get; set; }

		[JsonProperty("enabled")]
		public bool Enabled { get; set; }

		[JsonProperty("server")]
		public ServerDefinition Server { get; set; }

		[JsonProperty("channels")]
		public List<string> Channels { get; set; }

		/// <summary>
		/// How the bots are asked; without it XG only joins the channels.
		/// </summary>
		[JsonProperty("search")]
		public SearchDefinition Search { get; set; }

		[JsonProperty("botGroups")]
		public List<BotGroupDefinition> BotGroups { get; set; }

		/// <summary>
		/// Searched on xdcc.eu instead of asking the bots: one web request finds the packs of every
		/// such network, with their sizes, and no bot gets a message. Excludes search.
		/// </summary>
		[JsonProperty("xdccEu")]
		public XdccEuDefinition XdccEu { get; set; }

		/// <summary>
		/// How the release names of the network write a season, {season} or {season:2} for 3 or 03:
		/// "{season}x" for 3x01, "s{season:2}e" for S03E01. A search for a season or an episode adds
		/// it to the title, so the answer holds that season only; without it the title alone is searched.
		/// </summary>
		[JsonProperty("season")]
		public string Season { get; set; }

		/// <summary>
		/// The bots that post the new releases of the network in a channel, for the RSS feed.
		/// </summary>
		[JsonProperty("showcases")]
		public List<ShowcaseDefinition> Showcases { get; set; }

		/// <summary>
		/// The name of the file the definition was read from, set by NetworkDefinitions.Load. Internal, so that
		/// JSON can not set it and a "fileName" field is still refused as unknown.
		/// </summary>
		internal string FileName { get; set; }

		public NetworkDefinition()
		{
			Enabled = true;
			Channels = new List<string>();
			BotGroups = new List<BotGroupDefinition>();
			Showcases = new List<ShowcaseDefinition>();
		}

		public static NetworkDefinition FromJson(string aJson)
		{
			// a misspelled field must not be ignored silently, it would fall back to a default
			var settings = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error };
			var definition = JsonConvert.DeserializeObject<NetworkDefinition>(aJson, settings);
			if (definition == null)
			{
				throw new JsonException("empty definition");
			}
			return definition;
		}

		/// <summary>
		/// Everything wrong with the definition, empty if it can be used.
		/// </summary>
		public List<string> Validate()
		{
			var errors = new List<string>();
			if (Id == null || !ValidId.IsMatch(Id))
			{
				errors.Add("id must be lower case letters, digits, - or _");
			}
			if (Server == null || string.IsNullOrWhiteSpace(Server.Host) || Server.Host.Trim().Any(char.IsWhiteSpace))
			{
				errors.Add("server.host is missing");
			}
			else if (Server.Port < 1 || Server.Port > 65535)
			{
				errors.Add("server.port must be between 1 and 65535");
			}
			if (Channels == null || Channels.Count == 0)
			{
				errors.Add("channels is empty");
			}
			else if (Channels.Any(c => string.IsNullOrWhiteSpace(c) || !c.StartsWith("#", StringComparison.Ordinal) || c.Any(char.IsWhiteSpace)))
			{
				// XG only knows # channels
				errors.Add("every channel must start with # and have no spaces");
			}
			if (Search != null)
			{
				errors.AddRange(Search.Validate());
				if (BotGroups == null || BotGroups.Count == 0)
				{
					errors.Add("search needs at least one entry in botGroups");
				}
			}
			if (XdccEu != null)
			{
				// asking the bots as well would undo what xdcc.eu saves them
				if (Search != null)
				{
					errors.Add("search and xdccEu exclude each other");
				}
				errors.AddRange(XdccEu.Validate());
			}
			if (Season != null)
			{
				string rest = Season.Replace(SeasonPadded, "").Replace(SeasonPlain, "");
				if (rest == Season || rest.Length > 8 || !rest.All(char.IsLetterOrDigit))
				{
					errors.Add("season must contain {season} or {season:2}, otherwise only letters and digits");
				}
			}
			if (BotGroups != null)
			{
				foreach (var group in BotGroups)
				{
					errors.AddRange(group == null ? new List<string> { "botGroups has an empty entry" } : group.Validate());
				}
				var names = BotGroups.Where(g => g != null && g.Name != null).Select(g => g.Name.ToLowerInvariant()).ToList();
				if (names.Distinct().Count() != names.Count)
				{
					errors.Add("botGroups names must be unique");
				}
			}
			foreach (var showcase in Showcases ?? new List<ShowcaseDefinition>())
			{
				errors.AddRange(showcase == null ? new List<string> { "showcases has an empty entry" } : showcase.Validate(Channels));
			}
			return errors;
		}

		/// <summary>
		/// The title of a search, followed by the season in the network's own form when the
		/// search names one and the definition says how release names write it.
		/// </summary>
		public string SearchTitle(string aTitle, int? aSeason)
		{
			if (aSeason == null || aSeason < 0 || Season == null)
			{
				return aTitle;
			}
			string season = Season
				.Replace(SeasonPadded, aSeason.Value.ToString("D2", CultureInfo.InvariantCulture))
				.Replace(SeasonPlain, aSeason.Value.ToString(CultureInfo.InvariantCulture));
			return aTitle + " " + season;
		}

		/// <summary>
		/// Compiles a pattern of a definition. Bot messages are matched against it, so a
		/// pathological pattern must not hang XG.
		/// </summary>
		public static Regex CompilePattern(string aPattern, int aTimeoutMilliseconds = 1000)
		{
			return new Regex(aPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(aTimeoutMilliseconds));
		}

		internal static string PatternError(string aField, string aPattern)
		{
			if (string.IsNullOrEmpty(aPattern))
			{
				return aField + " is missing";
			}
			try
			{
				CompilePattern(aPattern);
				return null;
			}
			catch (ArgumentException ex)
			{
				return aField + " is not a valid regular expression: " + ex.Message;
			}
		}

		public override string ToString()
		{
			return Id;
		}
	}

	public class ServerDefinition
	{
		[JsonProperty("host")]
		public string Host { get; set; }

		/// <summary>
		/// 6697 means TLS with a valid certificate, like everywhere in XG.
		/// </summary>
		[JsonProperty("port")]
		public int Port { get; set; }

		public ServerDefinition()
		{
			Port = 6667;
		}
	}

	/// <summary>
	/// The search page of xdcc.eu. Its rows name the server, which has to be server.host,
	/// and the channel, which has to be one of channels.
	/// </summary>
	public class XdccEuDefinition
	{
		public const string DefaultUrl = "https://www.xdcc.eu/search.php";

		/// <summary>
		/// Only the lab sets it, to a page of its own.
		/// </summary>
		[JsonProperty("url")]
		public string Url { get; set; }

		public XdccEuDefinition()
		{
			Url = DefaultUrl;
		}

		internal List<string> Validate()
		{
			Uri uri;
			if (string.IsNullOrWhiteSpace(Url) || !Uri.TryCreate(Url, UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) || !string.IsNullOrEmpty(uri.Query))
			{
				return new List<string> { "xdccEu.url must be an http or https address without a query" };
			}
			return new List<string>();
		}
	}

	/// <summary>
	/// How a bot is asked and how its answer looks. The defaults are those of iroffer-dinoex;
	/// the limits are kept low on purpose, a person does not search more often.
	/// </summary>
	public class SearchDefinition
	{
		/// <summary>
		/// The private message sent to the bot; {query} is the title, its words joined by the separator.
		/// </summary>
		[JsonProperty("command")]
		public string Command { get; set; }

		[JsonProperty("separator")]
		public string Separator { get; set; }

		/// <summary>
		/// A line of the answer with one pack; needs the groups "id" and "name".
		/// </summary>
		[JsonProperty("result")]
		public string Result { get; set; }

		/// <summary>
		/// A line saying nothing was found, which ends the answer early; optional.
		/// </summary>
		[JsonProperty("noResult")]
		public string NoResult { get; set; }

		/// <summary>
		/// No search before the channels were joined this long ago.
		/// </summary>
		[JsonProperty("warmupSeconds")]
		public int WarmupSeconds { get; set; }

		/// <summary>
		/// Between two messages to the bots of this network, plus a random part of up to jitterSeconds.
		/// </summary>
		[JsonProperty("minIntervalSeconds")]
		public int MinIntervalSeconds { get; set; }

		[JsonProperty("jitterSeconds")]
		public int JitterSeconds { get; set; }

		/// <summary>
		/// Messages to the bots of this network in 24 hours.
		/// </summary>
		[JsonProperty("maxPerDay")]
		public int MaxPerDay { get; set; }

		/// <summary>
		/// Searches waiting for their turn; more are refused, the indexer gets the packets XG already knows.
		/// </summary>
		[JsonProperty("queueLimit")]
		public int QueueLimit { get; set; }

		/// <summary>
		/// A title is not asked again for this long.
		/// </summary>
		[JsonProperty("cacheHours")]
		public double CacheHours { get; set; }

		/// <summary>
		/// A bot that has not said anything after this long is taken for gone, another one of its group is asked.
		/// </summary>
		[JsonProperty("replySeconds")]
		public int ReplySeconds { get; set; }

		/// <summary>
		/// The answer is complete when the bot is silent this long after its last line.
		/// </summary>
		[JsonProperty("quietSeconds")]
		public int QuietSeconds { get; set; }

		[JsonProperty("maxSeconds")]
		public int MaxSeconds { get; set; }

		public SearchDefinition()
		{
			Command = "xdcc search {query}";
			Separator = " ";
			Result = "^\\s*-?\\s*Pack #(?<id>\\d+) matches, \"(?<name>.+)\"\\s*$";
			WarmupSeconds = 120;
			MinIntervalSeconds = 60;
			JitterSeconds = 30;
			MaxPerDay = 100;
			QueueLimit = 5;
			CacheHours = 6;
			ReplySeconds = 30;
			QuietSeconds = 15;
			MaxSeconds = 120;
		}

		internal List<string> Validate()
		{
			var errors = new List<string>();
			// a line break would send a second IRC command
			if (string.IsNullOrWhiteSpace(Command) || !Command.Contains("{query}") || Command.Any(char.IsControl))
			{
				errors.Add("search.command must contain {query} and no control characters");
			}
			if (Separator == null || Separator.Length != 1 || char.IsControl(Separator[0]))
			{
				errors.Add("search.separator must be one character");
			}
			string error = NetworkDefinition.PatternError("search.result", Result);
			if (error != null)
			{
				errors.Add(error);
			}
			else
			{
				var names = NetworkDefinition.CompilePattern(Result).GetGroupNames();
				if (!names.Contains("id") || !names.Contains("name"))
				{
					errors.Add("search.result needs the groups (?<id>...) and (?<name>...)");
				}
			}
			if (NoResult != null)
			{
				error = NetworkDefinition.PatternError("search.noResult", NoResult);
				if (error != null)
				{
					errors.Add(error);
				}
			}
			if (WarmupSeconds < 0 || MinIntervalSeconds < 1 || JitterSeconds < 0 || CacheHours < 0)
			{
				errors.Add("search: warmupSeconds, jitterSeconds and cacheHours must not be negative, minIntervalSeconds at least 1");
			}
			if (MaxPerDay < 1 || QueueLimit < 1)
			{
				errors.Add("search: maxPerDay and queueLimit must be at least 1");
			}
			if (ReplySeconds < 1 || QuietSeconds < 1 || MaxSeconds < QuietSeconds)
			{
				errors.Add("search: replySeconds and quietSeconds must be at least 1, maxSeconds at least quietSeconds");
			}
			return errors;
		}
	}

	/// <summary>
	/// Bots that carry the same files, like ArA|SerieTv|01 and ArA|SerieTv|02: one of them is asked.
	/// </summary>
	public class BotGroupDefinition
	{
		[JsonProperty("name")]
		public string Name { get; set; }

		/// <summary>
		/// A regular expression for the nicks of the group.
		/// </summary>
		[JsonProperty("nick")]
		public string Nick { get; set; }

		/// <summary>
		/// What the group offers: tv, movies, music or more of them; a search only goes to the groups of its category.
		/// </summary>
		[JsonProperty("categories")]
		public List<string> Categories { get; set; }

		public BotGroupDefinition()
		{
			Categories = new List<string>();
		}

		internal List<string> Validate()
		{
			var errors = new List<string>();
			if (string.IsNullOrWhiteSpace(Name))
			{
				errors.Add("every bot group needs a name");
			}
			string error = NetworkDefinition.PatternError("bot group " + Name + " nick", Nick);
			if (error != null)
			{
				errors.Add(error);
			}
			if (Categories == null || Categories.Count == 0 || Categories.Any(c => c != NetworkDefinition.CategoryTv && c != NetworkDefinition.CategoryMovies && c != NetworkDefinition.CategoryMusic))
			{
				errors.Add("bot group " + Name + " categories must be tv, movies or music");
			}
			return errors;
		}
	}

	/// <summary>
	/// A bot that posts the new releases of the network in a channel, one name a line. Only the
	/// lines of this nick in this channel are read, and other bots or people post there too.
	/// </summary>
	public class ShowcaseDefinition
	{
		/// <summary>
		/// One of the definition's channels.
		/// </summary>
		[JsonProperty("channel")]
		public string Channel { get; set; }

		/// <summary>
		/// A regular expression for the nick of the bot.
		/// </summary>
		[JsonProperty("nick")]
		public string Nick { get; set; }

		/// <summary>
		/// A line with a release: the group "name", and "day" and "month" (and "year") of its date
		/// if it has one.
		/// </summary>
		[JsonProperty("line")]
		public string Line { get; set; }

		/// <summary>
		/// What the channel carries: tv, movies, music or more of them. It decides for a name that
		/// does not tell itself.
		/// </summary>
		[JsonProperty("categories")]
		public List<string> Categories { get; set; }

		/// <summary>
		/// A regular expression for the names to leave out; optional.
		/// </summary>
		[JsonProperty("exclude")]
		public string Exclude { get; set; }

		/// <summary>
		/// The header line of a section, only read for skipSections.
		/// </summary>
		[JsonProperty("section")]
		public string Section { get; set; }

		/// <summary>
		/// A regular expression for the headers whose lines are left out, up to the next header; optional.
		/// </summary>
		[JsonProperty("skipSections")]
		public string SkipSections { get; set; }

		public ShowcaseDefinition()
		{
			Line = "^\\[(?<day>\\d{1,2})/(?<month>\\d{1,2})\\]\\s+(?<name>\\S.*\\S)$";
			Section = "^\\[#?\\S+\\s+(?<name>[^\\]]+)\\]$";
			Categories = new List<string>();
		}

		internal List<string> Validate(ICollection<string> aChannels)
		{
			var errors = new List<string>();
			string name = "showcase " + Channel;
			if (aChannels == null || !aChannels.Contains(Channel, StringComparer.OrdinalIgnoreCase))
			{
				errors.Add(name + ": channel must be one of channels");
			}
			errors.AddRange(new[]
			{
				NetworkDefinition.PatternError(name + " nick", Nick),
				NetworkDefinition.PatternError(name + " section", Section),
				Exclude != null ? NetworkDefinition.PatternError(name + " exclude", Exclude) : null,
				SkipSections != null ? NetworkDefinition.PatternError(name + " skipSections", SkipSections) : null
			}.Where(e => e != null));
			string error = NetworkDefinition.PatternError(name + " line", Line);
			if (error != null)
			{
				errors.Add(error);
			}
			else
			{
				var groups = NetworkDefinition.CompilePattern(Line).GetGroupNames();
				if (!groups.Contains("name") || groups.Contains("day") != groups.Contains("month"))
				{
					errors.Add(name + " line needs the group (?<name>...), and (?<day>...) and (?<month>...) or neither");
				}
			}
			if (Categories != null && Categories.Any(c => c != NetworkDefinition.CategoryTv && c != NetworkDefinition.CategoryMovies && c != NetworkDefinition.CategoryMusic))
			{
				errors.Add(name + " categories must be tv, movies or music");
			}
			return errors;
		}
	}
}
