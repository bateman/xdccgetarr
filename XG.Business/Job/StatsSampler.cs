//
//  StatsSampler.cs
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
using XG.Business.Helper;
using XG.DB;
using XG.Model.Domain;
using XG.Plugin;

namespace XG.Business.Job
{
	/// <summary>
	/// Takes a sample for the Stats page every Interval while XG runs (XG.DB.Snapshot): the bytes
	/// received over DCC since the sample before, the bots online, the packets known and, for every
	/// enabled network, whether it is connected. While XG is off nothing is taken: those are gaps.
	/// </summary>
	public class StatsSampler : IJob
	{
		public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

		public SqliteStore Store { get; set; }

		public Servers Servers { get; set; }

		public void Execute()
		{
			Take(Store, Servers, DateTime.UtcNow);
		}

		/// <summary>
		/// Takes one sample at aNow and stores it. Every sample is kept (about 10 MB a year with 5 networks).
		/// </summary>
		public static Snapshot Take(SqliteStore aStore, Servers aServers, DateTime aNow)
		{
			var snapshot = new Snapshot { Time = aNow };
			// a bot in several channels of a network is one bot
			var online = new HashSet<string>();
			foreach (Server server in aServers.All)
			{
				if (server.Enabled)
				{
					snapshot.Networks.Add(new NetworkSnapshot { Server = server.Guid, Name = server.Name, Connected = server.Connected });
				}
				foreach (Channel channel in server.Channels)
				{
					foreach (Bot bot in channel.Bots)
					{
						if (bot.Connected)
						{
							online.Add(server.Guid + " " + bot.Name.ToLowerInvariant());
						}
						snapshot.Packets += bot.ChildCount;
					}
				}
			}
			snapshot.BotsOnline = online.Count;

			snapshot.BytesReceived = ReceivedBytes.Take();
			try
			{
				aStore.AddSnapshot(snapshot);
			}
			catch (ObjectDisposedException)
			{
				// XG is stopping
				return snapshot;
			}
			catch (Exception)
			{
				// they belong to the next sample then
				ReceivedBytes.Add(snapshot.BytesReceived);
				throw;
			}

			return snapshot;
		}
	}
}
