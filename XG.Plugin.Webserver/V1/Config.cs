//
//  Config.cs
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
using System.IO;
using System.Linq;
using System.Reflection;
using log4net;
using Newtonsoft.Json.Linq;
using XG.Config.Properties;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The settings of the config hub without a single secret: whether the IRC password
	/// is set instead of its value, never the web password. The file handlers, which run
	/// commands after every download, are changed by PUT /config/filehandlers only (FileHandlerUpdate).
	/// </summary>
	public class ConfigResource
	{
		public bool AutoRegisterNickserv { get; set; }
		public IEnumerable<FileHandler> FileHandlers { get; set; }
		public string IrcNick { get; set; }
		public bool IrcPasswordSet { get; set; }
		public string IrcRegisterEmail { get; set; }
		public int MaxDownloadSpeedInKB { get; set; }
		public string ReadyPath { get; set; }
		public string TempPath { get; set; }
		public bool UseWebserver { get; set; }
		public int WebserverPort { get; set; }
		public int MaxDownloads { get; set; }

		public static ConfigResource From(Settings aSettings)
		{
			IEnumerable<FileHandler> fileHandlers;
			try
			{
				fileHandlers = aSettings.GetFileHandlers();
			}
			catch (Exception)
			{
				fileHandlers = null;
			}
			return new ConfigResource
			{
				AutoRegisterNickserv = aSettings.AutoRegisterNickserv,
				FileHandlers = fileHandlers ?? new FileHandler[0],
				IrcNick = aSettings.IrcNick,
				IrcPasswordSet = !string.IsNullOrEmpty(aSettings.IrcPasswort),
				IrcRegisterEmail = aSettings.IrcRegisterEmail,
				MaxDownloadSpeedInKB = aSettings.MaxDownloadSpeedInKB,
				ReadyPath = aSettings.ReadyPath,
				TempPath = aSettings.TempPath,
				UseWebserver = aSettings.UseWebserver,
				WebserverPort = aSettings.WebserverPort,
				MaxDownloads = aSettings.MaxDownloads
			};
		}
	}

	/// <summary>
	/// A PUT of the config: every field is optional, a missing one keeps its value, and so does an
	/// empty ircPassword. Fields it does not know, the file handlers and the
	/// *Set flags of GET are ignored, so the client can send back what it got.
	/// </summary>
	public class ConfigUpdate
	{
		public bool? AutoRegisterNickserv { get; private set; }
		public string IrcNick { get; private set; }
		public string IrcPassword { get; private set; }
		public string IrcRegisterEmail { get; private set; }
		public int? MaxDownloadSpeedInKB { get; private set; }
		public string ReadyPath { get; private set; }
		public string TempPath { get; private set; }
		public bool? UseWebserver { get; private set; }
		public int? WebserverPort { get; private set; }
		public int? MaxDownloads { get; private set; }

		ConfigUpdate() {}

		/// <param name="aErrors">gets what is wrong; nothing may be applied then</param>
		public static ConfigUpdate Parse(JObject aBody, List<string> aErrors)
		{
			var reader = new BodyReader(aBody, aErrors);
			var update = new ConfigUpdate
			{
				AutoRegisterNickserv = reader.Bool("autoRegisterNickserv"),
				IrcNick = reader.String("ircNick"),
				IrcPassword = reader.String("ircPassword"),
				IrcRegisterEmail = reader.String("ircRegisterEmail"),
				MaxDownloadSpeedInKB = reader.Int("maxDownloadSpeedInKB", 0, int.MaxValue),
				ReadyPath = reader.String("readyPath"),
				TempPath = reader.String("tempPath"),
				UseWebserver = reader.Bool("useWebserver"),
				WebserverPort = reader.Int("webserverPort", 1, 65535),
				MaxDownloads = reader.Int("maxDownloads", 0, int.MaxValue)
			};
			// the nick goes into IRC commands
			if (update.IrcNick != null && (update.IrcNick.Trim().Length == 0 || update.IrcNick.Any(char.IsWhiteSpace)))
			{
				aErrors.Add("ircNick must not be empty or contain spaces");
			}
			return update;
		}

		/// <summary>
		/// Sets what the update holds, like the config hub's Save; the caller saves the settings.
		/// </summary>
		public void ApplyTo(Settings aSettings)
		{
			if (AutoRegisterNickserv.HasValue) aSettings.AutoRegisterNickserv = AutoRegisterNickserv.Value;
			if (IrcNick != null) aSettings.IrcNick = IrcNick.Trim();
			if (!string.IsNullOrEmpty(IrcPassword)) aSettings.IrcPasswort = IrcPassword;
			if (IrcRegisterEmail != null) aSettings.IrcRegisterEmail = IrcRegisterEmail;
			if (MaxDownloadSpeedInKB.HasValue) aSettings.MaxDownloadSpeedInKB = MaxDownloadSpeedInKB.Value;
			if (ReadyPath != null) aSettings.ReadyPath = NormalizeFolder(ReadyPath, aSettings.ReadyPath);
			if (TempPath != null) aSettings.TempPath = NormalizeFolder(TempPath, aSettings.TempPath);
			if (UseWebserver.HasValue) aSettings.UseWebserver = UseWebserver.Value;
			if (WebserverPort.HasValue) aSettings.WebserverPort = WebserverPort.Value;
			if (MaxDownloads.HasValue) aSettings.MaxDownloads = MaxDownloads.Value;
		}

		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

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
				Log.Error("ApplyTo() cant create " + aFolder, ex);
			}
			return aFolder;
		}
	}

	/// <summary>
	/// Reads typed, optional fields of a JSON body and collects what is wrong with them.
	/// A null value counts as missing.
	/// </summary>
	public class BodyReader
	{
		readonly JObject _body;
		readonly List<string> _errors;

		public BodyReader(JObject aBody, List<string> aErrors)
		{
			_body = aBody ?? new JObject();
			_errors = aErrors;
		}

		JToken Token(string aName)
		{
			JToken token;
			return _body.TryGetValue(aName, out token) && token.Type != JTokenType.Null ? token : null;
		}

		public bool Has(string aName)
		{
			return Token(aName) != null;
		}

		public bool? Bool(string aName)
		{
			var token = Token(aName);
			if (token == null)
			{
				return null;
			}
			if (token.Type != JTokenType.Boolean)
			{
				_errors.Add(aName + " must be true or false");
				return null;
			}
			return token.Value<bool>();
		}

		/// <summary>
		/// A string without control characters: they would end an IRC command or a settings line.
		/// </summary>
		public string String(string aName, int aMaxLength = 1024)
		{
			var token = Token(aName);
			if (token == null)
			{
				return null;
			}
			if (token.Type != JTokenType.String)
			{
				_errors.Add(aName + " must be a string");
				return null;
			}
			string value = token.Value<string>();
			if (value.Length > aMaxLength || value.Any(char.IsControl))
			{
				_errors.Add(aName + " must be at most " + aMaxLength + " characters, without control characters");
				return null;
			}
			return value;
		}

		public Int64? Long(string aName, Int64 aMin, Int64 aMax)
		{
			var token = Token(aName);
			if (token == null)
			{
				return null;
			}
			Int64 value;
			try
			{
				value = token.Value<Int64>();
			}
			catch (Exception)
			{
				value = aMin - 1;
			}
			if (token.Type != JTokenType.Integer || value < aMin || value > aMax)
			{
				_errors.Add(aName + " must be a whole number from " + aMin + " to " + aMax);
				return null;
			}
			return value;
		}

		public int? Int(string aName, int aMin, int aMax)
		{
			var value = Long(aName, aMin, aMax);
			return value.HasValue ? (int)value.Value : (int?)null;
		}

		public Guid? ReadGuid(string aName)
		{
			var value = String(aName, 64);
			if (value == null)
			{
				return null;
			}
			Guid guid;
			if (!Guid.TryParse(value.Trim(), out guid))
			{
				_errors.Add(aName + " must be a guid");
				return null;
			}
			return guid;
		}
	}
}
