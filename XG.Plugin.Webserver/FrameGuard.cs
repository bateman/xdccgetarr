//
//  FrameGuard.cs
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
using Microsoft.AspNetCore.Http;

namespace XG.Plugin.Webserver
{
	/// <summary>
	/// No page of XG may be framed by another one. Every *.home.local host is the same
	/// site for the SameSite=Strict cookie, so a page on another host could frame XG
	/// and trick a click (in the web interface, asking the networks sends a term to IRC
	/// bots and xdcc.eu). Sent on every response: nothing of XG is framed, the messages
	/// hub included (it polls, no forever frame), and the APIs are read by programs,
	/// which ignore both headers.
	/// </summary>
	public static class FrameGuard
	{
		public static readonly IReadOnlyDictionary<string, string> Headers = new Dictionary<string, string>
		{
			{ "X-Frame-Options", "DENY" },
			{ "Content-Security-Policy", "frame-ancestors 'none'" }
		};

		public static void Add(IHeaderDictionary aHeaders)
		{
			foreach (var header in Headers)
			{
				aHeaders[header.Key] = header.Value;
			}
		}

		/// <summary>
		/// The middleware, first in KestrelHost: the headers are set before the routes or
		/// SignalR answer, and they only add theirs.
		/// </summary>
		public static RequestDelegate Middleware(RequestDelegate aNext)
		{
			return aContext =>
			{
				Add(aContext.Response.Headers);
				return aNext(aContext);
			};
		}
	}
}
