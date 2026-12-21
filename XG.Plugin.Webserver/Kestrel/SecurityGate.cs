//
//  SecurityGate.cs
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
using System.Collections.Concurrent;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.Ui;
using XG.Plugin.Webserver.V1;

namespace XG.Plugin.Webserver.Kestrel
{
	/// <summary>
	/// The middleware after FrameGuard, in front of everything else: the Allowed Hosts (a 400), the
	/// URL base, then the NetworkPolicy of WebState.Security for every request, the APIs, the hub and
	/// the UI's files alike. In Basic mode a request without the username and password gets a 401
	/// that makes the browser ask for them. What is left goes on with the caller and
	/// whether it still needs the login in HttpContext.Items, for the web API v1 (KestrelHttp.ToData)
	/// and the hub (HubAuthorize).
	/// </summary>
	public class SecurityGate
	{
		static readonly log4net.ILog Log = log4net.LogManager.GetLogger(typeof(SecurityGate));

		/// <summary>true when the request needs no login (a local address when not required there, External, the Basic username and password)</summary>
		public const string AuthenticatedItem = "xg.authenticated";

		/// <summary>the Security.Caller of the request</summary>
		public const string CallerItem = "xg.caller";

		/// <summary>a ticket of the Basic credentials the request was let in with: the hub keeps it as a cookie</summary>
		public const string CredentialItem = "xg.credential";

		readonly WebState _state;
		readonly string _urlBase;
		// one line a minute for a refused address, not one per request
		readonly ConcurrentDictionary<string, DateTime> _refusedLogged = new ConcurrentDictionary<string, DateTime>();

		/// <param name="aUrlBase">empty or like /xg (HostOptions)</param>
		public SecurityGate(WebState aState, string aUrlBase)
		{
			_state = aState;
			_urlBase = aUrlBase ?? "";
			Delay = aDelay => Task.Delay(aDelay);
		}

		/// <summary>
		/// How a wrong Basic username or password waits; tests wait for nothing.
		/// </summary>
		public Func<TimeSpan, Task> Delay { get; set; }

		public static string ForwardedFor(HttpRequest aRequest)
		{
			var values = aRequest.Headers[NetworkPolicy.ForwardedForHeader];
			// a proxy may add a header of its own after the client's: all of them, in order
			return values.Count == 0 ? null : string.Join(",", values.ToArray());
		}

		/// <summary>
		/// What a path below the URL base asks for.
		/// </summary>
		public static RouteKind Kind(string aPath)
		{
			if (UiPaths.Below(aPath, V1Router.BasePath))
			{
				return RouteKind.V1;
			}
			if (UiPaths.Below(aPath, HubAuthorize.BasePath))
			{
				return RouteKind.Hub;
			}
			if (UiPaths.Below(aPath, CompatHttp.SabnzbdPath) || UiPaths.Below(aPath, CompatHttp.NewznabPath))
			{
				return RouteKind.Compat;
			}
			return RouteKind.Ui;
		}

		public RequestDelegate Middleware(RequestDelegate aNext)
		{
			return aContext => Check(aContext, aNext);
		}

