//
//  WebState.cs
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
using XG.Config.Properties;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Sabnzbd;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;

namespace XG.Plugin.Webserver
{
	/// <summary>
	/// What the web API and the messages hub read and change of XG. The plugin fills
	/// Current at its start; tests make their own.
	/// </summary>
	public class WebState
	{
		/// <summary>
		/// The one the web server answers from: SignalR creates its hubs itself.
		/// </summary>
		public static readonly WebState Current = new WebState();

		public WebState()
		{
			Settings = Settings.Default;
			Security = NetworkPolicy.Default;
			Clock = () => DateTime.UtcNow;
			Lockout = new LoginLockout(() => Clock());
			Reset = new PasswordReset(null, () => Clock());
			LoggedOut = new LoggedOutTickets();
			Host = new HostOptions();
		}

		public Servers Servers { get; set; }
		public Files Files { get; set; }
		public Searches Searches { get; set; }
		public ApiKeys ApiKeys { get; set; }
		public Notifications Notifications { get; set; }
		public Settings Settings { get; set; }

		/// <summary>the connections of Settings › Connect and their sending</summary>
		public Connect.ConnectService Connect { get; set; }

		/// <summary>the username and the web password: replaced as a whole when either changes</summary>
		public WebCredentials Credentials
		{
			get { return _credentials; }
			set { _credentials = value; }
		}
		volatile WebCredentials _credentials;

		/// <summary>held while the credentials are saved and replaced: a change and a re-hash of the login never cross</summary>
		public readonly object CredentialsLock = new object();

		/// <summary>UTC now, for the tickets, the lockout and the reset token; tests set the time</summary>
		public Func<DateTime> Clock { get; set; }

		/// <summary>the failed checks of the web password by address</summary>
		public LoginLockout Lockout { get; private set; }

		/// <summary>the token of a password reset; the plugin replaces it with the one of XG__AUTH__RESETTOKEN</summary>
		public PasswordReset Reset { get; set; }

		/// <summary>the tickets of a logout, until they would have expired</summary>
		public LoggedOutTickets LoggedOut { get; private set; }

		/// <summary>the ticket of the cookie: of the credentials XG has now, not expired, not logged out; null else</summary>
		public Ticket ReadTicket(string aCookie)
		{
			var credentials = _credentials;
			var ticket = credentials != null ? credentials.ReadTicket(aCookie, Clock()) : null;
			return ticket != null && !LoggedOut.Contains(ticket) ? ticket : null;
		}

		/// <summary>whether the cookie is a valid ticket (ReadTicket)</summary>
		public bool IsLoggedIn(string aCookie)
		{
			return ReadTicket(aCookie) != null;
		}

		/// <summary>null until the compat APIs started and after they stopped</summary>
		public CompatJobTracker CompatJobTracker { get; set; }

		/// <summary>the SABnzbd API, null until the compat APIs started and after they stopped</summary>
		public SabnzbdHandler Sabnzbd { get; set; }

		/// <summary>
		/// Who may reach the web server and who needs the login: read for every request, replaced
		/// as a whole when the security settings change, so they take effect at once.
		/// </summary>
		public NetworkPolicy Security
		{
			get { return _security; }
			set { _security = value ?? NetworkPolicy.Default; }
		}
		volatile NetworkPolicy _security;

		/// <summary>the security settings the environment sets, read at the start: GET /config shows them, PUT /config keeps them</summary>
		public SecurityEnvironment SecurityEnvironment
		{
			get { return _securityEnvironment; }
			set { _securityEnvironment = value ?? SecurityEnvironment.None; }
		}
		volatile SecurityEnvironment _securityEnvironment = SecurityEnvironment.None;

		/// <summary>where the web server listens, as it started: a change of the settings waits for the next start</summary>
		public HostOptions Host { get; set; }

		public DateTime StartTime { get; set; }

		/// <summary>the samples of the Stats page from, to; null without the store</summary>
		public Func<DateTime, DateTime, IList<global::XG.DB.Snapshot>> StatsSamples { get; set; }

		/// <summary>System → Backup; null without the store</summary>
		public global::XG.Business.Helper.Backups Backups { get; set; }

		/// <summary>Activity › History; null without the store</summary>
		public global::XG.Business.Helper.DownloadHistory History { get; set; }

		/// <summary>System → Tasks: the scheduler's listed jobs and their runs (APlugin.Scheduler)</summary>
		public Scheduler Scheduler { get; set; }

		/// <summary>stops XG for the container to start it again; null in the tests</summary>
		public Action<string> Restart { get; set; }
		/// <summary>the time of the oldest sample, null without any; null without the store</summary>
		public Func<DateTime?> FirstStatsSample { get; set; }
	}
}
