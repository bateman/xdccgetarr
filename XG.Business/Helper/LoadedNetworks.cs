//
//  LoadedNetworks.cs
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

using System.Collections.Generic;

namespace XG.Business.Helper
{
	/// <summary>
	/// What a network definition the IRC plugin uses says, without its search patterns.
	/// </summary>
	public class NetworkSummary
	{
		public string Id { get; set; }
		public string File { get; set; }
		public string Name { get; set; }
		public string Host { get; set; }
		public int Port { get; set; }
		public List<string> Channels { get; set; }
		public bool XdccEu { get; set; }
		public bool Search { get; set; }
		/// <summary>"channel nick" of each showcase, the nick as its pattern</summary>
		public List<string> Showcases { get; set; }
	}

	/// <summary>
	/// Lets the webserver plugin show the network definitions the IRC plugin loaded, without knowing it.
	/// </summary>
	public static class LoadedNetworks
	{
		static volatile List<NetworkSummary> _all = new List<NetworkSummary>();

		/// <summary>
		/// Set by the IRC plugin at start; never null, the list is replaced and not changed.
		/// </summary>
		public static List<NetworkSummary> All
		{
			get { return _all; }
			set { _all = value ?? new List<NetworkSummary>(); }
		}
	}
}
