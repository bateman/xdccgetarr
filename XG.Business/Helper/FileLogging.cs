//
//  FileLogging.cs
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
using System.Text.RegularExpressions;
using log4net;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository.Hierarchy;

namespace XG.Business.Helper
{
	/// <summary>
	/// The log files of System → Log Files, as Sonarr's: xg.txt from Info on, always; xg.debug.txt
	/// and xg.trace.txt only at the Debug and Trace log levels. Each rolls at the Log Size Limit
	/// into at most Log Rotate archives (xg.1.txt, the newest, …). They are written beside whatever
	/// log4net.xml configures, through LogSecrets.
	///
	/// The Log Level of the settings or of XG__LOG__LEVEL sets log4net's root level; without one,
	/// the level of log4net's own configuration stays and the files follow it. The console and the
	/// other appenders of log4net.xml show what they showed before, never below Info, as Sonarr's.
	/// </summary>
	public static class FileLogging
	{
		public const string LevelVariable = "XG__LOG__LEVEL";
		public const string InfoFile = "xg.txt";
		public const string DebugFile = "xg.debug.txt";
		public const string TraceFile = "xg.trace.txt";

		/// <summary>the levels of the setting, as Sonarr names them</summary>
		public static readonly string[] Levels = { "info", "debug", "trace" };

		/// <summary>a name of the folder that a request may ask for: no path, no other file</summary>
		public static readonly Regex FileName = new Regex(@"^[-.a-zA-Z0-9]+\.txt$", RegexOptions.CultureInvariant);

		const string Layout = "%date{yyyy-MM-dd HH:mm:ss.f}|%level|%logger|%message%newline%exception";

		static readonly ILog Log = LogManager.GetLogger(typeof(FileLogging));
		static readonly object Lock = new object();
		static readonly Dictionary<string, RollingFileAppender> Files = new Dictionary<string, RollingFileAppender>();
		static readonly Dictionary<IAppender, Level> Thresholds = new Dictionary<IAppender, Level>();

		static Level _configuredLevel;
		static bool _wasConfigured;
		// the Log Level asked for, null for log4net's own; and the level the files are written at
		static string _chosen;
		static Level _level;
		static int _sizeLimit = 1;
		static int _rotate = 50;

		/// <summary>the level XG__LOG__LEVEL sets, which the settings page can not change; null without it</summary>
		public static string EnvironmentLevel { get; set; }

		/// <summary>the folder of the files; null before Start</summary>
		public static string Folder { get; private set; }

		static Logger Root
		{
			get { return ((Hierarchy) LogManager.GetRepository()).Root; }
		}

		/// <summary>
		/// log4net.xml (aFile) when it sets up an appender, else XG's own console. An empty file counts
		/// as missing: Docker leaves one as the mount point of a log4net.xml that is no longer mounted.
		/// </summary>
		public static void Configure(string aFile)
		{
			var repository = (Hierarchy) LogManager.GetRepository();
			string problem = null;
			try
			{
				if (File.Exists(aFile) && !string.IsNullOrWhiteSpace(File.ReadAllText(aFile)))
				{
					// for a file that is not XML log4net writes why to stderr, and throws nothing
					XmlConfigurator.Configure(repository, new FileInfo(aFile));
					if (repository.GetAppenders().Length > 0)
					{
						return;
					}
					problem = "is not valid XML or adds no appender";
				}
			}
			catch (Exception ex)
			{
				problem = "can not be read (" + ex.GetType().Name + ")";
			}

			// without the levels a file that adds no appender may have set
			repository.ResetConfiguration();
			repository.Root.AddAppender(Console());
			// the log files from Info on: Debug only when the Log Level asks for it
			repository.Root.Level = Level.Info;
			repository.Configured = true;
			if (problem != null)
			{
				Log.Warn("Configure() " + aFile + " " + problem + ": using XG's own console log");
			}
		}

		/// <summary>
		/// XG's own console, when no log4net.xml sets one up: from Info on, without the secrets.
		/// </summary>
		public static ConsoleAppender Console()
		{
			var layout = new RedactingLayout("%date{yyyy-MM-dd HH:mm:ss} %-5level %logger{1}: %message%newline%exception");
			layout.ActivateOptions();
			var console = new ConsoleAppender { Name = "Console", Layout = layout, Threshold = Level.Info };
			console.ActivateOptions();
			return console;
		}

