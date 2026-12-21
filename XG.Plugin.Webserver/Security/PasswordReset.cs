//
//  PasswordReset.cs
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
using System.Security.Cryptography;
using System.Text;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// Sonarr's reset of a lost password: a single-use token of 20 characters written to the log
	/// (Auth-ResetRequested), valid 15 minutes, one at a time, one request a minute per address; or
	/// the token of XG__AUTH__RESETTOKEN, at least 20 characters, until it is used once. Only their
	/// SHA-256 is kept. Whether a token is right; what it changes is AuthHandler's.
	/// </summary>
	public sealed class PasswordReset
	{
		public const string TokenVariable = "XG__AUTH__RESETTOKEN";
		public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
		public const int TokenLength = 20;
		public const int MinimumConfiguredTokenLength = 20;
		public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(15);
		public static readonly TimeSpan RequestThrottle = TimeSpan.FromMinutes(1);

		const int MaxThrottled = 10000;

		/// <summary>what XG__AUTH__RESETTOKEN was at the start</summary>
		public enum Configured
		{
			None,
			TooShort,
			Set
		}

		readonly Func<DateTime> _clock;
		readonly object _lock = new object();
		string _tokenHash;
		DateTime _tokenExpires;
		string _configuredHash;
		readonly Dictionary<string, DateTime> _requests = new Dictionary<string, DateTime>();

		/// <param name="aConfiguredToken">XG__AUTH__RESETTOKEN, null when it is not set</param>
		/// <param name="aClock">UTC now; tests set the time</param>
		public PasswordReset(string aConfiguredToken, Func<DateTime> aClock)
		{
			_clock = aClock;
			if (string.IsNullOrWhiteSpace(aConfiguredToken))
			{
				ConfiguredToken = Configured.None;
			}
			else if (aConfiguredToken.Length < MinimumConfiguredTokenLength)
			{
				ConfiguredToken = Configured.TooShort;
				LoginLockout.Log.Error("Configured password reset token is shorter than " + MinimumConfiguredTokenLength + " characters and will be ignored");
			}
			else
			{
				ConfiguredToken = Configured.Set;
				_configuredHash = Hash(aConfiguredToken);
			}
		}

		/// <summary>for the health check: as at the start, also once it was used</summary>
		public Configured ConfiguredToken { get; private set; }

		/// <summary>a token of Sonarr's alphabet, from RandomNumberGenerator</summary>
		public static string NewToken()
		{
			return RandomNumberGenerator.GetString(Alphabet, TokenLength);
		}

		/// <summary>
		/// A new token, written to the log only (never answered); null when the address asked less than
		/// a minute ago or a token is still active.
		/// </summary>
		public string Request(string aClient, string aAppName)
		{
			var now = _clock();
			lock (_lock)
			{
				foreach (var expired in _requests.Where(r => r.Value <= now).Select(r => r.Key).ToList())
				{
					_requests.Remove(expired);
				}
				DateTime until;
				if (_requests.TryGetValue(aClient, out until))
				{
					LoginLockout.Log.Debug("Auth-ResetThrottled ip " + aClient);
					return null;
				}
				if (_requests.Count < MaxThrottled)
				{
					_requests[aClient] = now + RequestThrottle;
				}
				if (_tokenHash != null && _tokenExpires > now)
				{
					LoginLockout.Log.Info("Auth-ResetTokenActive ip " + aClient + " a password reset token has already been issued, restart " + aAppName + " to issue another");
					return null;
				}
				string token = NewToken();
				_tokenHash = Hash(token);
				_tokenExpires = now + TokenLifetime;
				// the line the page tells to copy it from; "token: " is no parameter LogSecrets masks
				LoginLockout.Log.Warn("Auth-ResetRequested ip " + aClient + " token: " + token + " valid for " + TokenLifetime.TotalMinutes + " minutes");
				return token;
			}
		}

		/// <summary>
		/// Whether the token is the active one or the configured one, used up when it is: the
		/// configured one disabled until the next start, logged.
		/// </summary>
		public bool Use(string aToken, string aClient)
		{
			var now = _clock();
			lock (_lock)
			{
				if (_tokenHash != null && _tokenExpires <= now)
				{
					_tokenHash = null;
				}
				bool active = _tokenHash != null && Matches(_tokenHash, aToken);
				bool configured = _configuredHash != null && Matches(_configuredHash, aToken);
				if (active)
				{
					_tokenHash = null;
				}
				if (configured)
				{
					_configuredHash = null;
					LoginLockout.Log.Info("Auth-ResetTokenDisabled ip " + aClient + " the configured password reset token has been used and is now disabled, remove the " + TokenVariable + " environment variable");
				}
				return active || configured;
			}
		}

		/// <summary>
		/// Whether the token is right, without using it up: a reset refused for its other fields keeps it.
		/// </summary>
		public bool IsValid(string aToken)
		{
			var now = _clock();
			lock (_lock)
			{
				return (_tokenHash != null && _tokenExpires > now && Matches(_tokenHash, aToken)) ||
					(_configuredHash != null && Matches(_configuredHash, aToken));
			}
		}

		static string Hash(string aToken)
		{
			return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(aToken)));
		}

		static bool Matches(string aExpectedHash, string aToken)
		{
			if (string.IsNullOrWhiteSpace(aToken))
			{
				return false;
			}
			return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(aExpectedHash), Encoding.UTF8.GetBytes(Hash(aToken)));
		}
	}
}
