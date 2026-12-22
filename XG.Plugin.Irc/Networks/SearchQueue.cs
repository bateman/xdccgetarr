//
//  SearchQueue.cs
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
using System.Threading;

namespace XG.Plugin.Irc.Networks
{
	/// <summary>
	/// One question for one bot group, shared by everybody who asked the same while it waits.
	/// </summary>
	public class SearchRequest
	{
		readonly ManualResetEvent _done = new ManualResetEvent(false);

		public string Group { get; private set; }

		/// <summary>
		/// The query as sent to the bot.
		/// </summary>
		public string Query { get; private set; }

		/// <summary>
		/// The bots already asked, another one is asked if one does not answer.
		/// </summary>
		public HashSet<string> Asked { get; private set; }

		/// <summary>
		/// Only grabs of showcase items wait for it, which may use a third of the day's limit.
		/// </summary>
		public bool ForGrab { get; internal set; }

		public SearchRequest(string aGroup, string aQuery)
		{
			Group = aGroup;
			Query = aQuery;
			Asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		}

		/// <summary>
		/// Set when the answer is complete, or when the request was given up.
		/// </summary>
		public WaitHandle Done
		{
			get { return _done; }
		}

		public bool IsDone
		{
			get { return _done.WaitOne(0); }
		}

		/// <summary>
		/// A bot answered, also that it has nothing; false when the request was given up.
		/// </summary>
		public bool Answered { get; private set; }

		internal string Key
		{
			get { return SearchQueue.Key(Group, Query); }
		}

		internal void Complete(bool aAnswered = false)
		{
			Answered = aAnswered;
			_done.Set();
		}

		public override string ToString()
		{
			return Group + ": " + Query;
		}
	}

	/// <summary>
	/// The searches of one network: one at a time, at least minIntervalSeconds plus a random
	/// part apart, at most maxPerDay in 24 hours, a few waiting at most, and each query once
	/// in cacheHours. Thread safe; the clock and the random source can be replaced for tests.
	/// </summary>
	public class SearchQueue
	{
		readonly SearchDefinition _settings;
		readonly Func<DateTime> _now;
		readonly Random _random;
		readonly object _lock = new object();

		readonly List<SearchRequest> _waiting = new List<SearchRequest>();
		readonly Dictionary<string, DateTime> _answered = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
		readonly Queue<DateTime> _sent = new Queue<DateTime>();
		readonly Queue<DateTime> _sentForGrabs = new Queue<DateTime>();
		SearchRequest _running;
		DateTime _nextSend = DateTime.MinValue;

		public SearchQueue(SearchDefinition aSettings, Func<DateTime> aNow, Random aRandom)
		{
			_settings = aSettings;
			_now = aNow;
			_random = aRandom;
		}

		public int Waiting
		{
			get { lock (_lock) { return _waiting.Count; } }
		}

		public SearchRequest Running
		{
			get { lock (_lock) { return _running; } }
		}

		/// <summary>
		/// The request to wait for: the one already waiting or running for the same query, or a
		/// new one. Null if the query was answered within cacheHours, or if it is refused because
		/// the queue is full or the daily limit is reached.
		/// </summary>
		/// <param name="aForGrab">for a grab of a showcase item: at most a third of the daily limit goes to these</param>
		public SearchRequest Request(string aGroup, string aQuery, out string aReason, bool aForGrab = false)
		{
			lock (_lock)
			{
				string key = Key(aGroup, aQuery);
				aReason = null;
				if (_running != null && SameKey(_running.Key, key))
				{
					_running.ForGrab &= aForGrab;
					return _running;
				}
				var waiting = _waiting.FirstOrDefault(r => SameKey(r.Key, key));
				if (waiting != null)
				{
					if (waiting.ForGrab && !aForGrab)
					{
						waiting.ForGrab = false;
						_waiting.Remove(waiting);
						Enqueue(waiting);
					}
					return waiting;
				}
				DateTime answered;
				if (_answered.TryGetValue(key, out answered) && _now() - answered < TimeSpan.FromHours(_settings.CacheHours))
				{
					aReason = "asked at " + answered.ToString("HH:mm") + ", the packets found then are used";
					return null;
				}
				if (InLastDay(_sent) >= _settings.MaxPerDay)
				{
					aReason = "the limit of " + _settings.MaxPerDay + " searches in 24 hours is reached";
					return null;
				}
				if (aForGrab && InLastDay(_sentForGrabs) >= _settings.MaxPerDay / 3)
				{
					aReason = "the limit of " + _settings.MaxPerDay / 3 + " searches in 24 hours for grabs of showcase items is reached";
					return null;
				}
				// grabs come by themselves and in bursts: a search neither waits behind them nor is refused for them
				int ahead = _waiting.Count(r => aForGrab || !r.ForGrab);
				if (ahead >= _settings.QueueLimit)
				{
					aReason = ahead + " searches are already waiting";
					return null;
				}
				var request = new SearchRequest(aGroup, aQuery) { ForGrab = aForGrab };
				Enqueue(request);
				return request;
			}
		}