		/// <summary>
		/// The level XG logs at: aEnvironment (XG__LOG__LEVEL) when it is one, else aSetting; null
		/// for log4net's own. aError tells why aEnvironment was not taken.
		/// </summary>
		public static string LevelFrom(string aEnvironment, string aSetting, out string aError)
		{
			aError = null;
			if (aEnvironment != null)
			{
				string level = aEnvironment.Trim().ToLowerInvariant();
				if (Levels.Contains(level))
				{
					return level;
				}
				aError = LevelVariable + " '" + aEnvironment + "' is not one of " + string.Join(", ", Levels) + ": using the setting";
			}
			string setting = (aSetting ?? "").Trim().ToLowerInvariant();
			return Levels.Contains(setting) ? setting : null;
		}

		/// <summary>
		/// Adds the files to log4net, which must be configured (log4net.xml or XG's own console).
		/// </summary>
		public static void Start(string aFolder, string aLevel, int aSizeLimit, int aRotate)
		{
			lock (Lock)
			{
				Folder = aFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
				Directory.CreateDirectory(Folder);
				_configuredLevel = Root.Level ?? Level.Debug;
				// log4net drops every event of a repository nobody configured: the files are a configuration
				_wasConfigured = LogManager.GetRepository().Configured;
				LogManager.GetRepository().Configured = true;
				Thresholds.Clear();
				foreach (var appender in Root.Appenders.OfType<AppenderSkeleton>())
				{
					Thresholds[appender] = appender.Threshold;
				}
				ApplyLocked(aLevel, aSizeLimit, aRotate);
			}
		}

		/// <summary>
		/// A new Log Level, Log Size Limit or Log Rotate, at once. aLevel null: log4net's own level.
		/// </summary>
		public static void Apply(string aLevel, int aSizeLimit, int aRotate)
		{
			lock (Lock)
			{
				if (Folder == null)
				{
					return;
				}
				string before = Name(_level);
				ApplyLocked(aLevel, aSizeLimit, aRotate);
				string after = Name(_level);
				if (before != after)
				{
					Log.Info("Apply() log level " + after + (aLevel == null ? " (log4net's own)" : ""));
				}
			}
		}

		static void ApplyLocked(string aLevel, int aSizeLimit, int aRotate)
		{
			_sizeLimit = Math.Clamp(aSizeLimit, 1, 10);
			_rotate = Math.Clamp(aRotate, 1, 100);
			Level chosen = ToLevel(aLevel);
			_chosen = chosen != null ? Name(chosen) : null;
			Root.Level = chosen ?? _configuredLevel;
			_level = chosen ?? Effective(_configuredLevel);

			// the console and the others of log4net.xml: not below Info for a Debug or Trace level
			foreach (var pair in Thresholds)
			{
				var appender = (AppenderSkeleton) pair.Key;
				appender.Threshold = chosen != null ? Highest(Level.Info, pair.Value, _configuredLevel) : pair.Value;
			}

			Ensure(InfoFile, Level.Info, true);
			Ensure(DebugFile, Level.Debug, _level <= Level.Debug);
			Ensure(TraceFile, Level.Trace, _level <= Level.Trace);
			foreach (var file in Files.Values)
			{
				file.MaximumFileSize = _sizeLimit + "MB";
				file.MaxSizeRollBackups = _rotate;
			}
			((Hierarchy) LogManager.GetRepository()).RaiseConfigurationChanged(EventArgs.Empty);
		}

		// the files of a level only while XG logs at it: log4net creates a file as it opens it
		static void Ensure(string aName, Level aThreshold, bool aWanted)
		{
			RollingFileAppender file;
			bool open = Files.TryGetValue(aName, out file);
			if (aWanted && !open)
			{
				var layout = new RedactingLayout(Layout);
				layout.ActivateOptions();
				file = new RollingFileAppender
				{
					Name = "XgFile " + aName,
					File = Folder + aName,
					AppendToFile = true,
					RollingStyle = RollingFileAppender.RollingMode.Size,
					StaticLogFileName = true,
					PreserveLogFileNameExtension = true,
					MaximumFileSize = _sizeLimit + "MB",
					MaxSizeRollBackups = _rotate,
					Threshold = aThreshold,
					Layout = layout
				};
				file.ActivateOptions();
				Root.AddAppender(file);
				Files[aName] = file;
			}
			else if (!aWanted && open)
			{
				Root.RemoveAppender(file);
				file.Close();
				Files.Remove(aName);
			}
		}