		async Task Check(HttpContext aContext, RequestDelegate aNext)
		{
			var request = aContext.Request;
			var policy = _state.Security ?? NetworkPolicy.Default;
			// before anything else: a name pointed at XG by a page of another site gets nothing
			if (!policy.IsAllowedHost(request.Host.Value))
			{
				LogRefusedHost(request.Host.Value, KestrelHttp.RemoteIp(aContext));
				await Answer(aContext, StatusCodes.Status400BadRequest, "Bad Request: this host is not in the Allowed Hosts of XDCCGetarr\n");
				return;
			}
			bool inside = true;
			if (_urlBase.Length > 0)
			{
				PathString matched, rest;
				inside = request.Path.StartsWithSegments(_urlBase, StringComparison.OrdinalIgnoreCase, out matched, out rest);
				if (inside)
				{
					request.PathBase = request.PathBase.Add(matched);
					request.Path = rest.HasValue ? rest : new PathString("/");
				}
			}

			var caller = policy.Resolve(KestrelHttp.RemoteIp(aContext), ForwardedFor(request));
			aContext.Items[CallerItem] = caller;
			var kind = inside ? Kind(KestrelHttp.RawPath(aContext)) : RouteKind.Ui;
			var verdict = policy.Decide(kind, caller, null);

			if (!inside)
			{
				// XG is below its URL base only: / leads there, nothing else is answered
				if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) && request.Path.Value == "/")
				{
					aContext.Response.StatusCode = StatusCodes.Status302Found;
					aContext.Response.Headers.Location = _urlBase + "/";
				}
				else
				{
					aContext.Response.StatusCode = StatusCodes.Status404NotFound;
				}
				return;
			}
			// the credentials the header is checked with give the hub its cookie too: a change in between is no mix
			var credentials = _state.Credentials;
			string authorization = request.Headers.Authorization.ToString();
			string client = LoginLockout.ClientOf(caller) ?? "unknown";
			if (verdict == Verdict.Challenge && credentials != null && BasicCredentials.TryParse(authorization, out _, out _))
			{
				// counted as a wrong login, and refused without a check while the address is locked out
				if (_state.Lockout.IsLockedOut(client) != null)
				{
					verdict = Verdict.WrongPassword;
				}
				else
				{
					var check = await credentials.CheckBasicAsync(authorization, client);
					verdict = policy.Decide(kind, caller, check.Value.IsRight());
					// a header remembered from before clears nothing: another client of the address may be guessing
					if (check == PasswordCheck.Right)
					{
						_state.Lockout.RecordSuccess(client);
					}
					else if (check == PasswordCheck.Wrong)
					{
						_state.Lockout.RecordFailure(client);
					}
				}
			}
			switch (verdict)
			{
				case Verdict.WrongPassword:
					// as a wrong login (Auth-Failure or Auth-Lockout logged above), and slow
					await Delay(Auth.FailedLoginDelay);
					await Challenge(aContext);
					return;
				case Verdict.Challenge:
					await Challenge(aContext);
					return;
				case Verdict.Authenticated:
					aContext.Items[AuthenticatedItem] = true;
					if (policy.Method == AuthenticationMethod.Basic && !policy.LoginBypassed(caller))
					{
						// a ticket of the browser's session: the hub's connection ends with a change of the password
						aContext.Items[CredentialItem] = credentials != null ? credentials.IssueTicket(_state.Clock(), false) : null;
					}
					break;
			}
			await aNext(aContext);
		}

		void LogRefusedHost(string aHost, System.Net.IPAddress aPeer)
		{
			string host = AllowedHosts.OfHost(aHost) ?? "";
			if (host.Length > 100)
			{
				host = host.Substring(0, 100) + "...";
			}
			// by the caller, not the Host it chose: one client can not fill the log with many names
			if (Once("host " + aPeer))
			{
				Log.Warn("Check() refused the host '" + host + "' of " + aPeer + ": not in the Allowed Hosts");
			}
		}

		// whether a refusal is logged: one line a minute for each key, not one per request
		bool Once(string aKey)
		{
			var now = DateTime.UtcNow;
			DateTime last;
			if (_refusedLogged.TryGetValue(aKey, out last) && now - last < TimeSpan.FromMinutes(1))
			{
				return false;
			}
			if (_refusedLogged.Count > 1000)
			{
				_refusedLogged.Clear();
			}
			_refusedLogged[aKey] = now;
			return true;
		}

		static Task Challenge(HttpContext aContext)
		{
			aContext.Response.Headers.WWWAuthenticate = BasicCredentials.Challenge;
			return Answer(aContext, StatusCodes.Status401Unauthorized, "Unauthorized\n");
		}

		static Task Answer(HttpContext aContext, int aStatus, string aText)
		{
			aContext.Response.StatusCode = aStatus;
			aContext.Response.ContentType = "text/plain; charset=utf-8";
			return KestrelHttp.Body(aContext, Encoding.UTF8.GetBytes(aText));
		}

		/// <summary>whether the gate let the request in without the login</summary>
		public static bool IsAuthenticated(HttpContext aContext)
		{
			object value;
			return aContext != null && aContext.Items.TryGetValue(AuthenticatedItem, out value) && value is bool && (bool)value;
		}

		public static Caller CallerOf(HttpContext aContext)
		{
			object value;
			return aContext != null && aContext.Items.TryGetValue(CallerItem, out value) ? value as Caller : null;
		}

		public static string CredentialOf(HttpContext aContext)
		{
			object value;
			return aContext != null && aContext.Items.TryGetValue(CredentialItem, out value) ? value as string : null;
		}
	}
}
