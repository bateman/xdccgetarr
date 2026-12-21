//
//  TestCredentials.cs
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
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using XG.Plugin.Webserver.Security;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// Credentials as xg.config stores them, but of the fewest iterations XG takes: a test logs in in no time. XG's
	/// own are of 220,000 (WebCredentialsTest).
	/// </summary>
	public static class TestCredentials
	{
		public const string SessionKey = "salt";

		public static WebCredentials Of(string aUsername = WebCredentials.DefaultUsername, string aPassword = WebCredentials.DefaultPassword)
		{
			byte[] salt = Encoding.ASCII.GetBytes("0123456789abcdef");
			byte[] hash = Rfc2898DeriveBytes.Pbkdf2(aPassword, salt, WebCredentials.MinIterations, HashAlgorithmName.SHA512, WebCredentials.HashSize);
			return WebCredentials.FromStored(aUsername, Convert.ToBase64String(hash), Convert.ToBase64String(salt), WebCredentials.MinIterations, Key(SessionKey));
		}

		/// <summary>a session key of a text, for the tests</summary>
		public static byte[] Key(string aKey)
		{
			return Encoding.UTF8.GetBytes(aKey);
		}

		/// <summary>a login cookie of the default username and password, valid 7 days from the start of the tests</summary>
		public static readonly string Cookie = Of().IssueTicket(DateTime.UtcNow, true);
	}

	/// <summary>
	/// The checks of the web password as the tests ask them, for no address in particular: true when
	/// the password may be taken. XG itself asks CheckAsync and the others, with the address.
	/// </summary>
	public static class CredentialChecks
	{
		public static async Task<bool> VerifyPasswordAsync(this WebCredentials aCredentials, string aPassword)
		{
			return (await aCredentials.CheckPasswordAsync(aPassword, null)).IsRight();
		}

		public static async Task<bool> VerifyAsync(this WebCredentials aCredentials, string aUsername, string aPassword)
		{
			return (await aCredentials.CheckAsync(aUsername, aPassword, null)).IsRight();
		}

		/// <summary>null without a Basic header</summary>
		public static async Task<bool?> VerifyBasicAsync(this WebCredentials aCredentials, string aAuthorization)
		{
			var check = await aCredentials.CheckBasicAsync(aAuthorization, null);
			return check.HasValue ? check.Value.IsRight() : (bool?)null;
		}

		public static async Task<bool> IsCurrentAsync(this XG.Plugin.Webserver.V1.PasswordChange aChange, WebCredentials aCredentials)
		{
			return (await aChange.CheckCurrentAsync(aCredentials, null)).IsRight();
		}

		/// <summary>whether anybody can log in: no ticket for a broken hash of xg.config</summary>
		public static bool CanLogIn(this WebCredentials aCredentials)
		{
			return aCredentials.IssueTicket(DateTime.UtcNow, false) != null;
		}

		/// <summary>whether the cookie is a ticket of the credentials that has not expired</summary>
		public static bool LogsIn(this WebCredentials aCredentials, string aCookie, DateTime aNow)
		{
			return aCredentials.ReadTicket(aCookie, aNow) != null;
		}
	}
}
