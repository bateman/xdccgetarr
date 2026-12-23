//
//  V1Router.cs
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
using System.Threading.Tasks;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// A route of the web API v1: a method and a path below /api/v1, whose {name} parts
	/// take one segment each, as in Nancy.
	/// </summary>
	public class V1Route
	{
		public V1Route(string aMethod, string aPattern, Func<HttpRequestData, Task<HttpResponseData>> aHandler)
		{
			Method = aMethod;
			Pattern = aPattern;
			Handler = aHandler;
		}

		/// <summary>GET, POST, PUT or DELETE</summary>
		public string Method { get; private set; }

		/// <summary>like /servers/{guid}</summary>
		public string Pattern { get; private set; }

		public Func<HttpRequestData, Task<HttpResponseData>> Handler { get; private set; }

		/// <summary>
		/// Whether the route answers the method (HEAD as GET) and the path below /api/v1;
		/// aValues gets the {name} parts. Case and a trailing slash do not matter.
		/// </summary>
		public bool Matches(string aMethod, string aPath, IDictionary<string, string> aValues)
		{
			string method = (aMethod ?? "").ToUpperInvariant();
			if (method == "HEAD")
			{
				method = "GET";
			}
			if (method != Method)
			{
				return false;
			}
			string[] pattern = Segments(Pattern);
			string[] path = Segments(aPath);
			if (pattern.Length != path.Length)
			{
				return false;
			}
			var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			for (int i = 0; i < pattern.Length; i++)
			{
				if (pattern[i].StartsWith("{", StringComparison.Ordinal) && pattern[i].EndsWith("}", StringComparison.Ordinal))
				{
					if (path[i].Length == 0)
					{
						return false;
					}
					values[pattern[i].Substring(1, pattern[i].Length - 2)] = path[i];
				}
				else if (!string.Equals(pattern[i], path[i], StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
			}
			foreach (var value in values)
			{
				aValues[value.Key] = value.Value;
			}
			return true;
		}

		static string[] Segments(string aPath)
		{
			return (aPath ?? "").Trim('/').Split('/');
		}
	}

	/// <summary>
	/// The routes of the web API v1 and the login check in front of them, for whichever
	/// web server hosts them (KestrelHost).
	/// </summary>
	public class V1Router
	{
		public const string BasePath = "/api/v1";

		readonly WebState _state;
		readonly List<V1Route> _routes = new List<V1Route>();

		public V1Router(WebState aState)
		{
			_state = aState;
			Delay = aDelay => Task.Delay(aDelay);

			var auth = new AuthHandler(aState, aDelay => Delay(aDelay));
			var system = new SystemHandler(aState);
			var servers = new ServerHandler(aState);
			var packets = new PacketHandler(aState);
			var searches = new SearchHandler(aState);
			var apiKeys = new ApiKeyHandler(aState);
			var config = new ConfigHandler(aState, aDelay => Delay(aDelay));

			AddAsync("POST", "/login", auth.Login);
			Add("POST", "/logout", auth.Logout);
			Add("GET", "/auth", auth.LoggedIn);
			// Sonarr's reset of a lost password, for who can not log in: the X-Requested-With header, no login
			Add("POST", "/reset-password/request", auth.RequestReset);
			AddAsync("POST", "/reset-password", auth.ResetPassword);

			Add("GET", "/system/status", system.GetStatus);
			Add("GET", "/health", system.GetHealth);
			Add("GET", "/diskspace", system.GetDiskSpace);
			Add("GET", "/stats", system.GetStats);

			// System → Tasks, as Sonarr's: a run now is a command with the task's name
			var tasks = new TaskHandler(aState);
			Add("GET", "/system/task", tasks.ListTasks);
			Add("GET", "/system/task/{id}", tasks.GetTask);
			Add("GET", "/command", tasks.ListCommands);
			Add("GET", "/command/{id}", tasks.GetCommand);
			Add("POST", "/command", tasks.RunCommand);

			var backups = new BackupHandler(aState, aDelay => Delay(aDelay));
			_backups = backups;
			Add("GET", "/system/backup", backups.ListBackups);
			Add("POST", "/system/backup", backups.CreateBackup);
			// a restore replaces the file handlers too: the web password every time, as for them
			AddAsync("POST", BackupHandler.UploadPath, backups.RestoreUpload);
			AddAsync("POST", "/system/backup/restore/{id}", backups.RestoreBackup);
			AddAsync("GET", "/system/backup/{id}/file", backups.GetBackupFile);
			Add("DELETE", "/system/backup/{id}", backups.DeleteBackup);
			var logs = new LogFileHandler(aState);
			Add("GET", "/log/file", logs.ListLogFiles);
			Add("GET", "/log/file/{filename}", logs.GetLogFile);
			Add("DELETE", "/log/file", logs.ClearLogFiles);

			Add("GET", "/servers", servers.ListServers);
			Add("POST", "/servers", servers.AddServer);
			Add("PUT", "/servers/{guid}", servers.UpdateServer);
			Add("DELETE", "/servers/{guid}", servers.DeleteServer);

			Add("GET", "/channels", servers.ListChannels);
			Add("POST", "/channels", servers.AddChannel);
			Add("PUT", "/channels/{guid}", servers.UpdateChannel);
			Add("DELETE", "/channels/{guid}", servers.DeleteChannel);

			Add("GET", "/bots", servers.ListBots);

			Add("GET", "/packets", packets.ListPackets);
			Add("PUT", "/packets/{guid}", packets.UpdatePacket);

			Add("GET", "/files", packets.ListFiles);
			Add("DELETE", "/files/{guid}", packets.DeleteFile);

			Add("GET", "/history", packets.ListHistory);
			Add("DELETE", "/history", packets.ClearHistory);

			Add("GET", "/searches", searches.ListSearches);
			Add("POST", "/searches", searches.AddSearch);
			Add("PUT", "/searches/{guid}", searches.UpdateSearch);
			Add("DELETE", "/searches/{guid}", searches.DeleteSearch);

			Add("GET", "/apikeys", apiKeys.ListApiKeys);
			Add("POST", "/apikeys", apiKeys.AddApiKey);
			Add("PUT", "/apikeys/{id}", apiKeys.UpdateApiKey);
			Add("DELETE", "/apikeys/{id}", apiKeys.DeleteApiKey);

			Add("GET", "/networks", system.ListNetworks);

			Add("GET", "/notifications", system.ListNotifications);
			Add("DELETE", "/notifications", system.ClearNotifications);

			// what XG sends out on events: changed with the web password, as the file handlers
			var notifications = new NotificationHandler(aState, aDelay => Delay(aDelay));
			Add("GET", "/notification", notifications.ListNotifications);
			Add("GET", "/notification/schema", notifications.GetSchema);
			AddAsync("POST", "/notification", notifications.AddNotification);
			AddAsync("POST", "/notification/test", notifications.TestNotification);
			AddAsync("PUT", "/notification/{id}", notifications.UpdateNotification);
			AddAsync("DELETE", "/notification/{id}", notifications.DeleteNotification);

			Add("GET", "/config", config.GetConfig);
			Add("PUT", "/config", config.UpdateConfig);
			// commands XG runs: behind the login and the CSRF header, and the web password every time
			AddAsync("PUT", "/config/filehandlers", config.UpdateFileHandlers);
			AddAsync("PUT", "/password", auth.ChangePassword);

			Add("GET", "/release", packets.SearchReleases);
			Add("POST", "/release", packets.DownloadRelease);
		}

		/// <summary>
		/// How a wrong password waits; tests wait for nothing.
		/// </summary>
		public Func<TimeSpan, Task> Delay { get; set; }

		public IList<V1Route> Routes
		{
			get { return _routes.AsReadOnly(); }
		}

		void Add(string aMethod, string aPattern, Func<HttpRequestData, HttpResponseData> aHandler)
		{
			_routes.Add(new V1Route(aMethod, aPattern, aRequest => Task.FromResult(aHandler(aRequest))));
		}

		void AddAsync(string aMethod, string aPattern, Func<HttpRequestData, Task<HttpResponseData>> aHandler)
		{
			_routes.Add(new V1Route(aMethod, aPattern, aHandler));
		}

		/// <summary>
		/// The answer of the route of the request, null for a path or method no route has.
		/// </summary>
		public Task<HttpResponseData> Dispatch(HttpRequestData aRequest)
		{
			string path = aRequest.Path ?? "";
			if (!path.StartsWith(BasePath, StringComparison.OrdinalIgnoreCase) || (path.Length > BasePath.Length && path[BasePath.Length] != '/'))
			{
				return Task.FromResult<HttpResponseData>(null);
			}
			path = path.Substring(BasePath.Length);
			foreach (var route in _routes)
			{
				if (route.Matches(aRequest.Method, path, aRequest.RouteValues))
				{
					return Invoke(route, aRequest);
				}
			}
			return Task.FromResult<HttpResponseData>(null);
		}

		/// <summary>
		/// Whether a route has the path, with any method: a request no route answered is then a 405, not a 404.
		/// </summary>
		public bool HasPath(string aPath)
		{
			string path = aPath ?? "";
			if (!path.StartsWith(BasePath, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			path = path.Substring(BasePath.Length);
			return _routes.Any(route => route.Matches(route.Method, path, new Dictionary<string, string>()));
		}

		/// <summary>
		/// The answer of a route the host matched itself, with its {name} parts in RouteValues:
		/// the login check first, then the handler; what it throws is a 500.
		/// </summary>
		public async Task<HttpResponseData> Invoke(V1Route aRoute, HttpRequestData aRequest)
		{
			var denied = CheckAccess(aRequest);
			if (denied != null)
			{
				return denied;
			}
			try
			{
				return Renew(aRequest, await aRoute.Handler(aRequest));
			}
			catch (Exception ex)
			{
				V1Handler.Log.Error("api v1 request failed", ex);
				return V1Handler.Error(HttpStatus.InternalServerError, "Internal error");
			}
		}

		/// <summary>the answer to a request that may not reach its route (the login); null when it may</summary>
		public HttpResponseData Denied(HttpRequestData aRequest)
		{
			return CheckAccess(aRequest);
		}

		BackupHandler _backups;

		/// <summary>
		/// The login, then the web password, of a backup to upload, before the host reads its body;
		/// null when it may go on.
		/// </summary>
		public async Task<HttpResponseData> UploadDenied(HttpRequestData aRequest)
		{
			return CheckAccess(aRequest) ?? await _backups.UploadDenied(aRequest);
		}

		// Sonarr's sliding expiration: a login past half of its 7 days gets a new ticket of 7 days, of the same id, kept
		// by the browser as the old one was; not over a cookie the route set itself (login, logout, change)
		HttpResponseData Renew(HttpRequestData aRequest, HttpResponseData aResponse)
		{
			if (aResponse == null || aResponse.SetCookies.Any(c => c.StartsWith(Auth.CookieName + "=", StringComparison.Ordinal)))
			{
				return aResponse;
			}
			var credentials = _state.Credentials;
			var now = _state.Clock();
			var ticket = _state.ReadTicket(aRequest.Cookie(Auth.CookieName));
			if (credentials != null && ticket != null && ticket.NeedsRenewal(now))
			{
				aResponse.SetCookies.Add(Auth.LoginCookie(credentials.IssueTicket(now, ticket.Persistent, ticket.Id), ticket.Persistent, aRequest.Header("X-Forwarded-Proto")));
			}
			return aResponse;
		}

		HttpResponseData CheckAccess(HttpRequestData aRequest)
		{
			string path = aRequest.Path ?? "";
			if (path.StartsWith(BasePath, StringComparison.OrdinalIgnoreCase))
			{
				path = path.Substring(BasePath.Length);
			}
			var access = Auth.Decide(aRequest.Method, path, _state.IsLoggedIn(aRequest.Cookie(Auth.CookieName)), aRequest.Header("X-Requested-With"), aRequest.Authenticated);
			switch (access)
			{
				case Access.NotLoggedIn:
					return V1Handler.Error(HttpStatus.Unauthorized, "Not logged in");
				case Access.NoCsrfHeader:
					return V1Handler.Error(HttpStatus.Forbidden, "Writes need the X-Requested-With header");
				default:
					return null;
			}
		}
	}
}
