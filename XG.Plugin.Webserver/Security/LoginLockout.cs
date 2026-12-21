//
//  LoginLockout.cs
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
using log4net;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// Sonarr's lockout of failed logins, by the client's address: the 5th failure, each within 5
	/// minutes of the one before, locks the address out for 5 minutes, and a success clears it. XG
	/// counts every check of the web password (the login, Basic, the routes that ask it again, the
	/// current password of a change, a reset token), and refuses them all, without hashing, while
	/// the address is locked out. In memory: a restart forgets it, as Sonarr's.
	/// </summary>
	public sealed class LoginLockout
	{
		/// <summary>Sonarr's logger of the login: Auth-Failure, Auth-Lockout and the others</summary>
		public static readonly ILog Log = LogManager.GetLogger(typeof(LoginLockout).Assembly, "Auth");

		public const int MaxFailedAttempts = 5;
		public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

		// addresses with failures at once; above, the expired ones go, and with none expired the oldest
		const int MaxEntries = 10000;

		sealed class Attempts
		{
			public int Count;
			public DateTime LockedUntil;
			public DateTime Expires;
		}

		readonly Func<DateTime> _clock;
		readonly Dictionary<string, Attempts> _attempts = new Dictionary<string, Attempts>();

		/// <param name="aClock">UTC now; tests set the time</param>
		public LoginLockout(Func<DateTime> aClock)
		{
			_clock = aClock;
		}

		/// <summary>
		/// The address a request is counted by: the client as the trusted proxies name it (Sonarr's
		/// remote IP after the forwarded headers), an IPv4-mapped one as IPv4.
		/// </summary>
		public static string ClientOf(HttpRequestData aRequest, NetworkPolicy aPolicy)
		{
			var caller = aRequest.Caller ?? (aRequest.RemoteIp != null ? (aPolicy ?? NetworkPolicy.Default).Resolve(aRequest.RemoteIp, aRequest.ForwardedFor) : null);
			return ClientOf(caller) ?? aRequest.RemoteAddress ?? "unknown";
		}

		public static string ClientOf(Caller aCaller)
		{
			return aCaller != null && aCaller.Client != null ? IpNetwork.Normalize(aCaller.Client).ToString() : null;
		}

		/// <summary>when the lockout of the address ends; null when it is not locked out</summary>
		public DateTime? LockedUntil(string aClient)
		{
			var now = _clock();
			lock (_attempts)
			{
				Attempts attempts;
				if (!_attempts.TryGetValue(aClient, out attempts))
				{
					return null;
				}
				if (attempts.Expires <= now)
				{
					_attempts.Remove(aClient);
					return null;
				}
				return attempts.LockedUntil > now ? attempts.LockedUntil : (DateTime?)null;
			}
		}

		/// <summary>
		/// When the lockout of the address ends, logged as Auth-Lockout; null when it is not locked out.
		/// The lockout is not extended.
		/// </summary>
		public DateTime? IsLockedOut(string aClient)
		{
			var locked = LockedUntil(aClient);
			if (locked != null)
			{
				// as Sonarr's, without the username: the one of a failed login is often a password
				Log.Warn("Auth-Lockout ip " + aClient);
			}
			return locked;
		}

		/// <summary>
		/// One more failure of the address, logged as Auth-Failure; when it locks the address out, when that ends.
		/// </summary>
		public DateTime? RecordFailure(string aClient)
		{
			var now = _clock();
			DateTime? locked = null;
			lock (_attempts)
			{
				Attempts attempts;
				if (!_attempts.TryGetValue(aClient, out attempts) || attempts.Expires <= now)
				{
					MakeRoom(now);
					attempts = new Attempts();
					_attempts[aClient] = attempts;
				}
				attempts.Count++;
				if (attempts.Count >= MaxFailedAttempts)
				{
					attempts.LockedUntil = now + LockoutDuration;
					locked = attempts.LockedUntil;
				}
				// failures add up only while each comes within the duration of the one before
				attempts.Expires = now + LockoutDuration;
			}
			Log.Warn("Auth-Failure ip " + aClient);
			return locked;
		}

		/// <summary>a right password: the address starts again</summary>
		public void RecordSuccess(string aClient)
		{
			lock (_attempts)
			{
				_attempts.Remove(aClient);
			}
		}

		// many addresses (IPv6 has plenty) must not take the memory: the expired ones go first
		void MakeRoom(DateTime aNow)
		{
			if (_attempts.Count < MaxEntries)
			{
				return;
			}
			foreach (var expired in _attempts.Where(a => a.Value.Expires <= aNow).Select(a => a.Key).ToList())
			{
				_attempts.Remove(expired);
			}
			if (_attempts.Count >= MaxEntries)
			{
				_attempts.Remove(_attempts.MinBy(a => a.Value.Expires).Key);
			}
		}

		/// <summary>Sonarr's text of a lockout, with the time left as m:ss, the seconds rounded up</summary>
		public static string LockoutMessage(DateTime aLockedUntil, DateTime aNow)
		{
			int seconds = Math.Max(0, (int)Math.Ceiling((aLockedUntil - aNow).TotalSeconds));
			return "Too many failed sign in attempts. Please try again in " + (seconds / 60) + ":" + (seconds % 60).ToString("00") + ".";
		}

		/// <summary>a time as the page takes it: Unix milliseconds</summary>
		public static long UnixMilliseconds(DateTime aUtc)
		{
			return new DateTimeOffset(DateTime.SpecifyKind(aUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
		}
	}
}
