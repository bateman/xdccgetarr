//
//  XdccEu.cs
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
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using XG.Business.Helper;
using XG.Model.Domain;
using log4net;

namespace XG.Plugin.Irc.Networks
{
	/// <summary>
	/// One row of an xdcc.eu search page: a pack of a bot in a channel of a server.
	/// </summary>
	public class XdccEuRow
	{
		public string Host { get; set; }
		public string Channel { get; set; }
		public string Bot { get; set; }
		public int Pack { get; set; }
		public Int64? Size { get; set; }
		public string Name { get; set; }
	}

	/// <summary>
	/// Reads the search page of xdcc.eu: a table of Network, Channel, Bot, Slot #, Gets, Size and
	/// Name, whose channel cell carries the server and the channel in data-s and data-c.
	/// </summary>
	public static class XdccEuPage
	{
		static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(5);
		static readonly Regex Row = new Regex("<tr(?:\\s[^>]*)?>(.*?)</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase, MatchTimeout);
		static readonly Regex Cell = new Regex("<td(?:\\s[^>]*)?>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase, MatchTimeout);
		static readonly Regex Tag = new Regex("<[^>]*>", RegexOptions.Singleline, MatchTimeout);
		static readonly Regex Host = new Regex("\\sdata-s=\"([^\"]*)\"", RegexOptions.IgnoreCase, MatchTimeout);
		static readonly Regex ChannelName = new Regex("\\sdata-c=\"([^\"]*)\"", RegexOptions.IgnoreCase, MatchTimeout);
		static readonly Regex SizeText = new Regex("^(\\d+(?:\\.\\d+)?)\\s*([KMGT]?)i?B?$", RegexOptions.IgnoreCase, MatchTimeout);
		static readonly Regex Truncated = new Regex("more than \\d+ results", RegexOptions.IgnoreCase, MatchTimeout);
		static readonly Regex Blank = new Regex("[\\s\\p{C}]+", RegexOptions.None, MatchTimeout);

		/// <summary>
		/// The rows of the page; aTruncated is true when xdcc.eu found more than it shows.
		/// Rows without server, channel, bot, pack number or name are left out.
		/// </summary>
		public static List<XdccEuRow> Parse(string aHtml, out bool aTruncated)
		{
			aTruncated = Truncated.IsMatch(aHtml);
			var rows = new List<XdccEuRow>();
			foreach (Match row in Row.Matches(aHtml))
			{
				// the header row has th cells
				var cells = Cell.Matches(row.Groups[1].Value).Cast<Match>().Select(m => m.Groups[1].Value).ToList();
				if (cells.Count < 7)
				{
					continue;
				}
				int pack;
				var parsed = new XdccEuRow
				{
					Host = Attribute(Host, cells[1]),
					Channel = Attribute(ChannelName, cells[1]),
					Bot = Text(cells[2]),
					Size = ParseSize(Text(cells[5])),
					Name = Text(cells[6])
				};
				if (parsed.Host == null || parsed.Channel == null || parsed.Bot.Length == 0 || parsed.Name.Length == 0
					|| !int.TryParse(Text(cells[3]).TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out pack) || pack <= 0)
				{
					continue;
				}
				parsed.Pack = pack;
				rows.Add(parsed);
			}
			return rows;
		}

		/// <summary>
		/// 449M, 7.7G or 850K in bytes, 1024 based like iroffer; null if it is none of these.
		/// </summary>
		public static Int64? ParseSize(string aText)
		{
			var match = SizeText.Match(aText.Trim());
			double number;
			if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number))
			{
				return null;
			}
			string unit = match.Groups[2].Value.ToUpperInvariant();
			int power = unit.Length == 0 ? 0 : "KMGT".IndexOf(unit[0]) + 1;
			return (Int64) Math.Round(number * Math.Pow(1024, power));
		}

		static string Attribute(Regex aAttribute, string aHtml)
		{
			var match = aAttribute.Match(aHtml);
			string value = match.Success ? OneLine(WebUtility.HtmlDecode(match.Groups[1].Value)) : "";
			return value.Length > 0 ? value : null;
		}

		static string Text(string aHtml)
		{
			return OneLine(WebUtility.HtmlDecode(Tag.Replace(aHtml, "")));
		}

		// a browser shows a line break or a tab in a cell as one space; and the log, where hosts
		// and bots of the page are written, must not get a line of the page's own
		static string OneLine(string aText)
		{
			return Blank.Replace(aText, " ").Trim();
		}
	}

