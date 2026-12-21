//
//  SessionKeyFile.cs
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
using System.IO;
using System.Security.Cryptography;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// The key the login cookies are signed with: 32 random bytes in xg.sessionkey beside xg.config,
	/// readable by XG's user only, made when it is missing. Kept over restarts, so a login lasts its
	/// 7 days; neither in xg.config nor in a backup. Deleting it logs everybody out.
	/// </summary>
	public static class SessionKeyFile
	{
		public const string FileName = "xg.sessionkey";
		public const int Size = 32;

		/// <summary>
		/// The key of the file, a new one written when there is none or it is not 32 bytes; a key of
		/// this start only when it can not be written (everybody logs in again after a restart then).
		/// </summary>
		/// <param name="aProblem">what went wrong, to be logged; null when nothing did</param>
		/// <param name="aSetMode">File.SetUnixFileMode; tests make it fail</param>
		public static byte[] Load(string aFolder, out string aProblem, Action<string, UnixFileMode> aSetMode = null)
		{
			aProblem = null;
			string path = Path.Combine(aFolder, FileName);
			try
			{
				if (File.Exists(path))
				{
					byte[] key = File.ReadAllBytes(path);
					if (key.Length == Size)
					{
						// copied in by hand with other rights: the key is XG's user's alone. One that can not
						// be narrowed is used all the same, with a warning: a new one would log everybody out
						if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite)) != 0)
						{
							try
							{
								(aSetMode ?? File.SetUnixFileMode)(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
							}
							catch (Exception ex)
							{
								aProblem = "can not make " + path + " readable by XG's user only (" + ex.Message + "): others on the host may read the key of the logins";
							}
						}
						return key;
					}
					aProblem = path + " is not " + Size + " bytes: a new key logs everybody out";
				}
			}
			catch (Exception ex)
			{
				aProblem = "can not read " + path + " (" + ex.Message + "): a new key logs everybody out";
			}

			byte[] created = RandomNumberGenerator.GetBytes(Size);
			try
			{
				Write(path, created);
			}
			catch (Exception ex)
			{
				aProblem = "can not write " + path + " (" + ex.Message + "): the logins last until XG stops";
			}
			return created;
		}

		// next to it first, then moved over it: a full disk leaves no half key
		static void Write(string aPath, byte[] aKey)
		{
			string temp = aPath + ".tmp";
			File.Delete(temp);
			var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
			if (!OperatingSystem.IsWindows())
			{
				options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
			}
			using (var stream = new FileStream(temp, options))
			{
				stream.Write(aKey, 0, aKey.Length);
			}
			File.Move(temp, aPath, true);
		}
	}
}
