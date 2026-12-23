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
using XG.Plugin.Webserver.Compat.Sabnzbd;
using XG.Plugin.Webserver.Security;
using XG.Business.Helper;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The settings without a single secret: whether the IRC password
	/// is set instead of its value, never the web password nor its hash. The file handlers, which run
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

		// Host: saved at once, in effect from the next start
		public string BindAddress { get; set; }
		public string UrlBase { get; set; }
		public string InstanceName { get; set; }
		/// <summary>Sonarr's Application URL: in effect at once, Connect links to it</summary>
		public string ApplicationUrl { get; set; }

		// Backups (System › Backup): relative to the data folder or absolute; days
		public string BackupFolder { get; set; }
		public int BackupInterval { get; set; }
		public int BackupRetention { get; set; }
		/// <summary>days the history keeps a download, 0 for ever</summary>
		public int HistoryMaxAge { get; set; }

		// Security: in effect at once
		public AuthenticationMethod AuthenticationMethod { get; set; }
		public AuthenticationRequired AuthenticationRequired { get; set; }
		/// <summary>the username of the login, as Sonarr's: changed with the current password only, by PUT /password</summary>
		public string Username { get; set; }
		/// <summary>the networks of the reverse proxies whose X-Forwarded-For XG believes</summary>
		public IEnumerable<string> TrustedNetworks { get; set; }

		/// <summary>the hosts XG answers under; empty or *: any host. In effect at once, as the security settings</summary>
		public IEnumerable<string> AllowedHosts { get; set; }

		/// <summary>how strict the certificates of xdcc.eu, IRC on TLS, the IP lookup and the webhooks are checked; for the next connection</summary>
		public CertificateValidationType CertificateValidation { get; set; }

		// Logging: in effect at once
		/// <summary>info, debug or trace: the level the log files are written at</summary>
		public string LogLevel { get; set; }
		/// <summary>the MB a log file grows to before it rolls, 1 to 10</summary>
		public int LogSizeLimit { get; set; }

		// UI (Settings › UI), as Sonarr's config/ui: the same for every browser. Formats are moment's, as Sonarr's
		public string ShortDateFormat { get; set; }
		public string LongDateFormat { get; set; }
		public string TimeFormat { get; set; }
		/// <summary>an IANA zone of Sonarr's list, or empty for the browser's</summary>
		public string TimeZone { get; set; }
		public bool ShowRelativeDates { get; set; }
		/// <summary>auto (the system's), light or dark</summary>
		public string Theme { get; set; }
		/// <summary>fullColor or gradient</summary>
		public string HeaderColor { get; set; }
		public bool EnableColorImpairedMode { get; set; }

		// Downloads (Settings › Downloads), in effect at once: what XG_CATEGORY_FOLDERS and XG_PASSIVE_DCC_* set, else xg.config's
		/// <summary>the folder of a category, relative to readyPath</summary>
		public IEnumerable<CategoryFolder> CategoryFolders { get; set; }
		/// <summary>Folder for Every Category: one named after a category without a row</summary>
		public bool AllCategoryFolders { get; set; }
		/// <summary>Sonarr's Minimum Free Space, in MB, at least 100: below it on a disk XG downloads to, the downloads pause</summary>
		public int MinimumFreeSpace { get; set; }
		public string PassiveDccPorts { get; set; }
		public string PassiveDccPortsFile { get; set; }
		public string PassiveDccAddress { get; set; }
		public string PassiveDccAddressUrl { get; set; }
		/// <summary>read only: the public address the last lookup found, null before one did</summary>
		public string PassiveDccDetectedAddress { get; set; }

		/// <summary>the fields the environment sets (XG__AUTH__*, XG__SERVER__*, XG__LOG__LEVEL, XG_CATEGORY_FOLDERS, XG_PASSIVE_DCC_*), as authenticationRequired: PUT keeps them</summary>
		public IEnumerable<string> FromEnvironment { get; set; }

		/// <summary>the client the request is decided for, as XG sees it; null when the host does not know it</summary>
		public string ClientAddress { get; set; }

		/// <summary>the trusted proxy that named the client in X-Forwarded-For, null without one</summary>
		public string ProxyAddress { get; set; }

		public static ConfigResource From(Settings aSettings)
		{
			return From(aSettings, SecuritySettings.PolicyFrom(aSettings), null);
		}

		/// <param name="aPolicy">the security settings in effect</param>
		/// <param name="aCaller">who asks, null when the host does not know</param>
		public static ConfigResource From(Settings aSettings, NetworkPolicy aPolicy, Caller aCaller, SecurityEnvironment aEnvironment = null)
		{
			var resource = FromSettings(aSettings);
			resource.AuthenticationMethod = aPolicy.Method;
			resource.AuthenticationRequired = aPolicy.Required;
			resource.TrustedNetworks = aPolicy.TrustedNetworks.Select(n => n.ToString()).ToList();
			resource.AllowedHosts = aPolicy.AllowedHosts.ToList();
			resource.CertificateValidation = XG.Business.Helper.CertificateValidation.Mode;
			var fields = (aEnvironment ?? SecurityEnvironment.None).Fields.ToList();
			if (FileLogging.EnvironmentLevel != null)
			{
				fields.Add("logLevel");
			}
			if (Compat.Sabnzbd.CategoryFolders.Environment != null)
			{
				fields.Add("categoryFolders");
				fields.Add("allCategoryFolders");
			}
			fields.AddRange(PassiveDccFields.Where(f => f.Of(PassiveDcc.Environment) != null).Select(f => f.Name));
			resource.FromEnvironment = fields;
			if (aCaller != null)
			{
				resource.ClientAddress = aCaller.Client != null ? aCaller.Client.ToString() : (aCaller.Peer != null ? aCaller.ClientText : null);
				resource.ProxyAddress = aCaller.Forwarded && aCaller.Peer != null ? aCaller.Peer.ToString() : null;
			}
			return resource;
		}

		static ConfigResource FromSettings(Settings aSettings)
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
			var folders = Compat.Sabnzbd.CategoryFolders.Effective(aSettings);
			var passive = PassiveDcc.Environment;
			var saved = PassiveDcc.SavedIn(aSettings);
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
				MaxDownloads = aSettings.MaxDownloads,
				BindAddress = aSettings.BindAddress,
				UrlBase = aSettings.UrlBase,
				InstanceName = aSettings.InstanceName,
				ApplicationUrl = aSettings.ApplicationUrl ?? "",
				BackupFolder = aSettings.BackupFolder,
				BackupInterval = aSettings.BackupInterval,
				BackupRetention = aSettings.BackupRetention,
				HistoryMaxAge = aSettings.HistoryMaxAge,
				LogLevel = FileLogging.EnvironmentLevel ?? SavedLogLevel(aSettings) ?? FileLogging.CurrentLevel ?? "info",
				LogSizeLimit = aSettings.LogSizeLimit,
				ShortDateFormat = UiOptions.ShortDateFormats.Valid(aSettings.ShortDateFormat),
				LongDateFormat = UiOptions.LongDateFormats.Valid(aSettings.LongDateFormat),
				TimeFormat = UiOptions.TimeFormats.Valid(aSettings.TimeFormat),
				TimeZone = UiOptions.TimeZones.Valid(aSettings.TimeZone),
				ShowRelativeDates = aSettings.ShowRelativeDates,
				Theme = UiOptions.Themes.Valid(aSettings.Theme),
				HeaderColor = UiOptions.HeaderColors.Valid(aSettings.HeaderColor),
				EnableColorImpairedMode = aSettings.EnableColorImpairedMode,
				CategoryFolders = folders.Folders.Select(f => new CategoryFolder { Category = f.Category, Folder = f.Folder ?? f.Category }).ToList(),
				AllCategoryFolders = folders.All,
				MinimumFreeSpace = Math.Max(FreeSpace.DefaultMinimum, aSettings.MinimumFreeSpace),
				PassiveDccPorts = passive.Ports ?? saved.Ports ?? "",
				PassiveDccPortsFile = passive.PortsFile ?? saved.PortsFile ?? "",
				PassiveDccAddress = passive.Address ?? saved.Address ?? "",
				PassiveDccAddressUrl = passive.AddressUrl ?? saved.AddressUrl ?? "",
				PassiveDccDetectedAddress = PassiveDcc.DetectedAddress
			};
		}

		/// <summary>a passive DCC field of the web API: its variable, its value of PassiveDcc.Options, its check</summary>
		public class PassiveDccField
		{
			public string Name { get; set; }
			public string Variable { get; set; }
			public Func<PassiveDcc.Options, string> Of { get; set; }
			public Func<string, string> Error { get; set; }
		}

		public static readonly PassiveDccField[] PassiveDccFields =
		{
			new PassiveDccField { Name = "passiveDccPorts", Variable = PassiveDcc.PortsVariable, Of = o => o.Ports, Error = PassiveDcc.PortsError },
			new PassiveDccField { Name = "passiveDccPortsFile", Variable = PassiveDcc.PortsFileVariable, Of = o => o.PortsFile, Error = PassiveDcc.PortsFileError },
			new PassiveDccField { Name = "passiveDccAddress", Variable = PassiveDcc.AddressVariable, Of = o => o.Address, Error = PassiveDcc.AddressError },
			new PassiveDccField { Name = "passiveDccAddressUrl", Variable = PassiveDcc.AddressUrlVariable, Of = o => o.AddressUrl, Error = PassiveDcc.AddressUrlError }
		};

		/// <summary>the Log Level of xg.config, null when it has none (log4net's own level stays)</summary>
		public static string SavedLogLevel(Settings aSettings)
		{
			string level = (aSettings.LogLevel ?? "").Trim().ToLowerInvariant();
			return FileLogging.Levels.Contains(level) ? level : null;
		}
	}

	/// <summary>
	/// A PUT of the config: every field is optional, a missing one keeps its value, and so does an
	/// empty ircPassword. Fields it does not know, the file handlers, the *Set flags and the
	/// addresses of GET are ignored, so the client can send back what it got.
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

		public string BindAddress { get; private set; }
		public string UrlBase { get; private set; }
		public string InstanceName { get; private set; }
		public string ApplicationUrl { get; private set; }

		public string BackupFolder { get; private set; }
		public int? BackupInterval { get; private set; }
		public int? BackupRetention { get; private set; }
		public int? HistoryMaxAge { get; private set; }
		public string LogLevel { get; private set; }
		public int? LogSizeLimit { get; private set; }

		public string ShortDateFormat { get; private set; }
		public string LongDateFormat { get; private set; }
		public string TimeFormat { get; private set; }
		public string TimeZone { get; private set; }
		public bool? ShowRelativeDates { get; private set; }
		public string Theme { get; private set; }
		public string HeaderColor { get; private set; }
		public bool? EnableColorImpairedMode { get; private set; }

		public List<CategoryFolder> CategoryFolders { get; private set; }
		public bool? AllCategoryFolders { get; private set; }
		public int? MinimumFreeSpace { get; private set; }
		/// <summary>passiveDccPorts and the others, by their name of ConfigResource.PassiveDccFields; trimmed</summary>
		public Dictionary<string, string> PassiveDccValues { get; private set; }

		public bool ChangesCategoryFolders
		{
			get { return CategoryFolders != null || AllCategoryFolders.HasValue; }
		}

		public bool ChangesPassiveDcc
		{
			get { return PassiveDccValues.Count > 0; }
		}

		public bool ChangesLogging
		{
			get { return LogLevel != null || LogSizeLimit.HasValue; }
		}

		public AuthenticationMethod? AuthenticationMethod { get; private set; }
		public AuthenticationRequired? AuthenticationRequired { get; private set; }
		public List<IpNetwork> TrustedNetworks { get; private set; }
		public List<string> AllowedHosts { get; private set; }
		public CertificateValidationType? CertificateValidation { get; private set; }

		/// <summary>a change of the security settings that needs a confirmation (SecurityChange) is saved with it only</summary>
		public bool Confirm { get; private set; }

		public bool ChangesSecurity
		{
			get { return AuthenticationMethod.HasValue || AuthenticationRequired.HasValue || TrustedNetworks != null || AllowedHosts != null; }
		}

		ConfigUpdate() {}

		/// <summary>whether a folder (relative ones below aBase) is XG's ui folder or below it, whose
		/// files are served without the login, after every symbolic link on its way is followed</summary>
		internal static bool InsideTheUi(string aFolder, string aBase)
		{
			// .NET takes a ".." away as text before it writes (/lib/../x is /x to it, not the parent of
			// /lib's target), so the walk below could not say where it writes: none is taken
			if (aFolder.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(".."))
			{
				return true;
			}
			try
			{
				// the links on the way followed as the system does; a ".." is then only one of a link's target
				string folder = RealPath(Path.IsPathRooted(aFolder) ? aFolder : Path.Combine(aBase, aFolder));
				string ui = RealPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Ui.UiHandler.Folder));
				folder = folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
				ui = ui.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
				return folder.StartsWith(ui, StringComparison.OrdinalIgnoreCase);
			}
			catch (Exception)
			{
				// a path the system can not walk (a loop of links, a name it refuses) is refused too
				return true;
			}
		}

		/// <summary>a rooted path as the system walks it, part after part: each symbolic link
		/// followed where it stands, a ".." taken from where the walk is then (/proc/self/root/app/ui
		/// is /app/ui; /link/../x is the parent of the link's target, not /x). What does not exist yet
		/// is walked as text.</summary>
		internal static string RealPath(string aRootedPath)
		{
			int links = 0;
			return RealPath(aRootedPath, ref links);
		}

		static string RealPath(string aRootedPath, ref int aLinks)
		{
			string root = Path.GetPathRoot(aRootedPath);
			string path = root;
			var separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
			foreach (string part in aRootedPath.Substring(root.Length).Split(separators, StringSplitOptions.RemoveEmptyEntries))
			{
				if (part == ".")
				{
					continue;
				}
				if (part == "..")
				{
					path = Path.GetDirectoryName(path.TrimEnd(separators)) ?? root;
					continue;
				}
				path = Path.Combine(path, part);
				var info = new DirectoryInfo(path);
				if (info.LinkTarget != null)
				{
					if (++aLinks > 40)
					{
						throw new IOException("too many symbolic links: " + aRootedPath);
					}
					// a relative target is relative to the link's folder; the target may be a link again
					path = RealPath(Path.IsPathRooted(info.LinkTarget) ? info.LinkTarget : Path.Combine(Path.GetDirectoryName(path), info.LinkTarget), ref aLinks);
				}
			}
			return Path.GetFullPath(path);
		}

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
				MaxDownloads = reader.Int("maxDownloads", 0, int.MaxValue),
				// Sonarr's ranges
				BackupInterval = reader.Int("backupInterval", 1, 7),
				BackupRetention = reader.Int("backupRetention", 1, 90),
				HistoryMaxAge = reader.Int("historyMaxAge", 0, 3650)
			};
			// the nick goes into IRC commands
			if (update.IrcNick != null && (update.IrcNick.Trim().Length == 0 || update.IrcNick.Any(char.IsWhiteSpace)))
			{
				aErrors.Add("ircNick must not be empty or contain spaces");
			}

			// a finished download there would be served from XG's own address: a page or a script of it
			foreach (var folder in new[] { new { Name = "readyPath", Value = update.ReadyPath }, new { Name = "tempPath", Value = update.TempPath } })
			{
				if (!string.IsNullOrWhiteSpace(folder.Value) && InsideTheUi(folder.Value.Trim(), Environment.CurrentDirectory))
				{
					aErrors.Add(folder.Name + " must not be inside XG's ui folder, whose files are served to anyone, nor hold a '..' or a link that can not be followed");
				}
			}

			string error;
			string text = reader.String("bindAddress", 64);
			if (text != null)
			{
				update.BindAddress = HostOptions.NormalizeBindAddress(text, out error);
				AddError(aErrors, "bindAddress", error);
			}
			text = reader.String("urlBase", 256);
			if (text != null)
			{
				update.UrlBase = HostOptions.NormalizeUrlBase(text, out error);
				AddError(aErrors, "urlBase", error);
			}
			text = reader.String("instanceName", 256);
			if (text != null)
			{
				update.InstanceName = HostOptions.NormalizeInstanceName(text, out error);
				AddError(aErrors, "instanceName", error);
			}
			text = reader.String("applicationUrl", 2048);
			if (text != null)
			{
				update.ApplicationUrl = HostOptions.NormalizeApplicationUrl(text, out error);
				AddError(aErrors, "applicationUrl", error);
			}

			text = reader.String("backupFolder", 1024);
			if (text != null)
			{
				if (text.Trim().Length == 0 || text.Any(char.IsControl))
				{
					aErrors.Add("backupFolder must not be empty or hold control characters");
				}
				else if (InsideTheUi(text.Trim(), Settings.Default.GetAppDataPath()))
				{
					// the UI's files are served without the login: a backup there would be too
					aErrors.Add("backupFolder must not be inside XG's ui folder, whose files are served to anyone, nor hold a '..' or a link that can not be followed");
				}
				else
				{
					update.BackupFolder = text.Trim();
				}
			}

			text = reader.String("authenticationMethod", 64);
			if (text != null)
			{
				AuthenticationMethod method;
				if (SecuritySettings.TryParseMethod(text, out method))
				{
					update.AuthenticationMethod = method;
				}
				else
				{
					aErrors.Add("authenticationMethod must be one of " + string.Join(", ", SecuritySettings.ApiNames<AuthenticationMethod>()));
				}
			}
			text = reader.String("authenticationRequired", 64);
			if (text != null)
			{
				AuthenticationRequired required;
				if (SecuritySettings.TryParseRequired(text, out required))
				{
					update.AuthenticationRequired = required;
				}
				else
				{
					aErrors.Add("authenticationRequired must be one of " + string.Join(", ", SecuritySettings.ApiNames<AuthenticationRequired>()));
				}
			}
			text = reader.String("certificateValidation", 64);
			if (text != null)
			{
				CertificateValidationType mode;
				if (XG.Business.Helper.CertificateValidation.TryParse(text, out mode))
				{
					update.CertificateValidation = mode;
				}
				else
				{
					aErrors.Add("certificateValidation must be one of " + string.Join(", ", SecuritySettings.ApiNames<CertificateValidationType>()));
				}
			}
			update.TrustedNetworks = Networks(reader, "trustedNetworks", aErrors);
			var hosts = reader.Strings("allowedHosts", Security.AllowedHosts.MaxEntries, HostName.MaxLength + 2);
			if (hosts != null)
			{
				var invalid = new List<string>();
				update.AllowedHosts = Security.AllowedHosts.ParseList(hosts, invalid);
				aErrors.AddRange(invalid.Select(e => "allowedHosts: " + e));
			}
			text = reader.String("logLevel", 16);
			if (text != null)
			{
				string level = text.Trim().ToLowerInvariant();
				if (!FileLogging.Levels.Contains(level))
				{
					aErrors.Add("logLevel must be one of " + string.Join(", ", FileLogging.Levels));
				}
				else if (FileLogging.EnvironmentLevel != null && level != FileLogging.EnvironmentLevel)
				{
					aErrors.Add("logLevel is set by " + FileLogging.LevelVariable + " in the environment");
				}
				else if (FileLogging.EnvironmentLevel == null)
				{
					update.LogLevel = level;
				}
			}
			update.LogSizeLimit = reader.Int("logSizeLimit", 1, 10);
			update.ShortDateFormat = UiOptions.ShortDateFormats.Read(reader, aErrors);
			update.LongDateFormat = UiOptions.LongDateFormats.Read(reader, aErrors);
			update.TimeFormat = UiOptions.TimeFormats.Read(reader, aErrors);
			update.TimeZone = UiOptions.TimeZones.Read(reader, aErrors);
			update.ShowRelativeDates = reader.Bool("showRelativeDates");
			update.Theme = UiOptions.Themes.Read(reader, aErrors);
			update.HeaderColor = UiOptions.HeaderColors.Read(reader, aErrors);
			update.EnableColorImpairedMode = reader.Bool("enableColorImpairedMode");

			if (reader.Has("categoryFolders"))
			{
				update.CategoryFolders = Compat.Sabnzbd.CategoryFolders.Parse(aBody["categoryFolders"], aErrors);
			}
			update.AllCategoryFolders = reader.Bool("allCategoryFolders");
			// Sonarr's lowest
			update.MinimumFreeSpace = reader.Int("minimumFreeSpace", FreeSpace.DefaultMinimum, int.MaxValue);
			// none needs the password: XG only listens and asks, and the ports file is never shown
			update.PassiveDccValues = new Dictionary<string, string>();
			foreach (var field in ConfigResource.PassiveDccFields)
			{
				text = reader.String(field.Name, 1024);
				if (text == null)
				{
					continue;
				}
				// empty: not set
				string value = text.Trim();
				string wrong = value != "" ? field.Error(value) : null;
				if (wrong != null)
				{
					aErrors.Add(field.Name + ": " + wrong);
				}
				else
				{
					update.PassiveDccValues[field.Name] = value;
				}
			}

			update.Confirm = reader.Bool("confirm") ?? false;
			return update;
		}

		/// <summary>
		/// The checks of Settings › Downloads that need the settings: what the environment sets is
		/// refused when it changes (and not saved when it is sent back the same), and a category folder
		/// must stay below the Download Folder, the one of this update when it has one.
		/// </summary>
		public void CheckDownloads(Settings aSettings, List<string> aErrors)
		{
			var environment = Compat.Sabnzbd.CategoryFolders.Environment;
			if (environment != null && ChangesCategoryFolders)
			{
				bool changed = (AllCategoryFolders.HasValue && AllCategoryFolders.Value != environment.All) ||
					(CategoryFolders != null && !SameFolders(CategoryFolders, environment.Folders));
				if (changed)
				{
					aErrors.Add("categoryFolders is set from the environment (" + Compat.Sabnzbd.CategoryFolders.Variable + "): change it there");
				}
				CategoryFolders = null;
				AllCategoryFolders = null;
			}
			var passive = PassiveDcc.Environment;
			foreach (var field in ConfigResource.PassiveDccFields)
			{
				string value;
				string set = field.Of(passive);
				if (set != null && PassiveDccValues.TryGetValue(field.Name, out value))
				{
					if (value != set)
					{
						aErrors.Add(field.Name + " is set from the environment (" + field.Variable + "): change it there");
					}
					PassiveDccValues.Remove(field.Name);
				}
			}
			if (CategoryFolders != null)
			{
				string ready = !string.IsNullOrWhiteSpace(ReadyPath) ? ReadyPath.Trim() : aSettings.ReadyPath;
				foreach (var row in CategoryFolders)
				{
					string error = Compat.Sabnzbd.CategoryFolders.PlaceError(row.Folder, ready);
					if (error != null)
					{
						aErrors.Add("categoryFolders: " + error);
					}
				}
			}
		}

		static bool SameFolders(IList<CategoryFolder> aOne, IList<CategoryFolder> aOther)
		{
			return aOne.Count == aOther.Count && aOne.All(f => aOther.Any(o =>
				string.Equals(o.Category, f.Category, StringComparison.OrdinalIgnoreCase) && (o.Folder ?? o.Category) == f.Folder));
		}

		static void AddError(List<string> aErrors, string aName, string aError)
		{
			if (aError != null)
			{
				aErrors.Add(aName + ": " + aError);
			}
		}

		const int MaxNetworks = 100;

		static List<IpNetwork> Networks(BodyReader aReader, string aName, List<string> aErrors)
		{
			var entries = aReader.Strings(aName, MaxNetworks, 64);
			if (entries == null)
			{
				return null;
			}
			var invalid = new List<string>();
			var networks = IpNetwork.ParseTrusted(entries, invalid);
			aErrors.AddRange(invalid.Select(e => aName + ": " + e));
			return networks;
		}

		/// <summary>
		/// What the update changes of a setting the environment sets: such a change is refused, the
		/// same value is taken as sent back.
		/// </summary>
		public void CheckEnvironment(NetworkPolicy aCurrent, SecurityEnvironment aEnvironment, List<string> aErrors)
		{
			Refuse(aErrors, aEnvironment, "authenticationMethod", AuthenticationMethod.HasValue && AuthenticationMethod.Value != aCurrent.Method);
			Refuse(aErrors, aEnvironment, "authenticationRequired", AuthenticationRequired.HasValue && AuthenticationRequired.Value != aCurrent.Required);
			Refuse(aErrors, aEnvironment, "trustedNetworks", TrustedNetworks != null && !SameItems(TrustedNetworks, aCurrent.TrustedNetworks));
			Refuse(aErrors, aEnvironment, "allowedHosts", AllowedHosts != null && !SameItems(AllowedHosts, aCurrent.AllowedHosts));
		}

		static void Refuse(List<string> aErrors, SecurityEnvironment aEnvironment, string aField, bool aChanged)
		{
			if (aChanged && aEnvironment.Sets(aField))
			{
				aErrors.Add(aField + " is set from the environment (" + SecurityEnvironment.VariableOf(aField) + "): change it there");
			}
		}

		static bool SameItems<T>(ICollection<T> aOne, ICollection<T> aOther)
		{
			return aOne.Count == aOther.Count && aOne.All(aOther.Contains);
		}

		/// <summary>
		/// The security settings with this update; null when it changes none of them.
		/// </summary>
		public NetworkPolicy SecurityOf(NetworkPolicy aCurrent)
		{
			if (!ChangesSecurity)
			{
				return null;
			}
			return new NetworkPolicy(
				AuthenticationMethod ?? aCurrent.Method,
				AuthenticationRequired ?? aCurrent.Required,
				TrustedNetworks ?? aCurrent.TrustedNetworks,
				AllowedHosts ?? aCurrent.AllowedHosts,
				aCurrent.TrustCgnatIpAddresses);
		}

		/// <summary>
		/// Sets what the update holds; the caller saves the settings.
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
			if (BindAddress != null) aSettings.BindAddress = BindAddress;
			if (UrlBase != null) aSettings.UrlBase = UrlBase;
			if (InstanceName != null) aSettings.InstanceName = InstanceName;
			if (ApplicationUrl != null) aSettings.ApplicationUrl = ApplicationUrl;
			if (BackupFolder != null) aSettings.BackupFolder = BackupFolder;
			if (BackupInterval.HasValue) aSettings.BackupInterval = BackupInterval.Value;
			if (BackupRetention.HasValue) aSettings.BackupRetention = BackupRetention.Value;
			if (HistoryMaxAge.HasValue) aSettings.HistoryMaxAge = HistoryMaxAge.Value;
			if (LogLevel != null) aSettings.LogLevel = LogLevel;
			if (LogSizeLimit.HasValue) aSettings.LogSizeLimit = LogSizeLimit.Value;
			if (ShortDateFormat != null) aSettings.ShortDateFormat = ShortDateFormat;
			if (LongDateFormat != null) aSettings.LongDateFormat = LongDateFormat;
			if (TimeFormat != null) aSettings.TimeFormat = TimeFormat;
			if (TimeZone != null) aSettings.TimeZone = TimeZone;
			if (ShowRelativeDates.HasValue) aSettings.ShowRelativeDates = ShowRelativeDates.Value;
			if (Theme != null) aSettings.Theme = Theme;
			if (HeaderColor != null) aSettings.HeaderColor = HeaderColor;
			if (EnableColorImpairedMode.HasValue) aSettings.EnableColorImpairedMode = EnableColorImpairedMode.Value;
			if (CertificateValidation.HasValue) aSettings.CertificateValidation = CertificateValidation.Value.ToString();
			if (CategoryFolders != null) aSettings.CategoryFolders = Compat.Sabnzbd.CategoryFolders.Serialize(CategoryFolders);
			if (AllCategoryFolders.HasValue) aSettings.AllCategoryFolders = AllCategoryFolders.Value;
			if (MinimumFreeSpace.HasValue) aSettings.MinimumFreeSpace = MinimumFreeSpace.Value;
			string passive;
			if (PassiveDccValues.TryGetValue("passiveDccPorts", out passive)) aSettings.PassiveDccPorts = passive;
			if (PassiveDccValues.TryGetValue("passiveDccPortsFile", out passive)) aSettings.PassiveDccPortsFile = passive;
			if (PassiveDccValues.TryGetValue("passiveDccAddress", out passive)) aSettings.PassiveDccAddress = passive;
			if (PassiveDccValues.TryGetValue("passiveDccAddressUrl", out passive)) aSettings.PassiveDccAddressUrl = passive;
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
	/// The choices of Settings › UI, Sonarr's: a field takes one of them, as written. The first is
	/// XG's default, also for a value of xg.config that is none of them; Sonarr's default time is
	/// h(:mm)a, XG keeps the 24 hours it always showed. The time zone defaults to none, the browser's.
	/// </summary>
	public class UiOptions
	{
		public static readonly UiOptions ShortDateFormats = new UiOptions("shortDateFormat", "MMM D YYYY", "DD MMM YYYY", "MM/D/YYYY", "MM/DD/YYYY", "DD/MM/YYYY", "YYYY-MM-DD");
		public static readonly UiOptions LongDateFormats = new UiOptions("longDateFormat", "dddd, MMMM D YYYY", "dddd, D MMMM YYYY");
		public static readonly UiOptions TimeFormats = new UiOptions("timeFormat", "HH:mm", "h(:mm)a");
		public static readonly UiOptions Themes = new UiOptions("theme", "auto", "light", "dark");
		public static readonly UiOptions HeaderColors = new UiOptions("headerColor", "fullColor", "gradient");
		// too many to list in an error, which names the value instead
		public static readonly UiOptions TimeZones = new UiOptions("timeZone", TimeZoneValues()) { _listInErrors = false };

		bool _listInErrors = true;

		public string Name { get; private set; }
		public IList<string> Values { get; private set; }

		UiOptions(string aName, params string[] aValues)
		{
			Name = aName;
			Values = aValues;
		}

		public string Default
		{
			get { return Values[0]; }
		}

		/// <summary>the value, or the default when it is none of the choices</summary>
		public string Valid(string aValue)
		{
			return aValue != null && Values.Contains(aValue) ? aValue : Default;
		}

		/// <summary>the field of the body, null when it is missing or wrong (then in aErrors)</summary>
		public string Read(BodyReader aReader, List<string> aErrors)
		{
			string value = aReader.String(Name, 32);
			if (value == null || Values.Contains(value))
			{
				return value;
			}
			aErrors.Add(_listInErrors
				? Name + " must be one of " + string.Join(", ", Values)
				: Name + " " + value + " is not one of the time zones of Settings › UI");
			return null;
		}

		/// <summary>
		/// "" (the browser's) and Sonarr's zones, from the file the UI's list is made of
		/// (ui/src/Utilities/Date/timeZones.json, embedded): one list for both
		/// </summary>
		static string[] TimeZoneValues()
		{
			using (var stream = typeof(UiOptions).Assembly.GetManifestResourceStream("XG.Plugin.Webserver.timeZones.json"))
			using (var reader = new StreamReader(stream))
			{
				var zones = JArray.Parse(reader.ReadToEnd()).Select(zone => (string) zone["key"]);
				return new[] { "" }.Concat(zones).ToArray();
			}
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

		/// <summary>
		/// An array of at most aMaxCount strings (String's rules for each).
		/// </summary>
		public List<string> Strings(string aName, int aMaxCount, int aMaxLength)
		{
			var token = Token(aName);
			if (token == null)
			{
				return null;
			}
			if (token.Type != JTokenType.Array || token.Count() > aMaxCount || token.Any(t => t.Type != JTokenType.String))
			{
				_errors.Add(aName + " must be a list of at most " + aMaxCount + " strings");
				return null;
			}
			var values = token.Select(t => t.Value<string>()).ToList();
			if (values.Any(v => v.Length > aMaxLength || v.Any(char.IsControl)))
			{
				_errors.Add(aName + " must have strings of at most " + aMaxLength + " characters, without control characters");
				return null;
			}
			return values;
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
