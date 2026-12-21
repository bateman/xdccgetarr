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
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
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

		/// <summary>the iterations a stored hash may have; outside them xg.config's hash counts as broken</summary>
		public const int MinIterations = 10000, MaxIterations = 10000000;
		public const int SaltSize = 128 / 8;
		public const int HashSize = 256 / 8;

		/// <summary>the username of a new XG, and of one that had none</summary>
		public const string DefaultUsername = "xdccgetarr";

		/// <summary>the web password of a new XG, and of one whose Password in xg.config was emptied</summary>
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

		/// <summary>how long a login cookie lasts, as Sonarr's: renewed once half of it has passed</summary>
		public static readonly TimeSpan TicketLifetime = TimeSpan.FromDays(7);

		/// <summary>whether anybody can log in: false for a broken hash of xg.config</summary>
		public bool CanLogIn
		{
			get { return _hash != null; }
		}

		byte[] _hash;
		byte[] _salt;
		byte[] _sessionKey;
		byte[] _usernameDigest;
		// keys the Basic cache: an attacker can neither choose nor guess where a header lands
		readonly byte[] _cacheKey = RandomNumberGenerator.GetBytes(32);
		readonly ConcurrentDictionary<string, bool> _basic = new ConcurrentDictionary<string, bool>();
		// the checks of a header going on: the parallel requests of a browser's first page hash once
		readonly ConcurrentDictionary<string, Lazy<Task<PasswordCheck>>> _basicChecking = new ConcurrentDictionary<string, Lazy<Task<PasswordCheck>>>();

		WebCredentials() {}

		/// <summary>
		/// New credentials, with a new salt.
		/// </summary>
		/// <param name="aSessionKey">the key the login cookies are signed with (SessionKeyFile)</param>
		public static WebCredentials Create(string aUsername, string aPassword, string aSessionKey)
		{
			return Create(aUsername, aPassword, Encoding.UTF8.GetBytes(aSessionKey ?? ""));
		}

		public static WebCredentials Create(string aUsername, string aPassword, byte[] aSessionKey)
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
		/// 32 bytes or the iterations are outside MinIterations to MaxIterations.
		/// </summary>
		public static WebCredentials FromStored(string aUsername, string aHash, string aSalt, int aIterations, string aSessionKey)
		{
			return FromStored(aUsername, aHash, aSalt, aIterations, Encoding.UTF8.GetBytes(aSessionKey ?? ""));
		}

		public static WebCredentials FromStored(string aUsername, string aHash, string aSalt, int aIterations, byte[] aSessionKey)
		{
			byte[] hash, salt;
			if (aIterations < MinIterations || aIterations > MaxIterations || !TryBase64(aHash, out hash) || hash.Length != HashSize ||
				!TryBase64(aSalt, out salt) || salt.Length == 0)
			{
				return null;
			}
			var credentials = Of(aUsername, hash, salt, aIterations, aSessionKey);
			// once, here: /auth asks for it with every page
			credentials.IsDefaultPassword = credentials.Matches(DefaultPassword);
			return credentials;
		}

		/// <summary>
		/// The credentials of xg.config, or of the environment's username, once the start hashed a
		/// password in plain text and an emptied one (MigrateAndSave). Anything but a hash lets nobody in.
		/// </summary>
		/// <param name="aEnvironmentUsername">XG__AUTH__USERNAME, null when it is not set</param>
		/// <param name="aProblem">what is wrong with xg.config, to be logged; null when nothing is</param>
		public static WebCredentials FromSettings(Settings aSettings, string aEnvironmentUsername, string aSessionKey, out string aProblem)
		{
			return FromSettings(aSettings, aEnvironmentUsername, Encoding.UTF8.GetBytes(aSessionKey ?? ""), out aProblem);
		}

		public static WebCredentials FromSettings(Settings aSettings, string aEnvironmentUsername, byte[] aSessionKey, out string aProblem)
		{
			aProblem = null;
			string username = aEnvironmentUsername ?? aSettings.Username;
			if (aEnvironmentUsername == null && UsernameError(username) != null)
			{
				aProblem = "the Username in xg.config is wrong (" + UsernameError(username) + "): the username is " + DefaultUsername;
				username = DefaultUsername;
			}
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
		/// A Password of xg.config that is no hash becomes one: in plain text (PasswordSalt empty: an XG
		/// before the hash, an old backup restored, or typed in by hand) its own, and an emptied one
		/// (the reset of a lost password) the default's. Never left empty: an older XG would take that
		/// for an empty password. True when it changed something; the settings are not saved.
		/// </summary>
		public static bool MigratePlainText(Settings aSettings)
		{
			bool empty = string.IsNullOrWhiteSpace(aSettings.Password);
			if (!empty && !string.IsNullOrEmpty(aSettings.PasswordSalt))
			{
				return false;
			}
			Create(DefaultUsername, empty ? DefaultPassword : aSettings.Password, "").WriteTo(aSettings, false);
			return true;
		}

		/// <summary>
		/// What XG's start does with xg.config before anything reads the web password
		/// (Programm.PrepareSettings): MigratePlainText, then the settings saved. True when the
		/// password was migrated; a failed save is thrown.
		/// </summary>
		public static bool MigrateAndSave(Settings aSettings)
		{
			bool migrated = MigratePlainText(aSettings);
			aSettings.Save();
			return migrated;
		}

		/// <summary>
		/// What is wrong with a username as typed and as it is kept (Canonical: NFC can make it longer),
		/// null when nothing is.
		/// </summary>
		public static string UsernameError(string aUsername)
		{
			return Error(aUsername) ?? Error(Canonical(aUsername));
		}

		static string Error(string aUsername)
		{
			if (string.IsNullOrWhiteSpace(aUsername))
			{
				return "username must not be empty";
			}
			if (aUsername.Length > MaxUsernameLength)
			{
				return "username must be at most " + MaxUsernameLength + " characters";
			}
			// typed with a space at an end, it would never be typed the same again
			if (char.IsWhiteSpace(aUsername[0]) || char.IsWhiteSpace(aUsername[aUsername.Length - 1]))
			{
				return "username must not start or end with a space";
			}
			// by Rune: a character beyond U+FFFF is two chars, and a lone half is no text at all
			for (int i = 0; i < aUsername.Length;)
			{
				Rune rune;
				int length;
				if (Rune.DecodeFromUtf16(aUsername.AsSpan(i), out rune, out length) != System.Buffers.OperationStatus.Done)
				{
					return "username must be valid text";
				}
				var category = Rune.GetUnicodeCategory(rune);
				// invisible ones (zero-width spaces, direction marks) would make two usernames look the same
				if (category == UnicodeCategory.Control || category == UnicodeCategory.Format)
				{
					return "username must not contain control or invisible format characters";
				}
				i += length;
			}
			// Basic sends username:password, and the first ':' ends the username
			if (aUsername.Contains(':'))
			{
				return "username must not contain ':'";
			}
			return null;
		}

		/// <summary>
		/// The username as it is kept and compared: NFC, so that é typed either way is the same, then
		/// lower case, as Sonarr's. Null for what is no valid text.
		/// </summary>
		public static string Canonical(string aUsername)
		{
			if (aUsername == null)
			{
				return null;
			}
			try
			{
				return aUsername.Normalize(NormalizationForm.FormC).ToLowerInvariant();
			}
			catch (ArgumentException)
			{
				// a lone surrogate
				return null;
			}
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

		/// <summary>whether the hash has other iterations than Sonarr's: hashed again at the next login</summary>
		public bool NeedsRehash
		{
			get { return _hash != null && HashIterations != Iterations; }
		}

		/// <summary>
		/// The same password, verified a moment ago, hashed again with Iterations and a new salt, as
		/// Sonarr's login does. A cookie signs the hash, so the other logins end.
		/// </summary>
		public WebCredentials Rehashed(string aPassword)
		{
			var credentials = Create(Username, aPassword, _sessionKey);
			credentials.IsDefaultPassword = IsDefaultPassword;
			return credentials;
		}

		#region TICKETS

		/// <summary>
		/// A login cookie, valid until aNow + TicketLifetime: 1.issued.expires.persistent.mac, the
		/// times in Unix seconds, the mac an HMAC-SHA256 with the session key of the username, the salt
		/// and the hash with them, so a change of either ends every login. Null when nobody can log in.
		/// </summary>
		/// <param name="aPersistent">Remember Me: the browser keeps it 7 days, else until it closes</param>
		public string IssueTicket(DateTime aNow, bool aPersistent)
		{
			if (_hash == null)
			{
				return null;
			}
			long issued = new DateTimeOffset(DateTime.SpecifyKind(aNow, DateTimeKind.Utc)).ToUnixTimeSeconds();
			long expires = issued + (long)TicketLifetime.TotalSeconds;
			string persistent = aPersistent ? "1" : "0";
			return "1." + issued + "." + expires + "." + persistent + "." + Mac(issued, expires, persistent);
		}

		/// <summary>the ticket of a cookie, null when it is none of these credentials or has expired</summary>
		public Ticket ReadTicket(string aCookie, DateTime aNow)
		{
			if (_hash == null || string.IsNullOrEmpty(aCookie) || aCookie.Length > 200)
			{
				return null;
			}
			string[] parts = aCookie.Split('.');
			long issued, expires;
			if (parts.Length != 5 || parts[0] != "1" || (parts[3] != "0" && parts[3] != "1") ||
				!long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out issued) ||
				!long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out expires))
			{
				return null;
			}
			if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Mac(issued, expires, parts[3])), Encoding.ASCII.GetBytes(parts[4])))
			{
				return null;
			}
			long now = new DateTimeOffset(DateTime.SpecifyKind(aNow, DateTimeKind.Utc)).ToUnixTimeSeconds();
			if (now >= expires || expires - issued > (long)TicketLifetime.TotalSeconds)
			{
				return null;
			}
			return new Ticket(issued, expires, parts[3] == "1");
		}

		string Mac(long aIssued, long aExpires, string aPersistent)
		{
			string signed = "1\n" + Username + "\n" + Salt + "\n" + PasswordHash + "\n" + aIssued + "\n" + aExpires + "\n" + aPersistent;
			return Convert.ToHexString(HMACSHA256.HashData(_sessionKey, Encoding.UTF8.GetBytes(signed))).ToLowerInvariant();
		}

		#endregion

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
		/// Whether the password is the web password, in a time that does not depend on where it differs;
		/// hashed in a slot of HashGate.Default (Busy without one in time, Wrong while aClient has a check going).
		/// </summary>
		/// <param name="aClient">the address the check is for (LoginLockout.ClientOf); null for none</param>
		public Task<PasswordCheck> CheckPasswordAsync(string aPassword, string aClient)
		{
			if (_hash == null || string.IsNullOrEmpty(aPassword))
			{
				return Task.FromResult(PasswordCheck.Wrong);
			}
			return HashGate.Default.Run(aClient, () => Matches(aPassword));
		}

		/// <summary>
		/// Whether both are right, as Sonarr's login: the username in any case. The password is hashed
		/// also for a wrong username, so the time does not tell a username that exists.
		/// </summary>
		public async Task<PasswordCheck> CheckAsync(string aUsername, string aPassword, string aClient)
		{
			string username = Canonical(aUsername);
			bool usernameRight = username != null &&
				CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(username)), _usernameDigest);
			var password = await CheckPasswordAsync(aPassword, aClient).ConfigureAwait(false);
			return password == PasswordCheck.Right && !usernameRight ? PasswordCheck.Wrong : password;
		}

		/// <summary>CheckPasswordAsync, for no address in particular: true when Right</summary>
		public async Task<bool> VerifyPasswordAsync(string aPassword)
		{
			return await CheckPasswordAsync(aPassword, null).ConfigureAwait(false) == PasswordCheck.Right;
		}

		/// <summary>CheckAsync, for no address in particular: true when Right</summary>
		public async Task<bool> VerifyAsync(string aUsername, string aPassword)
		{
			return await CheckAsync(aUsername, aPassword, null).ConfigureAwait(false) == PasswordCheck.Right;
		}

		// the hash compared, outside the gate: for the default at load time only
		bool Matches(string aPassword)
		{
			return _hash != null && !string.IsNullOrEmpty(aPassword) &&
				CryptographicOperations.FixedTimeEquals(Derive(aPassword, _salt, HashIterations, _hash.Length), _hash);
		}

		/// <summary>
		/// Whether the username and password of an Authorization: Basic header are right; null without
		/// one or for one that is broken. A browser sends it with every request, too often for
		/// 220,000 iterations each: a header once verified is remembered (by its HMAC with a key of
		/// this object only, so neither it nor the password is kept) until the credentials change.
		/// </summary>
		public async Task<PasswordCheck?> CheckBasicAsync(string aAuthorization, string aClient)
		{
			string username, password;
			if (!BasicCredentials.TryParse(aAuthorization, out username, out password))
			{
				return null;
			}
			string key = Convert.ToHexString(HMACSHA256.HashData(_cacheKey, Encoding.UTF8.GetBytes(aAuthorization)));
			if (_basic.ContainsKey(key))
			{
				return PasswordCheck.Right;
			}
			// the same header from the same address at once is one check, which they share
			string checking = key + " " + aClient;
			var check = _basicChecking.GetOrAdd(checking, k => new Lazy<Task<PasswordCheck>>(() => CheckAsync(username, password, aClient)));
			PasswordCheck result;
			try
			{
				result = await check.Value.ConfigureAwait(false);
			}
			finally
			{
				_basicChecking.TryRemove(new KeyValuePair<string, Lazy<Task<PasswordCheck>>>(checking, check));
			}
			if (result == PasswordCheck.Right)
			{
				if (_basic.Count >= MaxCached)
				{
					_basic.Clear();
				}
				_basic[key] = true;
			}
			return result;
		}

		/// <summary>CheckBasicAsync for no address in particular: true when Right, null without a Basic header</summary>
		public async Task<bool?> VerifyBasicAsync(string aAuthorization)
		{
			var check = await CheckBasicAsync(aAuthorization, null).ConfigureAwait(false);
			return check.HasValue ? check.Value == PasswordCheck.Right : (bool?)null;
		}

		static WebCredentials Of(string aUsername, byte[] aHash, byte[] aSalt, int aIterations, string aSessionKey)
		{
			return Of(aUsername, aHash, aSalt, aIterations, Encoding.UTF8.GetBytes(aSessionKey ?? ""));
		}

		static WebCredentials Of(string aUsername, byte[] aHash, byte[] aSalt, int aIterations, byte[] aSessionKey)
		{
			string username = Canonical(aUsername ?? DefaultUsername) ?? DefaultUsername;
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

	/// <summary>A valid login cookie: when it was issued and expires, in Unix seconds, and whether the browser keeps it.</summary>
	public sealed class Ticket
	{
		public Ticket(long aIssued, long aExpires, bool aPersistent)
		{
			Issued = aIssued;
			Expires = aExpires;
			Persistent = aPersistent;
		}

		public long Issued { get; private set; }
		public long Expires { get; private set; }
		public bool Persistent { get; private set; }

		/// <summary>whether more than half of its time has passed: a new one is issued then, as Sonarr's sliding expiration</summary>
		public bool NeedsRenewal(DateTime aNow)
		{
			long now = new DateTimeOffset(DateTime.SpecifyKind(aNow, DateTimeKind.Utc)).ToUnixTimeSeconds();
			return now - Issued > (Expires - Issued) / 2;
		}
	}
}
