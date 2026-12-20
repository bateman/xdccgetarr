//
//  SavedSearches.cs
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
using Newtonsoft.Json.Linq;
using XG.Model.Domain;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The saved searches of the old web interface: a term and the size a packet must exceed.
	/// Without the web server, to be testable.
	/// </summary>
	public static class SavedSearches
	{
		public const int MaxNameLength = 255;

		/// <summary>
		/// The name (the term) and size of a POST or a PUT; a missing one is null.
		/// </summary>
		/// <param name="aNameRequired">a POST needs the name, a PUT one of the two</param>
		public static void Read(JObject aBody, bool aNameRequired, List<string> aErrors, out string aName, out Int64? aSize)
		{
			var reader = new BodyReader(aBody, aErrors);
			aName = reader.String("name", MaxNameLength);
			aSize = reader.Long("size", 0, Int64.MaxValue);
			if (aErrors.Count > 0)
			{
				return;
			}
			if (aName != null)
			{
				aName = aName.Trim();
				if (aName.Length == 0)
				{
					aErrors.Add("name must not be empty");
				}
			}
			else if (aNameRequired)
			{
				aErrors.Add("name is required");
			}
			else if (aSize == null)
			{
				aErrors.Add("name or size is required");
			}
		}

		/// <summary>
		/// Like the search hub: a search that exists is not added again.
		/// </summary>
		/// <param name="aCreated">false when the search was there already</param>
		public static XG.Model.Domain.Search Add(Searches aSearches, string aName, Int64 aSize, out bool aCreated)
		{
			var search = aSearches.WithParameters(aName, aSize);
			aCreated = search == null;
			if (aCreated)
			{
				search = new XG.Model.Domain.Search { Name = aName, Size = aSize };
				aSearches.Add(search);
			}
			return search;
		}

		/// <summary>
		/// Changes the term and the size of a search; what is null keeps its value.
		/// </summary>
		/// <returns>why it was not changed, null when it was</returns>
		public static string Update(Searches aSearches, XG.Model.Domain.Search aSearch, string aName, Int64? aSize)
		{
			string name = aName ?? aSearch.Name;
			Int64 size = aSize ?? aSearch.Size;
			var other = aSearches.WithParameters(name, size);
			if (other != null && other != aSearch)
			{
				return "There is a saved search with this term and size already";
			}
			aSearch.Name = name;
			aSearch.Size = size;
			aSearch.Commit();
			return null;
		}
	}
}