		/// <summary>
		/// The request whose turn it is, which becomes the running one; null while one is running,
		/// before the interval since the last message passed, or if nothing waits.
		/// </summary>
		public SearchRequest Next()
		{
			var refused = new List<SearchRequest>();
			SearchRequest next = null;
			lock (_lock)
			{
				if (_running == null && _waiting.Count > 0 && _now() >= _nextSend)
				{
					// nobody should wait for searches which will not be sent today
					if (InLastDay(_sent) >= _settings.MaxPerDay)
					{
						refused.AddRange(_waiting);
					}
					else if (InLastDay(_sentForGrabs) >= _settings.MaxPerDay / 3)
					{
						refused.AddRange(_waiting.Where(r => r.ForGrab));
					}
					_waiting.RemoveAll(refused.Contains);
					if (_waiting.Count > 0)
					{
						next = _waiting[0];
						_waiting.RemoveAt(0);
						_running = next;
					}
				}
			}
			foreach (var request in refused)
			{
				request.Complete();
			}
			return next;
		}

		/// <summary>
		/// The running request was sent to a bot: the next message has to wait.
		/// </summary>
		public void Sent()
		{
			lock (_lock)
			{
				DateTime now = _now();
				_sent.Enqueue(now);
				if (_running != null && _running.ForGrab)
				{
					_sentForGrabs.Enqueue(now);
				}
				_nextSend = now.AddSeconds(_settings.MinIntervalSeconds + _random.Next(_settings.JitterSeconds + 1));
			}
		}

		/// <summary>
		/// The request is over. Only an answered query is cached, a bot that was not there
		/// must not keep the title from being asked again.
		/// </summary>
		public void Finish(SearchRequest aRequest, bool aAnswered)
		{
			lock (_lock)
			{
				if (_running == aRequest)
				{
					_running = null;
				}
				else
				{
					_waiting.Remove(aRequest);
				}
				if (aAnswered)
				{
					_answered[aRequest.Key] = _now();
				}
				PruneAnswered();
			}
			aRequest.Complete(aAnswered);
		}

		/// <summary>
		/// The asked bot did not answer: the request goes first again, for another bot of its group; a grab after the searches.
		/// </summary>
		public void Retry(SearchRequest aRequest)
		{
			lock (_lock)
			{
				if (_running == aRequest)
				{
					_running = null;
					_waiting.Insert(aRequest.ForGrab ? _waiting.Count(r => !r.ForGrab) : 0, aRequest);
				}
			}
		}

		/// <summary>
		/// Gives up every request, nobody waits for them any more.
		/// </summary>
		public void Clear()
		{
			List<SearchRequest> all;
			lock (_lock)
			{
				all = new List<SearchRequest>(_waiting);
				if (_running != null)
				{
					all.Add(_running);
				}
				_waiting.Clear();
				_running = null;
			}
			foreach (var request in all)
			{
				request.Complete();
			}
		}

		internal static string Key(string aGroup, string aQuery)
		{
			return aGroup + "\n" + aQuery;
		}

		static bool SameKey(string aKey, string aOther)
		{
			return string.Equals(aKey, aOther, StringComparison.OrdinalIgnoreCase);
		}

		// the searches come first, then the grabs
		void Enqueue(SearchRequest aRequest)
		{
			_waiting.Insert(aRequest.ForGrab ? _waiting.Count : _waiting.Count(r => !r.ForGrab), aRequest);
		}

		int InLastDay(Queue<DateTime> aSent)
		{
			DateTime dayAgo = _now().AddDays(-1);
			while (aSent.Count > 0 && aSent.Peek() <= dayAgo)
			{
				aSent.Dequeue();
			}
			return aSent.Count;
		}

		void PruneAnswered()
		{
			DateTime oldest = _now().AddHours(-_settings.CacheHours);
			foreach (string key in _answered.Where(a => a.Value < oldest).Select(a => a.Key).ToList())
			{
				_answered.Remove(key);
			}
		}
	}
}
