//
//  LiveSearch.cs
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

namespace XG.Business.Helper
{
	/// <summary>
	/// Searches the networks with a definition for a title: asks their bots, or xdcc.eu.
	/// </summary>
	public interface ILiveSearchProvider
	{
		/// <summary>
		/// Returns when the bots and xdcc.eu answered or after aMaxWait; the packets they named are in the model then.
		/// </summary>
		/// <param name="aTitle">the words of the search</param>
		/// <param name="aSeason">the season of a tv search, null for none</param>
		/// <param name="aCategories">tv, movies, music, or empty for every bot group</param>
		/// <param name="aNetworks">the ids of the network definitions to ask, for a grab of a showcase item, which may use a third of the daily limits; null for all</param>
		/// <returns>true when every network that can be searched was asked and answered in time</returns>
		bool Search(string aTitle, int? aSeason, ICollection<string> aCategories, TimeSpan aMaxWait, ICollection<string> aNetworks = null);
	}

	/// <summary>
	/// Lets the webserver plugin ask the IRC plugin for a live search, without knowing it.
	/// </summary>
	public static class LiveSearch
	{
		static volatile ILiveSearchProvider _provider;

		/// <summary>
		/// Set by the IRC plugin while it runs; null means no live search.
		/// </summary>
		public static ILiveSearchProvider Provider
		{
			get { return _provider; }
			set { _provider = value; }
		}

		public static bool Search(string aTitle, int? aSeason, ICollection<string> aCategories, TimeSpan aMaxWait, ICollection<string> aNetworks = null)
		{
			var provider = _provider;
			return provider != null && provider.Search(aTitle, aSeason, aCategories, aMaxWait, aNetworks);
		}
	}
}
