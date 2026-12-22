//
//  BotSearch.cs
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
using System.Text;
using System.Text.RegularExpressions;
using log4net;

namespace XG.Plugin.Irc.Networks
{
	/// <summary>
	/// The live search of one network. Bots of many networks keep their lists to themselves and
	/// only answer "xdcc search"; this asks one random bot of a group at a time, at the pace of
	/// the queue, and turns the lines of its answer into packets, which the indexer API then finds.
	/// Tick runs on the IRC timer, OnMessage on the parser thread, Request on any thread.
	/// </summary>
	public class BotSearch
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(BotSearch));

		const int MaxQueryLength = 100;

		readonly NetworkDefinition _network;
		readonly SearchDefinition _settings;
		readonly SearchQueue _queue;
		readonly Func<DateTime> _now;
		readonly Random _random;
		readonly Regex _result;
		readonly Regex _noResult;
		readonly Dictionary<string, Regex> _groupNicks;
		readonly Parser.Types.Info.Packet _packets = new Parser.Types.Info.Packet();
		readonly object _lock = new object();

		SearchRequest _request;
		string _bot;
		DateTime _sentAt;
		DateTime _lastLineAt;
		int _lines;
		int _found;

		public BotSearch(NetworkDefinition aNetwork) : this(aNetwork, () => DateTime.Now, new Random()) {}

		public BotSearch(NetworkDefinition aNetwork, Func<DateTime> aNow, Random aRandom)
		{
			_network = aNetwork;
			_settings = aNetwork.Search;
			_now = aNow;
			_random = aRandom;
			_queue = new SearchQueue(_settings, aNow, aRandom);
			_result = NetworkDefinition.CompilePattern(_settings.Result);
			_noResult = _settings.NoResult != null ? NetworkDefinition.CompilePattern(_settings.NoResult) : null;
			_groupNicks = aNetwork.BotGroups.ToDictionary(g => g.Name, g => NetworkDefinition.CompilePattern(g.Nick), StringComparer.OrdinalIgnoreCase);
		}

		public NetworkDefinition Network
		{
			get { return _network; }
		}

		public SearchQueue Queue
		{
			get { return _queue; }
		}

		/// <summary>
		/// The title as it is sent: lower case words joined by the separator. File names drop
		/// apostrophes (Marvels.Agents), every other sign separates words.
		/// </summary>
		public string FormatQuery(string aTitle)
		{
			return FormatQuery(aTitle, _settings.Separator);
		}

		public static string FormatQuery(string aTitle, string aSeparator)
		{
			var words = new List<string>();
			var word = new StringBuilder();
			foreach (char c in (aTitle ?? "").ToLowerInvariant())
			{
				if (char.IsLetterOrDigit(c))
				{
					word.Append(c);
				}
				else if (c != '\'' && c != '’' && word.Length > 0)
				{
					words.Add(word.ToString());
					word.Clear();
				}
			}
			if (word.Length > 0)
			{
				words.Add(word.ToString());
			}

			var query = new StringBuilder();
			foreach (string w in words)
			{
				int length = query.Length + (query.Length > 0 ? aSeparator.Length : 0) + w.Length;
				if (length > MaxQueryLength)
				{
					break;
				}
				if (query.Length > 0)
				{
					query.Append(aSeparator);
				}
				query.Append(w);
			}
			return query.ToString();
		}

		/// <summary>
		/// Queues the title for every bot group offering one of the categories, or for all groups
		/// without categories, and returns the requests to wait for. Titles asked within
		/// cacheHours and refused requests are left out: the packets XG knows are the answer then.
		/// With a season the network's form of it is added (see NetworkDefinition.Season).
		/// </summary>
		public List<SearchRequest> Request(string aTitle, ICollection<string> aCategories, int? aSeason = null, bool aForGrab = false)
		{
			var requests = new List<SearchRequest>();
			string query = FormatQuery(_network.SearchTitle(aTitle, aSeason));
			if (query.Length == 0)
			{
				return requests;
			}
			foreach (var group in _network.BotGroups)
			{
				if (aCategories != null && aCategories.Count > 0 && !group.Categories.Any(aCategories.Contains))
				{
					continue;
				}
				string reason;
				var request = _queue.Request(group.Name, query, out reason, aForGrab);
				if (request != null)
				{
					requests.Add(request);
				}
				else
				{
					Log.Info("search " + _network.Id + " " + group.Name + " '" + query + "' not sent: " + reason);
				}
			}
			return requests;
		}

		/// <summary>
		/// Ends the answer XG waits for when it is complete, and asks the next bot when it is its turn.
		/// </summary>
		/// <param name="aChannelUsers">the nicks in the channels of the network</param>
		/// <param name="aSend">sends a private message to a nick</param>
		public void Tick(Func<IList<string>> aChannelUsers, Action<string, string> aSend)
		{
			lock (_lock)
			{
				if (_request != null)
				{
					CheckAnswer(aChannelUsers);
				}
				if (_request == null)
				{
					var next = _queue.Next();
					if (next != null)
					{
						Ask(next, aChannelUsers, aSend);
					}
				}
			}
		}

		/// <summary>
		/// A private message XG received. Every line of the asked bot keeps its answer open; true
		/// for a result or no-result line, which nothing else in XG has to read.
		/// </summary>
		public bool OnMessage(Model.Domain.Channel aChannel, string aNick, string aText)
		{
			lock (_lock)
			{
				if (_request == null || !string.Equals(aNick, _bot, StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
				_lines++;
				_lastLineAt = _now();

				var match = SafeMatch(_result, aText);
				if (match.Success)
				{
					int id;
					string name = match.Groups["name"].Value.Trim();
					if (int.TryParse(match.Groups["id"].Value, out id) && id > 0 && name.Length > 0)
					{
						_packets.AddPacket(aChannel, aNick, id, name, null);
						_found++;
					}
					return true;
				}
				if (_noResult != null && SafeMatch(_noResult, aText).Success)
				{
					Finish(true);
					return true;
				}
				return false;
			}
		}

		/// <summary>
		/// Gives up everything, nobody waits any more.
		/// </summary>
		public void Stop()
		{
			lock (_lock)
			{
				_request = null;
				_bot = null;
			}
			_queue.Clear();
		}

		void CheckAnswer(Func<IList<string>> aChannelUsers)
		{
			DateTime now = _now();
			if (now - _sentAt >= TimeSpan.FromSeconds(_settings.MaxSeconds))
			{
				Finish(_lines > 0);
			}
			else if (_lines == 0 && now - _sentAt >= TimeSpan.FromSeconds(_settings.ReplySeconds))
			{
				Log.Warn("search " + _network.Id + " " + _bot + " did not answer '" + _request.Query + "'");
				var request = _request;
				_request = null;
				_bot = null;
				if (Candidates(request, aChannelUsers()).Count > 0)
				{
					_queue.Retry(request);
				}
				else
				{
					_queue.Finish(request, false);
				}
			}
			else if (_lines > 0 && now - _lastLineAt >= TimeSpan.FromSeconds(_settings.QuietSeconds))
			{
				Finish(true);
			}
		}

		void Ask(SearchRequest aRequest, Func<IList<string>> aChannelUsers, Action<string, string> aSend)
		{
			var candidates = Candidates(aRequest, aChannelUsers());
			if (candidates.Count == 0)
			{
				Log.Info("search " + _network.Id + " " + aRequest + ": no bot of the group " + (aRequest.Asked.Count > 0 ? "left to ask" : "is online"));
				_queue.Finish(aRequest, false);
				return;
			}

			string bot = candidates[_random.Next(candidates.Count)];
			string command = _settings.Command.Replace("{query}", aRequest.Query);
			aRequest.Asked.Add(bot);
			try
			{
				aSend(bot, command);
			}
			catch (Exception ex)
			{
				Log.Warn("search " + _network.Id + " can not ask " + bot + ": " + ex.Message);
				_queue.Finish(aRequest, false);
				return;
			}
			Log.Info("search " + _network.Id + " asked " + bot + ": " + command);
			_queue.Sent();

			_request = aRequest;
			_bot = bot;
			_sentAt = _now();
			_lastLineAt = _sentAt;
			_lines = 0;
			_found = 0;
		}

		void Finish(bool aAnswered)
		{
			Log.Info("search " + _network.Id + " " + _bot + " answered '" + _request.Query + "': " + _found + " packets in " + _lines + " lines");
			var request = _request;
			_request = null;
			_bot = null;
			_queue.Finish(request, aAnswered);
		}

		/// <summary>
		/// The nicks of the request's group that were not asked yet, in a stable order.
		/// </summary>
		List<string> Candidates(SearchRequest aRequest, IEnumerable<string> aChannelUsers)
		{
			Regex nick;
			if (!_groupNicks.TryGetValue(aRequest.Group, out nick))
			{
				return new List<string>();
			}
			return aChannelUsers
				.Where(u => !string.IsNullOrEmpty(u) && !aRequest.Asked.Contains(u) && SafeMatch(nick, u).Success)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.OrderBy(u => u, StringComparer.OrdinalIgnoreCase)
				.ToList();
		}

		static Match SafeMatch(Regex aRegex, string aText)
		{
			try
			{
				return aRegex.Match(aText ?? "");
			}
			catch (RegexMatchTimeoutException)
			{
				return Match.Empty;
			}
		}
	}
}
