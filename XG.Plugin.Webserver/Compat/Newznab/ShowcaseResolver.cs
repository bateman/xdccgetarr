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

		/// <summary>
		/// The grabs that may look for their pack at the same time, each holds a thread.
		/// </summary>
		public const int MaxWaiting = 20;
		static readonly SemaphoreSlim Waiting = new SemaphoreSlim(MaxWaiting);

		// more than one release is no answer, so a few candidates tell
		const int MaxCandidates = 200;

		/// <returns>null when no bot online has the release</returns>
		public static Packet Resolve(ShowcaseItem aItem)
		{
			var packet = Exact(aItem);
			if (packet == null && Waiting.Wait(0))
			{
				try
				{
					packet = Look(aItem);
				}
				finally
				{
					Waiting.Release();
				}
			}
			if (packet != null && Showcases.Current != null)
			{
				Showcases.Current.Found(aItem.Guid);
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

		static Packet Look(ShowcaseItem aItem)
		{
			var watch = Stopwatch.StartNew();
			// a second grab at the same time takes what the first one finds
			bool first = Monitor.TryEnter(aItem.Gate);
			if (!first && !Monitor.TryEnter(aItem.Gate, Wait))
			{
				return null;
			}
			try
			{
				var showcases = Showcases.Current;
				bool ask = first && showcases != null && !showcases.IsHidden(aItem.Guid);
				bool answered = ask;
				Packet packet = null;
				// each network in its own spelling, 1x04 finds no S01E04; as good as always one question
				// and with its share of the time: a silent one must not take it all
				int open = aItem.Sources.Select(s => s.Query).Distinct().Count();
				foreach (var question in ask ? aItem.Sources.GroupBy(s => s.Query) : Enumerable.Empty<IGrouping<string, ShowcaseSource>>())
				{
					var left = (Wait - watch.Elapsed) / open--;
					answered &= left > TimeSpan.Zero && LiveSearch.Search(question.Key, null, new[] { aItem.Label }, left, question.Select(s => s.Network).Distinct().ToList());
					packet = Exact(aItem);
					if (packet != null)
					{
						break;
					}
				}
				// a longer name only now: a bot may have had the very one
				packet = packet ?? Exact(aItem) ?? Longer(aItem);
				if (packet == null && ask)
				{
					showcases.NotFound(aItem.Guid, answered);
				}
				return packet;
			}
			finally
			{
				Monitor.Exit(aItem.Gate);
			}
		}

		static Packet Exact(ShowcaseItem aItem)
		{
			List<Packet> packets;
			return Webserver.Search.Packets.GetByKeys(new[] { aItem.Key }, false, !PassiveDcc.Enabled).TryGetValue(aItem.Key, out packets) ? Best(aItem, packets) : null;
		}

		/// <summary>
		/// A packet with the name of the item and more words at its end, the group the bot left out or
		/// cut; null when there are several such releases.
		/// </summary>
		static Packet Longer(ShowcaseItem aItem)
		{
			// a name without a known extension was cut, its last word may be the start of one
			bool cut = FileKind.Of(aItem.Title) == FileKind.Other;
			int last = aItem.Key.LastIndexOf('.');
			if (last < 0)
			{
				return null;
			}
			string start = aItem.Key.Substring(0, last);
			// cut inside the word of its episode (1x04v), the rest would be any episode
			if (!start.StartsWith(ReleaseLabel.KeyOf(aItem.Sources[0].Query), StringComparison.Ordinal))
			{
				return null;
			}
			string end = aItem.Key.Substring(last);
			var candidates = Webserver.Search.Packets.GetByKeyStart(cut ? aItem.Key : start + ".", false, !PassiveDcc.Enabled, MaxCandidates);
			var releases = candidates.Packets.Where(p => p != null).GroupBy(p => ReleaseLabel.KeyOf(NewznabHandler.PacketTitle(p)))
				.Where(r => cut ? ReleaseLabel.Parse(NewznabHandler.PacketTitle(r.First()), new[] { aItem.Label }).Label == aItem.Label
					: r.Key.EndsWith(end, StringComparison.Ordinal) && !r.Key.Substring(start.Length + 1).Split('.').Any(ReleaseLabel.IsOtherRelease)).ToList();
			return releases.Count == 1 && candidates.Total <= MaxCandidates ? Best(aItem, releases[0]) : null;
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
