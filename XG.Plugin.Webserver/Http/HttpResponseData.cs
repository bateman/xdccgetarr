//
//  HttpResponseData.cs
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
using System.Text;

namespace XG.Plugin.Webserver.Http
{
	/// <summary>
	/// The status codes XG answers with.
	/// </summary>
	public static class HttpStatus
	{
		public const int OK = 200;
		public const int Created = 201;
		public const int NoContent = 204;
		public const int Found = 302;
		public const int BadRequest = 400;
		public const int Unauthorized = 401;
		public const int Forbidden = 403;
		public const int NotFound = 404;
		public const int InternalServerError = 500;
		public const int ServiceUnavailable = 503;
	}

	/// <summary>
	/// An answer of the handlers, which the host writes as it is.
	/// </summary>
	public class HttpResponseData
	{
		public HttpResponseData(int aStatusCode)
		{
			StatusCode = aStatusCode;
			Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			SetCookies = new List<string>();
		}

		public int StatusCode { get; set; }

		/// <summary>null leaves it to the host, as for an answer without body</summary>
		public string ContentType { get; set; }

		public IDictionary<string, string> Headers { get; private set; }

		/// <summary>
		/// Whole Set-Cookie header values, attributes included (see Auth.LoginCookie).
		/// </summary>
		public IList<string> SetCookies { get; private set; }

		/// <summary>null for no body: the host may then answer with its own page, as for a 404</summary>
		public byte[] Body { get; set; }

		/// <summary>
		/// A file to send as the body, with ContentType; the host answers conditional requests
		/// for it and a 404 if it is gone.
		/// </summary>
		public string FilePath { get; set; }

		public string BodyText()
		{
			return Body == null ? null : Encoding.UTF8.GetString(Body);
		}

		public string Header(string aName)
		{
			string value;
			return Headers.TryGetValue(aName, out value) ? value : null;
		}
	}
}
