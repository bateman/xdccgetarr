//
//  Snapshot.cs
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

namespace XG.DB
{
	/// <summary>
	/// One statistics sample (every 5 minutes while XG runs; no rows while it is off). See SqliteStore.AddSnapshot().
	/// </summary>
	public sealed class Snapshot
	{
		/// <summary>
		/// When it was taken, UTC; kept to the second.
		/// </summary>
		public DateTime Time { get; set; }

		/// <summary>
		/// Bytes received since the sample before.
		/// </summary>
		public long BytesReceived { get; set; }

		public int BotsOnline { get; set; }

		public int Packets { get; set; }

		public List<NetworkSnapshot> Networks { get; private set; }

		public Snapshot()
		{
			Networks = new List<NetworkSnapshot>();
		}
	}

	/// <summary>
	/// Whether a network (a server) was connected when a Snapshot was taken.
	/// </summary>
	public sealed class NetworkSnapshot
	{
		public Guid Server { get; set; }

		/// <summary>
		/// The server's name in its latest sample, also for a server removed since: the store keeps it once
		/// per server (snapshot_server), not per sample.
		/// </summary>
		public string Name { get; set; }

		public bool Connected { get; set; }
	}
}
