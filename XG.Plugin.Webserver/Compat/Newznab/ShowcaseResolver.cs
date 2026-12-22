//
//  ShowcaseResolver.cs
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
using System.Linq;
using System.Reflection;
using System.Threading;
using log4net;
using XG.Business.Helper;
using XG.Model.Domain;

namespace XG.Plugin.Webserver.Compat.Newznab
{
	/// <summary>
	/// Finds the packet of a showcase item when it is grabbed: among the packets XG knows, then by
	/// asking the networks that listed it, with all their limits.
	/// </summary>
	public static class ShowcaseResolver
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		/// <summary>
		/// How long a grab waits, less than the 100 seconds after which Prowlarr and the *Arrs give up.
		/// </summary>
		public static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);

		// more than one release is no answer, so a few candidates tell
		const int MaxCandidates = 200;

		/// <returns>null when no bot online has the release</returns>
		public static Packet Resolve(ShowcaseItem aItem)
		{
			var watch = Stopwatch.StartNew();
			// a second grab at the same time takes what the first one finds
			bool first = Monitor.TryEnter(aItem.Gate);
			Packet packet = null;
			if (first || Monitor.TryEnter(aItem.Gate, Wait))
			{
				try
				{
					packet = Find(aItem, first ? Wait - watch.Elapsed : TimeSpan.Zero);
				}
				finally
				{
					Monitor.Exit(aItem.Gate);
				}
			}
			// one line for each grab, to count how many find a pack
			string text = string.Join(",", aItem.Sources.Select(s => s.Network).Distinct()) + " " + aItem.Title;
			if (packet != null)
			{
				Log.Info("Showcase: resolved " + text);
			}
			else
			{
				Log.Warn("Showcase: not found " + text);
			}
			return packet;
		}

		static Packet Find(ShowcaseItem aItem, TimeSpan aWait)
		{
			var showcases = Showcases.Current;
			var packet = Known(aItem);
			if (packet == null && aWait > TimeSpan.Zero && showcases != null && !showcases.IsHidden(aItem.Guid))
			{
				bool answered = LiveSearch.Search(aItem.Query, null, new[] { aItem.Label }, aWait, aItem.Sources.Select(s => s.Network).Distinct().ToList());
				packet = Known(aItem);
				if (packet == null)
				{
					showcases.NotFound(aItem.Guid, answered);
				}
			}
			if (packet != null && showcases != null)
			{
				showcases.Found(aItem.Guid);
			}
			return packet;
		}

		static Packet Known(ShowcaseItem aItem)
		{
			List<Packet> packets;
			if (Webserver.Search.Packets.GetByKeys(new[] { aItem.Key }, false, !PassiveDcc.Enabled).TryGetValue(aItem.Key, out packets))
			{
				return Best(aItem, packets);
			}
			return Best(aItem, Longer(aItem));
		}

		/// <summary>
		/// The packets of the one release whose name has every word of the item and more, like a
		/// group the bot left out; none when there are several such releases.
		/// </summary>
		static List<Packet> Longer(ShowcaseItem aItem)
		{
			string kind = FileKind.Of(aItem.Title);
			// the extension is one of the words; without one the bot cut the name, and its last word may be half of one
			bool cut = kind != FileKind.Video && kind != FileKind.Audio;
			var words = aItem.Key.Split('.');
			if (cut)
			{
				words = words.Take(words.Length - 1).ToArray();
			}
			// it has to start the same: Voice.1x04 is not The.Voice.1x04
			string start = ReleaseLabel.KeyOf(aItem.Query) + ".";

			// the index holds S01.E04 as two words, so it is asked without the episode
			var required = Webserver.Search.Packets.AnalyzeName(string.Join(" ", words.Where(w => !ReleaseLabel.IsEpisode(w))));
			var candidates = Webserver.Search.Packets.GetResults(required, new string[0], new string[0][], new string[0], false, !PassiveDcc.Enabled, 0, MaxCandidates, "LastUpdated", true);
			var releases = candidates.Packets.Where(p => p != null).GroupBy(p => ReleaseLabel.KeyOf(NewznabHandler.PacketTitle(p))).Where(r =>
				(r.Key + ".").StartsWith(start, StringComparison.Ordinal)
				&& words.All(new HashSet<string>(r.Key.Split('.')).Contains)
				&& ReleaseLabel.Parse(NewznabHandler.PacketTitle(r.First()), new[] { aItem.Label }).Label == aItem.Label).ToList();
			return releases.Count == 1 && candidates.Total <= MaxCandidates ? releases[0].ToList() : new List<Packet>();
		}

		/// <summary>
		/// Of several copies one of a channel that listed the item, then of its network, then the newest.
		/// </summary>
		public static Packet Best(ShowcaseItem aItem, IEnumerable<Packet> aPackets)
		{
			return aPackets
				.Where(p => p.Parent != null && p.Parent.Parent != null && p.Parent.Parent.Parent != null)
				.OrderByDescending(p => aItem.Sources.Max(s => !Same(s.Host, p.Parent.Parent.Parent.Name) ? 0 : !Same(s.Channel, p.Parent.Parent.Name) ? 1 : 2))
				.ThenByDescending(p => p.LastUpdated.ToUniversalTime())
				.FirstOrDefault();
		}

		static bool Same(string aName, string aOther)
		{
			return string.Equals(aName, aOther, StringComparison.OrdinalIgnoreCase);
		}
	}
}
