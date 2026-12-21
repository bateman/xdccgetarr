//
//  Auth.cs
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
using System.Security.Cryptography;
using System.Text;

namespace XG.Plugin.Webserver.V1
{
	public enum Access
	{
		Allowed,
		/// <summary>401: not logged in</summary>
		NotLoggedIn,
		/// <summary>403: a request without the X-Requested-With header (all but the login and /auth)</summary>
		NoCsrfHeader
	}

	/// <summary>
	/// The login of the web API v1: the cookie xg.password with the salted password hash, which the
	/// messages hub accepts too. Without the web server, to be testable.
	/// </summary>
	public static class Auth
	{
		public const string CookieName = "xg.password";

		/// <summary>
		/// 21 days.
		/// </summary>
		public const int CookieMaxAgeSeconds = 1814400;

		/// <summary>
		/// How long a wrong password waits for its answer, at the login and at a password change: guessing gets slow.
		/// </summary>
		public static readonly TimeSpan FailedLoginDelay = TimeSpan.FromSeconds(1);

		/// <summary>
		/// The web password of a new XG (the default of Settings.Password), known to anyone who reads
		/// the README: while XG has it, the interface asks for a password of the owner's own first,
		/// as Sonarr's Authentication Required.
		/// </summary>
		public const string DefaultPassword = "xgisgreat";

		/// <summary>whether the password of this hash is still the default</summary>
		public static bool IsDefaultPassword(string aSalt, string aHash)
		{
			return FixedTimeEquals(HashPassword(aSalt, DefaultPassword), aHash);
		}

		/// <summary>
		/// What a request to the path below /api/v1 may do.
		/// </summary>
		/// <param name="aMethod">the HTTP method</param>
		/// <param name="aPath">the path below /api/v1, like /servers</param>
		/// <param name="aCookie">the value of the xg.password cookie, null without one</param>
		/// <param name="aPasswordHash">the salted hash of the web password</param>
		/// <param name="aRequestedWith">the X-Requested-With header, null without one</param>
		public static Access Decide(string aMethod, string aPath, string aCookie, string aPasswordHash, string aRequestedWith)
		{
			return Decide(aMethod, aPath, aCookie, aPasswordHash, aRequestedWith, false);
		}

		/// <param name="aAuthenticated">whether the security settings let the request in without the login
		/// (a trusted network, External, the Basic password): no cookie needed, the header still is</param>
		public static Access Decide(string aMethod, string aPath, string aCookie, string aPasswordHash, string aRequestedWith, bool aAuthenticated)
		{
			string method = (aMethod ?? "").ToUpperInvariant();
			string path = (aPath ?? "").TrimEnd('/').ToLowerInvariant();
			// the login is the only write a page of another site may cause: it can only log in with the right password
			if ((method == "POST" && path == "/login") || (method == "GET" && path == "/auth"))
			{
				return Access.Allowed;
			}
			// the logout only clears the cookie, also an outdated one, e.g. after XG restarted with a new salt
			bool logout = method == "POST" && path == "/logout";
			if (!logout && !aAuthenticated && !IsLoggedIn(aCookie, aPasswordHash))
			{
				return Access.NotLoggedIn;
			}
			// a page of another site can not send this header without CORS, which XG does not allow. Reads
			// need it too: some start work (the release search asks IRC bots and xdcc.eu), and SameSite=Strict
			// counts every app below the same domain as the same site. Also without the login: a page of
			// another site could otherwise make a trusted browser change XG
			if (string.IsNullOrWhiteSpace(aRequestedWith))
			{
				return Access.NoCsrfHeader;
			}
			return Access.Allowed;
		}

		public static bool IsLoggedIn(string aCookie, string aPasswordHash)
		{
			return !string.IsNullOrEmpty(aCookie) && !string.IsNullOrEmpty(aPasswordHash) && FixedTimeEquals(aCookie, aPasswordHash);
		}

		/// <summary>
		/// The salt of one start of XG: 32 random bytes, lower case hex. A new one at every start
		/// logs everybody out, as before.
		/// </summary>
		public static string NewSalt()
		{
			return Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
		}

		/// <summary>
		/// The hash of the login cookie: SHA-256 of salt + password + salt, lower case hex.
		/// </summary>
		public static string HashPassword(string aSalt, string aPassword)
		{
			using (var sha256 = SHA256.Create())
			{
				var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes((aSalt ?? "") + (aPassword ?? "") + (aSalt ?? "")));
				return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
			}
		}

		/// <summary>
		/// Compares in a time that does not depend on where the strings differ.
		/// </summary>
		public static bool FixedTimeEquals(string aLeft, string aRight)
		{
			if (aLeft == null || aRight == null)
			{
				return false;
			}
			var left = Encoding.UTF8.GetBytes(aLeft);
			var right = Encoding.UTF8.GetBytes(aRight);
			// the length of a hash is no secret
			if (left.Length != right.Length)
			{
				return false;
			}
			int difference = 0;
			for (int a = 0; a < left.Length; a++)
			{
				difference |= left[a] ^ right[a];
			}
			return difference == 0;
		}

		/// <summary>
		/// The Set-Cookie header of a login; Secure only behind a TLS proxy, plain HTTP would drop the cookie.
		/// </summary>
		public static string LoginCookie(string aPasswordHash, string aForwardedProto)
		{
			return CookieName + "=" + aPasswordHash + "; Path=/; HttpOnly; SameSite=Strict; Max-Age=" + CookieMaxAgeSeconds + Secure(aForwardedProto);
		}

		public static string LogoutCookie(string aForwardedProto)
		{
			return CookieName + "=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT" + Secure(aForwardedProto);
		}

		static string Secure(string aForwardedProto)
		{
			// a proxy chain sends "https, http"; what the browser used is the first
			string proto = (aForwardedProto ?? "").Split(',')[0].Trim();
			return string.Equals(proto, "https", StringComparison.OrdinalIgnoreCase) ? "; Secure" : "";
		}
	}
}
