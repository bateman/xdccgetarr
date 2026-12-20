//
//  NancyHttp.cs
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
using System.Globalization;
using System.Linq;
using Nancy;
using Nancy.Responses;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.Nancy
{
	/// <summary>
	/// Nancy's request as the request model of the handlers, and their answer as Nancy's response.
	/// </summary>
	public static class NancyHttp
	{
		/// <param name="aMaxBodyBytes">reads one byte more, so the handler can tell the body is too large</param>
		public static HttpRequestData ToData(Request aRequest, int aMaxBodyBytes)
		{
			var data = new HttpRequestData
			{
				Method = aRequest.Method,
				Path = aRequest.Path ?? "",
				QueryString = aRequest.Url.Query ?? "",
				Body = HttpRequestData.ReadBody(aRequest.Body, aMaxBodyBytes),
				RemoteAddress = aRequest.UserHostAddress
			};
			Copy(aRequest.Query as DynamicDictionary, data.Query);
			foreach (var header in aRequest.Headers)
			{
				var values = aRequest.Headers[header.Key];
				string first = values != null ? values.FirstOrDefault() : null;
				if (first != null)
				{
					data.Headers[header.Key] = first;
				}
			}
			if (aRequest.Cookies != null)
			{
				foreach (var cookie in aRequest.Cookies)
				{
					data.Cookies[cookie.Key] = cookie.Value;
				}
			}
			return data;
		}

		/// <summary>
		/// The values of Nancy's query or of a route's {name} parts, as strings.
		/// </summary>
		public static void Copy(DynamicDictionary aValues, IDictionary<string, string> aTarget)
		{
			if (aValues == null)
			{
				return;
			}
			foreach (var pair in aValues.ToDictionary())
			{
				var value = pair.Value is DynamicDictionaryValue ? ((DynamicDictionaryValue)pair.Value).Value : pair.Value;
				aTarget[pair.Key] = value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
			}
		}

		public static Response ToNancy(HttpResponseData aData)
		{
			Response response;
			if (aData.FilePath != null)
			{
				// answers If-None-Match and If-Modified-Since, and a 404 when the file is gone
				response = new GenericFileResponse(aData.FilePath, aData.ContentType);
			}
			else
			{
				response = new Response { StatusCode = (HttpStatusCode)aData.StatusCode };
				if (aData.ContentType != null)
				{
					response.ContentType = aData.ContentType;
				}
				// without a body Nancy keeps its own pages, as for a 404
				if (aData.Body != null)
				{
					var body = aData.Body;
					response.Contents = stream => stream.Write(body, 0, body.Length);
				}
			}
			foreach (var header in aData.Headers)
			{
				response.Headers[header.Key] = header.Value;
			}
			// Nancy keeps one value a header; the handlers set one cookie at most
			if (aData.SetCookies.Count > 0)
			{
				response.Headers["Set-Cookie"] = aData.SetCookies[aData.SetCookies.Count - 1];
			}
			return response;
		}
	}
}
