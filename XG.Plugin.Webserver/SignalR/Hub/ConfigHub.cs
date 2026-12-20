// 
//  ConfigHub.cs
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
using System.Reflection;
using log4net;
using XG.Config.Properties;

namespace XG.Plugin.Webserver.SignalR.Hub
{
	// its Load sends no password, its Save sets the file handlers XG runs as commands
	[HubAuthorize]
	public class ConfigHub : Microsoft.AspNet.SignalR.Hub
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public SignalR.Hub.Model.Domain.Config Load()
		{
			var config = new SignalR.Hub.Model.Domain.Config();
			config.AutoRegisterNickserv = Settings.Default.AutoRegisterNickserv;
			config.FileHandlers = Settings.Default.GetFileHandlers();
			config.IrcNick = Settings.Default.IrcNick;
			// never sent: a cookie alone must not tell them, as GET /api/v1/config does not
			config.IrcPasswort = null;
			config.IrcRegisterEmail = Settings.Default.IrcRegisterEmail;
			config.MaxDownloadSpeedInKB = Settings.Default.MaxDownloadSpeedInKB;
			config.Password = null;
			config.ReadyPath = Settings.Default.ReadyPath;
			config.TempPath = Settings.Default.TempPath;
			config.UseWebserver = Settings.Default.UseWebserver;
			config.WebserverPort = Settings.Default.WebserverPort;
			config.MaxDownloads = Settings.Default.MaxDownloads;
			return config;
		}

		public void Save(SignalR.Hub.Model.Domain.Config aConfig)
		{
			Apply(aConfig);
			Settings.Default.SaveOrUndo();
		}

		public static void Apply(SignalR.Hub.Model.Domain.Config aConfig)
		{
			Settings.Default.AutoRegisterNickserv = aConfig.AutoRegisterNickserv;
			Settings.Default.SetFileHandlers(aConfig.FileHandlers);
			Settings.Default.IrcNick = aConfig.IrcNick;
			// empty keeps them, as Load sends none
			if (!string.IsNullOrEmpty(aConfig.IrcPasswort))
			{
				Settings.Default.IrcPasswort = aConfig.IrcPasswort;
			}
			Settings.Default.IrcRegisterEmail = aConfig.IrcRegisterEmail;
			Settings.Default.MaxDownloadSpeedInKB = aConfig.MaxDownloadSpeedInKB;
			if (!string.IsNullOrEmpty(aConfig.Password))
			{
				Settings.Default.Password = aConfig.Password;
			}
			Settings.Default.ReadyPath = NormalizeFolder(aConfig.ReadyPath, Settings.Default.ReadyPath);
			Settings.Default.TempPath = NormalizeFolder(aConfig.TempPath, Settings.Default.TempPath);
			Settings.Default.UseWebserver = aConfig.UseWebserver;
			Settings.Default.WebserverPort = aConfig.WebserverPort;
			Settings.Default.MaxDownloads = aConfig.MaxDownloads;
		}

		// file names are appended to these folders as strings, so they need the trailing separator that Program adds on startup
		internal static string NormalizeFolder(string aFolder, string aCurrent)
		{
			if (string.IsNullOrWhiteSpace(aFolder))
			{
				return aCurrent;
			}
			aFolder = aFolder.Trim();
			if (!aFolder.EndsWith("" + Path.DirectorySeparatorChar, StringComparison.CurrentCulture))
			{
				aFolder += Path.DirectorySeparatorChar;
			}
			try
			{
				new DirectoryInfo(aFolder).Create();
			}
			catch (Exception ex)
			{
				Log.Error("Save() cant create " + aFolder, ex);
			}
			return aFolder;
		}
	}
}
