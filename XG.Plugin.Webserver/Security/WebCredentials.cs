//
//  WebCredentials.cs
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
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using XG.Config.Properties;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// The username and the web password, kept as Sonarr's UserService keeps them: the username in
	/// lower case, the password as PBKDF2 with HMAC-SHA512, 220,000 iterations, a random salt of
	/// 16 bytes and a hash of 32 bytes, salt and hash in base64 (xg.config's Password, PasswordSalt
	/// and PasswordIterations). Never changed: a change makes new ones, with a new login cookie
	/// (everybody else logs in again) and an empty Basic cache.
	/// </summary>
	public sealed class WebCredentials
	{
		public const int Iterations = 220000;
		public const int SaltSize = 128 / 8;
		public const int HashSize = 256 / 8;

		/// <summary>the username of a new XG, and of one that had none</summary>
		public const string DefaultUsername = "xdccgetarr";

		/// <summary>the web password of a new XG, and of one whose Password in xg.config is empty</summary>
		public const string DefaultPassword = "xgisgreat";

		public const int MaxUsernameLength = 256;

		// the Basic headers already verified; a browser sends one header, a few clients a few more
		const int MaxCached = 64;

		/// <summary>in lower case</summary>
		public string Username { get; private set; }

		/// <summary>base64, null when xg.config's hash is broken</summary>
		public string PasswordHash { get; private set; }

		/// <summary>base64, null when xg.config's hash is broken</summary>
		public string Salt { get; private set; }

		public int HashIterations { get; private set; }

		public bool IsDefaultPassword { get; private set; }

		/// <summary>
		/// The value of the login cookie: an HMAC of the username and the hash with the key of this
		/// start of XG, so it changes with either and at every start, and xg.config alone does not
		/// give it. Null when nobody can log in.
		/// </summary>
		public string SessionToken { get; private set; }

		byte[] _hash;
		byte[] _salt;
		byte[] _sessionKey;
		byte[] _usernameDigest;
		// keys the Basic cache: an attacker can neither choose nor guess where a header lands
		readonly byte[] _cacheKey = RandomNumberGenerator.GetBytes(32);
		readonly ConcurrentDictionary<string, bool> _basic = new ConcurrentDictionary<string, bool>();

		WebCredentials() {}

		/// <summary>
		/// New credentials, with a new salt.
		/// </summary>
		/// <param name="aSessionKey">the key of this start of XG (Auth.NewSalt)</param>
		public static WebCredentials Create(string aUsername, string aPassword, string aSessionKey)
		{
			return Create(aUsername, aPassword, Encoding.UTF8.GetBytes(aSessionKey ?? ""));
		}

		static WebCredentials Create(string aUsername, string aPassword, byte[] aSessionKey)
		{
			if (string.IsNullOrEmpty(aPassword))
			{
				throw new ArgumentException("the password is empty", "aPassword");
			}
			byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
			var credentials = Of(aUsername, Derive(aPassword, salt, Iterations, HashSize), salt, Iterations, aSessionKey);
			credentials.IsDefaultPassword = aPassword == DefaultPassword;
			return credentials;
		}

		/// <summary>
		/// The credentials of a hash already made; null when salt or hash are no base64, the hash is no
		/// 32 bytes or the iterations no positive number.
		/// </summary>
		public static WebCredentials FromStored(string aUsername, string aHash, string aSalt, int aIterations, string aSessionKey)
		{
			byte[] hash, salt;
			if (aIterations < 1 || !TryBase64(aHash, out hash) || hash.Length != HashSize || !TryBase64(aSalt, out salt) || salt.Length == 0)
			{
				return null;
			}
			var credentials = Of(aUsername, hash, salt, aIterations, aSessionKey);
			credentials.IsDefaultPassword = credentials.VerifyPassword(DefaultPassword);
			return credentials;
		}

		/// <summary>
		/// The credentials of xg.config, or of the environment's username: the default password
		/// while Password is empty (nothing is written for it), Password hashed when it is plain text
		/// (MigratePlainText, in memory only: the caller saves). Broken ones let nobody in.
		/// </summary>
		/// <param name="aEnvironmentUsername">XG__AUTH__USERNAME, null when it is not set</param>
		/// <param name="aProblem">what is wrong with xg.config, to be logged; null when nothing is</param>
		public static WebCredentials FromSettings(Settings aSettings, string aEnvironmentUsername, string aSessionKey, out string aProblem)
		{
			aProblem = null;
			string username = aEnvironmentUsername ?? aSettings.Username;
			if (aEnvironmentUsername == null && UsernameError(username) != null)
			{
				aProblem = "the Username in xg.config is wrong (" + UsernameError(username) + "): the username is " + DefaultUsername;
				username = DefaultUsername;
			}
			if (string.IsNullOrWhiteSpace(aSettings.Password))
			{
				return Create(username, DefaultPassword, aSessionKey);
			}
			MigratePlainText(aSettings);
			var credentials = FromStored(username, aSettings.Password, aSettings.PasswordSalt, aSettings.PasswordIterations, aSessionKey);
			if (credentials == null)
			{
				aProblem = "the web password in xg.config (Password, PasswordSalt, PasswordIterations) is broken: nobody can log in. " +
					"Empty Password and restart XG for the default password " + DefaultPassword;
				credentials = Of(username, null, null, 0, aSessionKey);
			}
			return credentials;
		}

		/// <summary>
		/// A Password of xg.config in plain text (PasswordSalt empty: an XG before the hash, an old
		/// backup restored, or typed in by hand) becomes its hash; true when it was plain text.
		/// The settings are not saved.
		/// </summary>
		public static bool MigratePlainText(Settings aSettings)
		{
			if (string.IsNullOrWhiteSpace(aSettings.Password) || !string.IsNullOrEmpty(aSettings.PasswordSalt))
			{
				return false;
			}
			Create(DefaultUsername, aSettings.Password, "").WriteTo(aSettings, false);
			return true;
		}

		/// <summary>what is wrong with a username, null when nothing is</summary>
		public static string UsernameError(string aUsername)
		{
			if (string.IsNullOrWhiteSpace(aUsername))
			{
				return "username must not be empty";
			}
			if (aUsername.Length > MaxUsernameLength || aUsername.Any(char.IsControl))
			{
				return "username must be at most " + MaxUsernameLength + " characters, without control characters";
			}
			// Basic sends username:password, and the first ':' ends the username
			if (aUsername.Contains(':'))
			{
				return "username must not contain ':'";
			}
			return null;
		}

		/// <summary>the same password with another username</summary>
		public WebCredentials WithUsername(string aUsername)
		{
			var credentials = Of(aUsername, _hash, _salt, HashIterations, _sessionKey);
			credentials.IsDefaultPassword = IsDefaultPassword;
			return credentials;
		}

		/// <summary>the same username with another password, and a new salt</summary>
		public WebCredentials WithPassword(string aPassword)
		{
			return Create(Username, aPassword, _sessionKey);
		}

		/// <summary>
		/// Puts the hash in the settings, the username too when aUsername; does not save them.
		/// </summary>
		public void WriteTo(Settings aSettings, bool aUsername)
		{
			aSettings.Password = PasswordHash ?? "";
			aSettings.PasswordSalt = Salt ?? "";
			aSettings.PasswordIterations = HashIterations;
			if (aUsername)
			{
				aSettings.Username = Username;
			}
		}

		/// <summary>
		/// Whether the password is the web password, in a time that does not depend on where it differs.
		/// </summary>
		public bool VerifyPassword(string aPassword)
		{
			if (_hash == null || string.IsNullOrEmpty(aPassword))
			{
				return false;
			}
			return CryptographicOperations.FixedTimeEquals(Derive(aPassword, _salt, HashIterations, _hash.Length), _hash);
		}

		/// <summary>
		/// Whether both are right, as Sonarr's login: the username in any case. The password is hashed
		/// also for a wrong username, so the time does not tell a username that exists.
		/// </summary>
		public bool Verify(string aUsername, string aPassword)
		{
			bool username = aUsername != null &&
				CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(aUsername.ToLowerInvariant())), _usernameDigest);
			bool password = VerifyPassword(aPassword);
			return username & password;
		}

		/// <summary>
		/// Whether the username and password of an Authorization: Basic header are right; null without
		/// one or for one that is broken. A browser sends it with every request, too often for
		/// 220,000 iterations each: a header once verified is remembered (by its HMAC with a key of
		/// this object only, so neither it nor the password is kept) until the credentials change.
		/// </summary>
		public bool? VerifyBasic(string aAuthorization)
		{
			string username, password;
			if (!BasicCredentials.TryParse(aAuthorization, out username, out password))
			{
				return null;
			}
			string key = Convert.ToHexString(HMACSHA256.HashData(_cacheKey, Encoding.UTF8.GetBytes(aAuthorization)));
			if (_basic.ContainsKey(key))
			{
				return true;
			}
			if (!Verify(username, password))
			{
				return false;
			}
			if (_basic.Count >= MaxCached)
			{
				_basic.Clear();
			}
			_basic[key] = true;
			return true;
		}

		static WebCredentials Of(string aUsername, byte[] aHash, byte[] aSalt, int aIterations, string aSessionKey)
		{
			return Of(aUsername, aHash, aSalt, aIterations, Encoding.UTF8.GetBytes(aSessionKey ?? ""));
		}

		static WebCredentials Of(string aUsername, byte[] aHash, byte[] aSalt, int aIterations, byte[] aSessionKey)
		{
			string username = (aUsername ?? DefaultUsername).ToLowerInvariant();
			var credentials = new WebCredentials
			{
				Username = username,
				_hash = aHash,
				_salt = aSalt,
				HashIterations = aIterations,
				PasswordHash = aHash != null ? Convert.ToBase64String(aHash) : null,
				Salt = aSalt != null ? Convert.ToBase64String(aSalt) : null,
				_sessionKey = aSessionKey,
				_usernameDigest = SHA256.HashData(Encoding.UTF8.GetBytes(username))
			};
			if (aHash != null)
			{
				byte[] token = HMACSHA256.HashData(aSessionKey, Encoding.UTF8.GetBytes(username + "\n" + credentials.Salt + "\n" + credentials.PasswordHash));
				credentials.SessionToken = Convert.ToHexString(token).ToLowerInvariant();
			}
			return credentials;
		}

		// Sonarr's KeyDerivation.Pbkdf2 with HMACSHA512: the password as UTF-8
		static byte[] Derive(string aPassword, byte[] aSalt, int aIterations, int aLength)
		{
			return Rfc2898DeriveBytes.Pbkdf2(aPassword, aSalt, aIterations, HashAlgorithmName.SHA512, aLength);
		}

		static bool TryBase64(string aText, out byte[] aBytes)
		{
			aBytes = null;
			if (string.IsNullOrWhiteSpace(aText))
			{
				return false;
			}
			try
			{
				aBytes = Convert.FromBase64String(aText.Trim());
				return true;
			}
			catch (FormatException)
			{
				return false;
			}
		}
	}
}