	/// <summary>
	/// Asks xdcc.eu for the packs of a title, one request at a time and not too often: the same
	/// query is not asked again for CacheTime, and there are at most MaxPerDay requests in 24 hours.
	/// Search runs on the thread of the indexer request.
	/// </summary>
	public class XdccEuSearch
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(XdccEuSearch));

		// shortcut: fixed limits for the one site, a few searches an hour; make them settings when somebody needs others
		public static readonly TimeSpan CacheTime = TimeSpan.FromHours(6);
		public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(5);
		public const int MaxPerDay = 300;
		public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

		// xdcc.eu stops at 1000 rows, about 800 KB
		const int MaxPageChars = 4 * 1024 * 1024;

		readonly Func<string, TimeSpan, string> _fetch;
		readonly Func<DateTime> _now;
		readonly Action<TimeSpan> _sleep;
		readonly object _lock = new object();
		readonly Dictionary<string, DateTime> _answered = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
		readonly Queue<DateTime> _sent = new Queue<DateTime>();
		readonly Queue<DateTime> _sentForGrabs = new Queue<DateTime>();
		DateTime _lastSent = DateTime.MinValue;

		public XdccEuSearch() : this(Fetch, () => DateTime.Now, Thread.Sleep) {}

		/// <param name="aFetch">returns the page of an address, waiting at most the given time</param>
		public XdccEuSearch(Func<string, TimeSpan, string> aFetch, Func<DateTime> aNow, Action<TimeSpan> aSleep)
		{
			_fetch = aFetch;
			_now = aNow;
			_sleep = aSleep;
		}

		/// <summary>
		/// The rows xdcc.eu has for the query, null when it was not asked: the query was answered
		/// within CacheTime, the daily limit is reached, the wait would end first or the request failed.
		/// Then the packets XG already knows are the answer.
		/// </summary>
		/// <param name="aForGrab">for a grab of a showcase item: at most a third of the daily limit goes to these</param>
		public List<XdccEuRow> Search(string aUrl, string aQuery, TimeSpan aMaxWait, bool aForGrab = false)
		{
			DateTime deadline = _now() + aMaxWait;
			if (aMaxWait <= TimeSpan.Zero || !Monitor.TryEnter(_lock, aMaxWait))
			{
				Log.Info("xdcc.eu '" + aQuery + "' not asked, another request took all the time");
				return null;
			}
			try
			{
				string url = aUrl + "?searchkey=" + Uri.EscapeDataString(aQuery);
				DateTime now = _now();
				DateTime answered;
				if (_answered.TryGetValue(url, out answered) && now - answered < CacheTime)
				{
					Log.Info("xdcc.eu '" + aQuery + "' not asked, answered at " + answered.ToString("HH:mm"));
					return null;
				}
				if (InLastDay(_sent, now) >= MaxPerDay)
				{
					Log.Warn("xdcc.eu '" + aQuery + "' not asked, limit of " + MaxPerDay + " requests in 24 hours");
					return null;
				}
				if (aForGrab && InLastDay(_sentForGrabs, now) >= MaxPerDay / 3)
				{
					Log.Warn("xdcc.eu '" + aQuery + "' not asked, limit of " + MaxPerDay / 3 + " requests in 24 hours for grabs of showcase items");
					return null;
				}
				TimeSpan wait = _lastSent + MinInterval - now;
				if (wait > TimeSpan.Zero)
				{
					if (now + wait >= deadline)
					{
						Log.Info("xdcc.eu '" + aQuery + "' not asked, its turn comes too late");
						return null;
					}
					_sleep(wait);
					now = _now();
				}
				TimeSpan left = deadline - now;
				_lastSent = now;
				_sent.Enqueue(now);
				if (aForGrab)
				{
					_sentForGrabs.Enqueue(now);
				}

				List<XdccEuRow> rows;
				bool truncated;
				try
				{
					rows = XdccEuPage.Parse(_fetch(url, left < RequestTimeout ? left : RequestTimeout), out truncated);
				}
				catch (WebException ex)
				{
					Log.Warn("xdcc.eu '" + aQuery + "' failed: " + ex.Message);
					return null;
				}
				catch (IOException ex)
				{
					Log.Warn("xdcc.eu '" + aQuery + "' failed: " + ex.Message);
					return null;
				}
				catch (RegexMatchTimeoutException)
				{
					Log.Warn("xdcc.eu '" + aQuery + "' returned a page XG can not read in time");
					return null;
				}

				foreach (string old in _answered.Where(a => now - a.Value >= CacheTime).Select(a => a.Key).ToList())
				{
					_answered.Remove(old);
				}
				_answered[url] = now;
				if (truncated)
				{
					Log.Warn("xdcc.eu found more for '" + aQuery + "' than it shows, a season in the network definition narrows it down");
				}
				return rows;
			}
			finally
			{
				Monitor.Exit(_lock);
			}
		}

		static int InLastDay(Queue<DateTime> aSent, DateTime aNow)
		{
			while (aSent.Count > 0 && aNow - aSent.Peek() >= TimeSpan.FromDays(1))
			{
				aSent.Dequeue();
			}
			return aSent.Count;
		}

		/// <summary>
		/// Adds the packs of the rows that belong to the network: on its server, in one of its
		/// channels, from a bot that is in that channel now (xdcc.eu keeps bots that left for days).
		/// Returns how many rows were added.
		/// </summary>
		/// <param name="aChannelUsers">the nicks in a channel of the server</param>
		/// <param name="aAbsent">gets "bot in channel" for each row left out because its bot is not there</param>
		public static int AddPacks(IEnumerable<XdccEuRow> aRows, NetworkDefinition aNetwork, Server aServer, Func<string, IList<string>> aChannelUsers, Parser.Types.Info.Packet aPackets, ICollection<string> aAbsent = null)
		{
			string host = NetworkDefinitions.HostName(aNetwork);
			var channels = new HashSet<string>(aNetwork.Channels, StringComparer.OrdinalIgnoreCase);
			var users = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
			int added = 0;
			foreach (var row in aRows)
			{
				if (!string.Equals(row.Host, host, StringComparison.OrdinalIgnoreCase) || !channels.Contains(row.Channel))
				{
					continue;
				}
				HashSet<string> nicks;
				if (!users.TryGetValue(row.Channel, out nicks))
				{
					nicks = new HashSet<string>(aChannelUsers(row.Channel), StringComparer.OrdinalIgnoreCase);
					users[row.Channel] = nicks;
				}
				var channel = aServer.Channel(row.Channel);
				if (channel == null || !nicks.Contains(row.Bot))
				{
					if (aAbsent != null)
					{
						aAbsent.Add(row.Bot + " in " + row.Channel);
					}
					continue;
				}
				aPackets.AddPacket(channel, row.Bot, row.Pack, row.Name, row.Size);
				added++;
			}
			return added;
		}

		/// <summary>
		/// The hosts xdcc.eu writes for the network's own channels when they differ from its
		/// server.host, which keeps every row of the network out. Rows of other channels tell
		/// nothing: a network often just does not have the title.
		/// </summary>
		public static List<string> OtherHosts(IEnumerable<XdccEuRow> aRows, NetworkDefinition aNetwork)
		{
			string host = NetworkDefinitions.HostName(aNetwork);
			var channels = new HashSet<string>(aNetwork.Channels, StringComparer.OrdinalIgnoreCase);
			return aRows
				.Where(r => channels.Contains(r.Channel) && !string.Equals(r.Host, host, StringComparison.OrdinalIgnoreCase))
				.Select(r => r.Host)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.Take(3)
				.ToList();
		}

		static string Fetch(string aUrl, TimeSpan aTimeout)
		{
			var request = (HttpWebRequest) WebRequest.Create(aUrl);
			int timeout = (int) Math.Max(1000, aTimeout.TotalMilliseconds);
			request.Timeout = timeout;
			request.ReadWriteTimeout = timeout;
			request.UserAgent = "Mozilla/5.0 (compatible; XG)";
			request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
			// a redirect could send XG to a service next to it, on 127.0.0.1 of the VPN container; xdcc.eu answers https without one
			request.AllowAutoRedirect = false;
			request.ServerCertificateValidationCallback = CertificateValidation.For(request.RequestUri.Host);
			using (var response = (HttpWebResponse) request.GetResponse())
			using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
			{
				if (response.StatusCode != HttpStatusCode.OK)
				{
					throw new WebException("xdcc.eu answered " + (int) response.StatusCode + " " + response.StatusDescription);
				}
				var page = new StringBuilder();
				var buffer = new char[64 * 1024];
				int read;
				while (page.Length < MaxPageChars && (read = reader.Read(buffer, 0, buffer.Length)) > 0)
				{
					page.Append(buffer, 0, read);
				}
				return page.ToString();
			}
		}
	}
}
