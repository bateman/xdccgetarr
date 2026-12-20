//
//  ApiKeyHandler.cs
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

using System.Collections.Generic;
using System.Linq;
using XG.Model.Domain;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The api keys of the SABnzbd and Newznab APIs.
	/// </summary>
	public class ApiKeyHandler : V1Handler
	{
		public ApiKeyHandler(WebState aState) : base(aState) {}

		public HttpResponseData ListApiKeys(HttpRequestData aRequest)
		{
			return Ok(State.ApiKeys.All.OrderBy(k => k.Name).Select(Map.ApiKey).ToList());
		}

		public HttpResponseData AddApiKey(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			string name = new BodyReader(body, errors).String("name", 100);
			if (errors.Count == 0 && (name == null || name.Trim().Length == 0))
			{
				errors.Add("name is required");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			name = name.Trim();
			if (State.ApiKeys.Named(name) != null)
			{
				return Error(HttpStatus.BadRequest, "There is an api key with this name already");
			}
			// like the old web interface, a new key starts disabled
			var apiKey = new ApiKey { Name = name };
			State.ApiKeys.Add(apiKey);
			return Ok(Map.ApiKey(apiKey), HttpStatus.Created);
		}

		public HttpResponseData UpdateApiKey(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var apiKey = FindApiKey(aRequest.RouteValue("id"), out error);
			if (apiKey == null)
			{
				return error;
			}
			bool? enabled;
			if (!ReadEnabled(aRequest, out enabled, out error))
			{
				return error;
			}
			apiKey.Enabled = enabled.Value;
			return Ok(Map.ApiKey(apiKey));
		}

		public HttpResponseData DeleteApiKey(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var apiKey = FindApiKey(aRequest.RouteValue("id"), out error);
			if (apiKey == null)
			{
				return error;
			}
			State.ApiKeys.Remove(apiKey);
			return NoContent();
		}

		// by its id (Map.ApiKeyId), never by the key: the URL ends up in the access log of a proxy
		ApiKey FindApiKey(string aId, out HttpResponseData aError)
		{
			string id = (aId ?? "").Trim().ToLowerInvariant();
			var apiKey = State.ApiKeys.All.FirstOrDefault(k => Map.ApiKeyId(k.Guid) == id);
			aError = apiKey == null ? Error(HttpStatus.NotFound, "Unknown api key") : null;
			return apiKey;
		}
	}
}
