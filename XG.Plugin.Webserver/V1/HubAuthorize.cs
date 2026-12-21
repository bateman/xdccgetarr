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
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using XG.Plugin.Webserver.Security;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The login of the messages hub: the xg.password cookie of the web API v1, checked for every
	/// HTTP request below /signalr (negotiate, the WebSocket's upgrade, every poll and send of long
	/// polling), when a connection starts and for every call of a hub method.
	/// </summary>
	public class HubAuthorize : IHubFilter
	{
		public const string BasePath = "/signalr";

		readonly WebState _state;

		public HubAuthorize(WebState aState)
		{
			_state = aState;
		}

		// let in by SecurityGate (a trusted network, External, the Basic password), or the login cookie
		bool LoggedIn(HttpContext aContext)
		{
			return Kestrel.SecurityGate.IsAuthenticated(aContext) || _state.IsLoggedIn(HubAudience.CookieOf(aContext));
		}

		/// <summary>
		/// The middleware in front of SignalR: a 401 without the login, before SignalR sees the request.
		/// </summary>
		public RequestDelegate Middleware(RequestDelegate aNext)
		{
			return aContext =>
			{
				if (aContext.Request.Path.StartsWithSegments(BasePath, StringComparison.OrdinalIgnoreCase))
				{
					if (!SameOrigin(aContext.Request))
					{
						// a page of another origin of the same site (another *.home.lan host) gets the cookie
						// too (SameSite counts sites), and SignalR takes a WebSocket without negotiate: it must
						// not read what the hub pushes (the API keys among it)
						aContext.Response.StatusCode = StatusCodes.Status403Forbidden;
						return Task.CompletedTask;
					}
					if (!LoggedIn(aContext))
					{
						aContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
						return Task.CompletedTask;
					}
				}
				return aNext(aContext);
			};
		}

		/// <summary>
		/// No Origin header (not a browser page, or a same-origin request that sends none), or one whose
		/// host and port are this request's Host.
		/// </summary>
		public static bool SameOrigin(HttpRequest aRequest)
		{
			string origin = aRequest.Headers.Origin.ToString();
			if (string.IsNullOrEmpty(origin))
			{
				return true;
			}
			Uri originUri, hostUri;
			return Uri.TryCreate(origin, UriKind.Absolute, out originUri) &&
				Uri.TryCreate(originUri.Scheme + "://" + aRequest.Host.Value, UriKind.Absolute, out hostUri) &&
				string.Equals(originUri.Authority, hostUri.Authority, StringComparison.OrdinalIgnoreCase);
		}

		public Task OnConnectedAsync(HubLifetimeContext aContext, Func<HubLifetimeContext, Task> aNext)
		{
			if (!LoggedIn(aContext.Context.GetHttpContext()))
			{
				throw new HubException("Not logged in");
			}
			return aNext(aContext);
		}

		// the hub has no methods today; a call is checked all the same, with the cookie of its connection
		public ValueTask<object> InvokeMethodAsync(HubInvocationContext aContext, Func<HubInvocationContext, ValueTask<object>> aNext)
		{
			if (!LoggedIn(aContext.Context.GetHttpContext()))
			{
				throw new HubException("Not logged in");
			}
			return aNext(aContext);
		}
	}

	/// <summary>
	/// How a connection of the hub logged in: the cookie it connected with (for Basic, a ticket of
	/// the username and password it was let in with), and the peer and X-Forwarded-For it came with, which the
	/// security settings XG has at each message decide about: a proxy taken out of the Trusted
	/// Networks no longer vouches for the client of an open connection.
	/// </summary>
	public sealed class HubLogin
	{
		/// <param name="aPeer">the TCP peer, null when the host does not know it</param>
		/// <param name="aForwardedFor">its X-Forwarded-For, null without one</param>
		public HubLogin(string aCookie, System.Net.IPAddress aPeer = null, string aForwardedFor = null)
		{
			Cookie = aCookie;
			Peer = aPeer;
			ForwardedFor = aForwardedFor;
		}

		public string Cookie { get; private set; }

		public System.Net.IPAddress Peer { get; private set; }

		public string ForwardedFor { get; private set; }

		public static HubLogin Of(HttpContext aContext)
		{
			return new HubLogin(Kestrel.SecurityGate.CredentialOf(aContext) ?? HubAudience.CookieOf(aContext),
				Kestrel.KestrelHttp.RemoteIp(aContext), Kestrel.SecurityGate.ForwardedFor(aContext.Request));
		}
	}

	/// <summary>
	/// Who gets what the hub pushes. A WebSocket stays open after its login was checked, so a connection
	/// keeps the login it connected with: it gets nothing once the username or the password changed, or once the
	/// security settings no longer let it in.
	/// </summary>
	public static class HubAudience
	{
		/// <summary>the xg.password cookie of a request, null without one</summary>
		public static string CookieOf(HttpContext aContext)
		{
			return aContext != null ? aContext.Request.Cookies[Auth.CookieName] : null;
		}

		/// <summary>
		/// The ids of the connections the policy XG has now lets in: with the cookie of the password
		/// XG has now, or without the need for one.
		/// </summary>
		/// <param name="aIsLoggedIn">whether a cookie is a valid ticket of the credentials XG has now (WebState.IsLoggedIn)</param>
		public static List<string> Current(IEnumerable<KeyValuePair<string, HubLogin>> aLoginsById, Func<string, bool> aIsLoggedIn, NetworkPolicy aPolicy)
		{
			var policy = aPolicy ?? NetworkPolicy.Default;
			return aLoginsById.Where(connection =>
			{
				var login = connection.Value;
				// decided again with the settings of now, not those of the connect
				var caller = login != null ? policy.Resolve(login.Peer, login.ForwardedFor) : Caller.Direct(null);
				return (policy.LoginBypassed(caller) || (login != null && aIsLoggedIn(login.Cookie)));
			}).Select(connection => connection.Key).ToList();
		}
	}
}
