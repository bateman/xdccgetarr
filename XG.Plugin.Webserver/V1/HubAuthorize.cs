//
//  HubAuthorize.cs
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
using System.Linq;
using Microsoft.AspNet.SignalR;
using Microsoft.AspNet.SignalR.Hubs;
using WebHelper = XG.Plugin.Webserver.Nancy.Helper;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The login of the messages hub: the xg.password cookie of the web API v1.
	/// </summary>
	public class HubAuthorizeAttribute : Attribute, IAuthorizeHubConnection, IAuthorizeHubMethodInvocation
	{
		// SignalR asks AuthorizeHubConnection only for the hubs a connection names: a connection
		// naming none is let in and can call any hub, so every call is checked as well
		public virtual bool AuthorizeHubMethodInvocation(IHubIncomingInvokerContext hubIncomingInvokerContext, bool appliesToMethod)
		{
			return LoggedIn(hubIncomingInvokerContext.Hub.Context.Request);
		}

		public virtual bool AuthorizeHubConnection(HubDescriptor hubDescriptor, IRequest request)
		{
			return LoggedIn(request);
		}

		static bool LoggedIn(IRequest request)
		{
			return Auth.IsLoggedIn(HubAudience.CookieOf(request), WebHelper.PasswortHash);
		}
	}

	/// <summary>
	/// Who gets what the hub pushes. SignalR asks HubAuthorize only on a connect and on a call, so a
	/// connection keeps the cookie it connected with and gets nothing once the password changed.
	/// </summary>
	public static class HubAudience
	{
		/// <summary>the xg.password cookie of a request, null without one</summary>
		public static string CookieOf(IRequest aRequest)
		{
			Cookie cookie;
			return aRequest.Cookies.TryGetValue(Auth.CookieName, out cookie) ? cookie.Value : null;
		}

		/// <summary>the ids of the connections, by the cookie they connected with, of the password XG has now</summary>
		public static List<string> Current(IEnumerable<KeyValuePair<string, string>> aCookiesById, string aPasswordHash)
		{
			return aCookiesById.Where(connection => Auth.IsLoggedIn(connection.Value, aPasswordHash)).Select(connection => connection.Key).ToList();
		}
	}
}
