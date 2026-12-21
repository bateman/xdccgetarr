//
//  HttpRequestData.cs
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
using System.IO;
using System.Net;
using System.Text;

namespace XG.Plugin.Webserver.Http
{
	/// <summary>
	/// A request as the handlers of the web API and the UI see it, whatever web server
	/// received it. The host fills it; names are case insensitive, values the first one sent.
	/// </summary>
	public class HttpRequestData
	{
		public HttpRequestData()
		{
			Method = "GET";
			Path = "/";
			PathBase = "";
			QueryString = "";
			Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Cookies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			RouteValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		}

		/// <summary>GET, POST and so on, in capitals</summary>
		public string Method { get; set; }

		/// <summary>the path below the site's root, like /api/v1/servers</summary>
		public string Path { get; set; }

		/// <summary>the query as sent, with or without its ?; empty without one</summary>
		public string QueryString { get; set; }

		public IDictionary<string, string> Query { get; private set; }

		public IDictionary<string, string> Headers { get; private set; }

		public IDictionary<string, string> Cookies { get; private set; }

		/// <summary>the body, at most what the host was asked to read; null without one</summary>
		public byte[] Body { get; set; }

		/// <summary>a large body the host wrote to this file instead of Body (a backup to restore); null without one</summary>
		public string UploadPath { get; set; }

		/// <summary>the address of the client, for the log</summary>
		public string RemoteAddress { get; set; }

		/// <summary>
		/// the address of the client's TCP connection (IPv4 as IPv4), which no header can change; null when the host does not know it
		/// </summary>
		public IPAddress RemoteIp { get; set; }

		/// <summary>every X-Forwarded-For header, joined by commas; null without one</summary>
		public string ForwardedFor { get; set; }

		/// <summary>whether the request needs no login: a trusted network, External, or the right Basic username and password (SecurityGate)</summary>
		public bool Authenticated { get; set; }

		/// <summary>who sent it, as the NetworkPolicy decided for it; null when the host made no decision</summary>
		public Security.Caller Caller { get; set; }

		/// <summary>the URL base the request came in below, empty for /</summary>
		public string PathBase { get; set; }

		/// <summary>the parts of the path a route names, like guid in /servers/{guid}</summary>
		public IDictionary<string, string> RouteValues { get; private set; }

		public string Header(string aName)
		{
			string value;
			return Headers.TryGetValue(aName, out value) ? value : null;
		}

		public string Cookie(string aName)
		{
			string value;
			return Cookies.TryGetValue(aName, out value) ? value : null;
		}

		public string RouteValue(string aName)
		{
			string value;
			return RouteValues.TryGetValue(aName, out value) ? value : null;
		}

		public string BodyText()
		{
			return Body == null ? "" : Encoding.UTF8.GetString(Body);
		}

		/// <summary>
		/// Reads a body up to one byte more than aMaxBytes: enough to tell it is too large,
		/// without buffering whatever a client sends.
		/// </summary>
		public static byte[] ReadBody(Stream aStream, int aMaxBytes)
		{
			if (aStream == null)
			{
				return null;
			}
			if (aStream.CanSeek)
			{
				aStream.Position = 0;
			}
			using (var memory = new MemoryStream())
			{
				var buffer = new byte[8192];
				int read;
				while (memory.Length <= aMaxBytes && (read = aStream.Read(buffer, 0, (int)Math.Min(buffer.Length, (long)aMaxBytes + 1 - memory.Length))) > 0)
				{
					memory.Write(buffer, 0, read);
				}
				return memory.ToArray();
			}
		}
	}
}
