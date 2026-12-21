//
//  Password.cs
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
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using XG.Config.Properties;
using XG.Plugin.Webserver.Security;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// A change of the username or the web password, PUT /password: the current password and the
	/// new username, the new password or both. Without the web server, to be testable.
	/// </summary>
	public class PasswordChange
	{
		/// <summary>
		/// As the login reads a password.
		/// </summary>
		public const int MaxLength = 4096;

		public const string WrongCurrent = "The current password is wrong";

		public const string DefaultRefused = "newPassword must not be XG's default password";

		public string Current { get; private set; }
		/// <summary>null: the password stays</summary>
		public string New { get; private set; }
		/// <summary>null: the username stays</summary>
		public string Username { get; private set; }

		PasswordChange() {}

		/// <param name="aErrors">gets what is wrong with the body; the current password is not checked yet</param>
		public static PasswordChange Parse(JObject aBody, List<string> aErrors)
		{
			var reader = new BodyReader(aBody, aErrors);
			var change = new PasswordChange
			{
				Current = reader.String("currentPassword", MaxLength),
				New = reader.String("newPassword", MaxLength),
				Username = reader.String("username", WebCredentials.MaxUsernameLength)
			};
			if (aErrors.Count == 0 && change.Current == null)
			{
				aErrors.Add("currentPassword is required");
			}
			// without a username, a new password, as before the username
			if (aErrors.Count == 0 && (change.New != null || change.Username == null) && string.IsNullOrWhiteSpace(change.New))
			{
				aErrors.Add("newPassword must not be empty");
			}
			if (aErrors.Count == 0 && change.New == WebCredentials.DefaultPassword)
			{
				aErrors.Add(DefaultRefused);
			}
			if (aErrors.Count == 0 && change.Username != null)
			{
				string error = WebCredentials.UsernameError(change.Username);
				if (error != null)
				{
					aErrors.Add(error);
				}
			}
			return change;
		}

		/// <summary>
		/// The change of a password reset (POST /reset-password): no current password, the new one and
		/// the username, or none when the environment sets it. Null with what is wrong in aErrors.
		/// </summary>
		public static PasswordChange ForReset(string aUsername, string aPassword, List<string> aErrors)
		{
			if (aPassword == WebCredentials.DefaultPassword)
			{
				aErrors.Add("password must not be XG's default password");
			}
			string error = aUsername != null ? WebCredentials.UsernameError(aUsername) : null;
			if (error != null)
			{
				aErrors.Add(error);
			}
			return aErrors.Count > 0 ? null : new PasswordChange { New = aPassword, Username = aUsername };
		}

		/// <param name="aClient">the address the check is for (LoginLockout.ClientOf)</param>
		public Task<PasswordCheck> CheckCurrentAsync(WebCredentials aCredentials, string aClient)
		{
			return aCredentials != null ? aCredentials.CheckPasswordAsync(Current, aClient) : Task.FromResult(PasswordCheck.Wrong);
		}

		public async Task<bool> IsCurrentAsync(WebCredentials aCredentials)
		{
			return await CheckCurrentAsync(aCredentials, null) == PasswordCheck.Right;
		}

		/// <summary>whether the username changes: not when it is the one XG has, in any case</summary>
		public bool ChangesUsername(WebCredentials aCredentials)
		{
			return Username != null && WebCredentials.Canonical(Username) != aCredentials.Username;
		}

		/// <summary>
		/// Puts the new credentials in the settings and saves them; when the save fails the settings keep the old ones.
		/// </summary>
		/// <returns>the new credentials, whose tickets log in from now on</returns>
		public WebCredentials ApplyTo(Settings aSettings, WebCredentials aCredentials, Action aSave)
		{
			bool username = ChangesUsername(aCredentials);
			var next = username ? aCredentials.WithUsername(Username) : aCredentials;
			if (New != null)
			{
				next = next.WithPassword(New);
			}
			string oldUsername = aSettings.Username, oldPassword = aSettings.Password, oldSalt = aSettings.PasswordSalt;
			int oldIterations = aSettings.PasswordIterations;
			next.WriteTo(aSettings, username);
			try
			{
				aSave();
			}
			catch
			{
				aSettings.Username = oldUsername;
				aSettings.Password = oldPassword;
				aSettings.PasswordSalt = oldSalt;
				aSettings.PasswordIterations = oldIterations;
				throw;
			}
			return next;
		}
	}
}
