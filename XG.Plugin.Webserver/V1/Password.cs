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
using Newtonsoft.Json.Linq;
using XG.Config.Properties;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// A change of the web password, PUT /password: the current one and the new one.
	/// Without the web server, to be testable.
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
		public string New { get; private set; }

		PasswordChange() {}

		/// <param name="aErrors">gets what is wrong with the body; the current password is not checked yet</param>
		public static PasswordChange Parse(JObject aBody, List<string> aErrors)
		{
			var reader = new BodyReader(aBody, aErrors);
			var change = new PasswordChange
			{
				Current = reader.String("currentPassword", MaxLength),
				New = reader.String("newPassword", MaxLength)
			};
			if (aErrors.Count == 0 && change.Current == null)
			{
				aErrors.Add("currentPassword is required");
			}
			if (aErrors.Count == 0 && string.IsNullOrWhiteSpace(change.New))
			{
				aErrors.Add("newPassword must not be empty");
			}
			if (aErrors.Count == 0 && change.New == Auth.DefaultPassword)
			{
				aErrors.Add(DefaultRefused);
			}
			return change;
		}

		/// <param name="aSalt">the salt of this start of XG</param>
		/// <param name="aHash">the salted hash of the password XG has now</param>
		public bool IsCurrent(string aSalt, string aHash)
		{
			return Auth.FixedTimeEquals(Auth.HashPassword(aSalt, Current), aHash);
		}

		/// <summary>
		/// Sets the new password in the settings and saves them; when the save fails the settings keep the old one.
		/// </summary>
		/// <returns>the salted hash of the new password: the cookie that logs in from now on</returns>
		public string ApplyTo(Settings aSettings, string aSalt, Action aSave)
		{
			string old = aSettings.Password;
			aSettings.Password = New;
			try
			{
				aSave();
			}
			catch
			{
				aSettings.Password = old;
				throw;
			}
			return Auth.HashPassword(aSalt, New);
		}
	}
}