		/// <summary>
		/// Takes the files out of log4net and gives it back its own level and thresholds (the tests).
		/// </summary>
		public static void Stop()
		{
			lock (Lock)
			{
				if (Folder == null)
				{
					return;
				}
				foreach (string name in Files.Keys.ToArray())
				{
					Ensure(name, Level.Off, false);
				}
				foreach (var pair in Thresholds)
				{
					((AppenderSkeleton) pair.Key).Threshold = pair.Value;
				}
				Thresholds.Clear();
				Root.Level = _configuredLevel;
				LogManager.GetRepository().Configured = _wasConfigured;
				Folder = null;
				_chosen = null;
				_level = null;
			}
		}

		/// <summary>the log files, newest first by their last write</summary>
		public static IList<FileInfo> List()
		{
			if (Folder == null || !Directory.Exists(Folder))
			{
				return new List<FileInfo>();
			}
			return new DirectoryInfo(Folder).GetFiles("*.txt")
				.Where(f => FileName.IsMatch(f.Name))
				.OrderByDescending(f => f.LastWriteTimeUtc)
				.ToList();
		}

		/// <summary>the path of a log file by its name; null for a name that is not one</summary>
		public static string PathOf(string aName)
		{
			if (Folder == null || aName == null || !FileName.IsMatch(aName))
			{
				return null;
			}
			string path = Folder + aName;
			return File.Exists(path) ? path : null;
		}

		/// <summary>
		/// Deletes every log file; the open ones start again empty. Returns how many were deleted.
		/// </summary>
		public static int Clear()
		{
			lock (Lock)
			{
				if (Folder == null)
				{
					return 0;
				}
				string[] open = Files.Keys.ToArray();
				foreach (string name in open)
				{
					Ensure(name, Level.Off, false);
				}
				int deleted = 0;
				foreach (var file in List())
				{
					try
					{
						file.Delete();
						deleted++;
					}
					catch (IOException)
					{
						// another process holds it: it stays
					}
					catch (UnauthorizedAccessException)
					{
					}
				}
				ApplyLocked(_chosen, _sizeLimit, _rotate);
				return deleted;
			}
		}

		// what an appender let through before, and never below Info: a Debug or Trace level is for the files
		static Level Highest(params Level[] aLevels)
		{
			return aLevels.Where(l => l != null).Max();
		}

		static Level ToLevel(string aLevel)
		{
			switch ((aLevel ?? "").Trim().ToLowerInvariant())
			{
				case "info":
					return Level.Info;
				case "debug":
					return Level.Debug;
				case "trace":
					return Level.Trace;
				default:
					return null;
			}
		}

		// the level of the setting that log4net's own level comes closest to
		static Level Effective(Level aLevel)
		{
			if (aLevel <= Level.Trace)
			{
				return Level.Trace;
			}
			return aLevel <= Level.Debug ? Level.Debug : Level.Info;
		}

		static string Name(Level aLevel)
		{
			if (aLevel == null)
			{
				return null;
			}
			return aLevel <= Level.Trace ? "trace" : aLevel <= Level.Debug ? "debug" : "info";
		}

		/// <summary>the level the files are written at: info, debug or trace</summary>
		public static string CurrentLevel
		{
			get
			{
				lock (Lock)
				{
					return Name(_level);
				}
			}
		}

		sealed class RedactingLayout : PatternLayout
		{
			public RedactingLayout(string aPattern) : base(aPattern)
			{
			}

			public override void Format(TextWriter aWriter, LoggingEvent aEvent)
			{
				var text = new StringWriter();
				base.Format(text, aEvent);
				aWriter.Write(LogSecrets.Redact(text.ToString()));
			}
		}
	}
}
