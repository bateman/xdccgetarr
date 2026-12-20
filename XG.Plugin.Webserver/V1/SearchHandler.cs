//
//  SearchHandler.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System;
using System.Collections.Generic;
using System.Linq;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The saved searches.
	/// </summary>
	public class SearchHandler : V1Handler
	{
		public SearchHandler(WebState aState) : base(aState) {}

		public HttpResponseData ListSearches(HttpRequestData aRequest)
		{
			return Ok(State.Searches.All.OrderBy(s => s.Name).Select(Map.Search).ToList());
		}

		public HttpResponseData AddSearch(HttpRequestData aRequest)
		{
			string name;
			Int64? size;
			var errors = ReadSearch(aRequest, true, out name, out size);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			bool created;
			var search = SavedSearches.Add(State.Searches, name, size ?? 0, out created);
			return Ok(Map.Search(search), created ? HttpStatus.Created : HttpStatus.OK);
		}

		public HttpResponseData UpdateSearch(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var search = Find(aRequest.RouteValue("guid"), State.Searches.WithGuid, out error);
			if (search == null)
			{
				return error;
			}
			string name;
			Int64? size;
			var errors = ReadSearch(aRequest, false, out name, out size);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			string refused = SavedSearches.Update(State.Searches, search, name, size);
			return refused != null ? Error(HttpStatus.BadRequest, refused) : Ok(Map.Search(search));
		}

		public HttpResponseData DeleteSearch(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var search = Find(aRequest.RouteValue("guid"), State.Searches.WithGuid, out error);
			if (search == null)
			{
				return error;
			}
			State.Searches.Remove(search);
			return NoContent();
		}

		static List<string> ReadSearch(HttpRequestData aRequest, bool aNameRequired, out string aName, out Int64? aSize)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			aName = null;
			aSize = null;
			if (body != null)
			{
				SavedSearches.Read(body, aNameRequired, errors, out aName, out aSize);
			}
			return errors;
		}
	}
}
