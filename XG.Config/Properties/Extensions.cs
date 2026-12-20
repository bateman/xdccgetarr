// 
//  Extensions.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
// 
//  Copyright (c) 2012 Lars Formella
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
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace XG.Config.Properties
{
	public static class Extensions
	{
		public static string GetAppDataPath(this Settings aSettings)
		{
			string appDataPath = AppData();
			appDataPath = appDataPath + (appDataPath.EndsWith("" + Path.DirectorySeparatorChar) ? "" : "" + Path.DirectorySeparatorChar) + "XG" + Path.DirectorySeparatorChar;
			return appDataPath;
		}

		/// <summary>
		/// The folder of the user's settings ($XDG_CONFIG_HOME, else $HOME/.config), also before it
		/// exists: .NET answers an empty path for a folder that is not there yet (a new /config volume),
		/// which would put XG's data below /XG.
		/// </summary>
		public static string AppData()
		{
			return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);
		}

		public static IEnumerable<FileHandler> GetFileHandlers(this Settings aSettings)
		{
			var fileHandlers = JsonConvert.DeserializeObject<FileHandler[]>(aSettings.FileHandlers);

			return fileHandlers;
		}

		/// <summary>
		/// Saves the settings; when that fails, they are read back from the file, so a change that was
		/// not written does not stay in effect either, and the error is thrown.
		/// </summary>
		public static void SaveOrUndo(this Settings aSettings)
		{
			try
			{
				aSettings.Save();
			}
			catch
			{
				aSettings.Reload();
				throw;
			}
		}

		public static void SetFileHandlers(this Settings aSettings, IEnumerable<FileHandler> aFileHandlers)
		{
			var fileHandlers = JsonConvert.SerializeObject(aFileHandlers);

			aSettings.FileHandlers = fileHandlers;
		}
	}
}
