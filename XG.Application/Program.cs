// 
//  Programm.cs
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
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using log4net;
using log4net.Appender;
using log4net.Config;
using log4net.Core;
using log4net.Layout;
using log4net.Repository.Hierarchy;
using XG.Config.Properties;
using XG.Business;
using XG.Business.Helper;

namespace XG.Application
{
	class Programm
	{
		static App app;
		static bool _passwordMigrated;

		// kept for the life of XG: a registration that is collected stops handling its signal
		static readonly List<PosixSignalRegistration> Signals = new List<PosixSignalRegistration>();
		static int _signalled;

		[DllImport("libc", SetLastError = true)]
		static extern uint geteuid();

		/// <summary>
		/// A stop (docker stop sends SIGTERM, Ctrl+C SIGINT; on Windows the console's close and
		/// shutdown events): App.Shutdown, which stops the plugins, writes the store and exits with 0.
		/// While XG is still opening its data, or waits after a FATAL, there is nothing to stop yet:
		/// it exits with 1 at once. A second signal while XG stops is left to the runtime, which ends
		/// the process.
		/// </summary>
		static void Stop(PosixSignalContext aContext)
		{
			if (Interlocked.Exchange(ref _signalled, 1) == 1)
			{
				return;
			}
			// XG ends the process itself, once it has stopped
			aContext.Cancel = true;
			string signal = aContext.Signal.ToString();
			new Thread(() =>
			{
				if (app == null)
				{
					Environment.Exit(1);
				}
				app.Shutdown(signal);
			}) { Name = "Shutdown" }.Start();
		}

		public static void Main(string[] args)
		{
			foreach (var signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGQUIT })
			{
				Signals.Add(PosixSignalRegistration.Create(signal, Stop));
			}

			// before anything is written to the data folder (xg.config below): a second XG on it would
			// write its settings over those of the one that runs, then stop at the lock. App hands the
			// lock to its storage, which keeps it while XG runs
			XG.DB.InstanceLock instanceLock = null;
			XG.DB.StorageException lockFailure = null;
			try
			{
				instanceLock = XG.DB.Storage.Lock(Settings.Default.GetAppDataPath());
			}
			catch (XG.DB.StorageException ex)
			{
				// logged once the log is set up
				lockFailure = ex;
			}

			// a restore of System → Backup: its files in place before any of them is read, by the
			// XG that holds the lock only; then the settings. A restore that leaves the data folder
			// half done stops XG before anything reads or writes the settings or the store, or a
			// default xg.config, an empty store, would take its place
			var restored = Backups.RestoreAtStart(Settings.Default.GetAppDataPath(), instanceLock != null, aFatal =>
			{
				ConfigureLog();
				LogRestore(aFatal);
				LogManager.GetLogger(typeof(Programm)).Fatal("Main() a restore could not put every file in place: XG stops before it reads or writes anything; restart XG and it sorts the *.restoring files out itself (do not rename them by hand), see the lines above");
				WaitAndExit();
			}, () => PrepareSettings(lockFailure == null));

			ConfigureLog();

			// the files of System → Log Files beside log4net's own appenders, without the secrets
			LogSecrets.Set("nickserv", new[] { Settings.Default.IrcPasswort });
			Settings.Default.PropertyChanged += (sender, e) =>
			{
				if (e.PropertyName == "IrcPasswort")
				{
					LogSecrets.Set("nickserv", new[] { Settings.Default.IrcPasswort });
				}
			};
			string levelError;
			string level = FileLogging.LevelFrom(Environment.GetEnvironmentVariable(FileLogging.LevelVariable), Settings.Default.LogLevel, out levelError);
			try
			{
				FileLogging.Start(Settings.Default.GetAppDataPath() + "logs", level, Settings.Default.LogSizeLimit, Settings.Default.LogRotate);
			}
			catch (Exception ex)
			{
				LogManager.GetLogger(typeof(Programm)).Error("Main() can not write the log files", ex);
			}
			if (levelError == null && Environment.GetEnvironmentVariable(FileLogging.LevelVariable) != null)
			{
				FileLogging.EnvironmentLevel = level;
			}
			if (levelError != null)
			{
				LogManager.GetLogger(typeof(Programm)).Error("Main() " + levelError);
			}

			// after the log files are open: what the restore did belongs in System › Log Files too
			LogRestore(restored);
			if (_passwordMigrated)
			{
				LogManager.GetLogger(typeof(Programm)).Info("Main() the web password of xg.config was in plain text: it is a salted hash now");
			}

			// every TLS connection checks its certificate as this says, with or without the web server
			CertificateValidation.Load(Settings.Default.CertificateValidation);

			// Don't allow running as root on Linux or Mac
			if ((OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) && geteuid() == 0)
			{
				LogManager.GetLogger(typeof(Programm)).Fatal("Sorry, you can't run XG with these permissions. Safety first!");
				Environment.Exit(-1);
			}

			if (lockFailure != null)
			{
				LogManager.GetLogger(typeof(Programm)).Fatal("Main() " + lockFailure.Message, lockFailure.InnerException);
				WaitAndExit();
			}
			try
			{
				app = new App(instanceLock);
			}
			catch (XG.DB.StorageException)
			{
				// logged as FATAL; the storage let the lock go
				WaitAndExit();
			}

			app.AddPlugin(new Plugin.Irc.Plugin());
			if (Settings.Default.UseWebserver)
			{
				app.AddPlugin(new Plugin.Webserver.Plugin
				{
					StatsSamples = app.StatsSamples,
					FirstStatsSample = app.FirstStatsSample,
					Backups = app.Backups,
					// after a restore: a clean stop; the container's restart policy starts XG again
					Restart = aReason => new Thread(() =>
					{
						// the answer of the request first
						Thread.Sleep(1000);
						app.Shutdown(aReason);
					}) { Name = "Restart" }.Start()
				});
			}

			app.OnShutdownComplete += delegate { Environment.Exit(0); };
			app.Start(typeof(App).ToString());
		}

		/// <summary>
		/// The folders of the settings made and, when aSave (XG holds the lock), xg.config written.
		/// </summary>
		static void PrepareSettings(bool aSave)
		{
			if (string.IsNullOrWhiteSpace(Settings.Default.TempPath))
			{
				Settings.Default.TempPath = Settings.Default.GetAppDataPath() + "tmp";
			}
			if (!Settings.Default.TempPath.EndsWith("" + Path.DirectorySeparatorChar, StringComparison.CurrentCulture))
			{
				Settings.Default.TempPath += Path.DirectorySeparatorChar;
			}
			new DirectoryInfo(Settings.Default.TempPath).Create();

			if (string.IsNullOrWhiteSpace(Settings.Default.ReadyPath))
			{
				Settings.Default.ReadyPath = Settings.Default.GetAppDataPath() + "dl";
			}
			if (!Settings.Default.ReadyPath.EndsWith("" + Path.DirectorySeparatorChar, StringComparison.CurrentCulture))
			{
				Settings.Default.ReadyPath += Path.DirectorySeparatorChar;
			}
			new DirectoryInfo(Settings.Default.ReadyPath).Create();

			if (aSave)
			{
				// a web password in plain text (an XG before the hash, a restored old backup) is written
				// as its hash, with or without the web server; logged once the log is set up
				bool migrated = Plugin.Webserver.Security.WebCredentials.MigratePlainText(Settings.Default);
				try
				{
					Settings.Default.Save();
					_passwordMigrated = migrated;
				}
				catch (Exception ex)
				{
					// as before: XG starts with the settings it has; the log is not set up yet
					Console.Error.WriteLine("Can not write the settings: " + ex.Message);
				}
			}
		}

		/// <summary>
		/// log4net.xml in the data folder, else XG's own console; reads no setting.
		/// </summary>
		static void ConfigureLog()
		{
			if (File.Exists(Settings.Default.GetAppDataPath() + "log4net.xml"))
			{
				// load settings from file
				XmlConfigurator.Configure(new FileInfo(Settings.Default.GetAppDataPath() + "log4net.xml"));
			}
			else
			{
				// build our own, who logs only fatals to console
				Logger root = ((Hierarchy)LogManager.GetRepository()).Root;

				var lAppender = new ConsoleAppender
				{
					Name = "Console",
					Layout = new PatternLayout("%date{dd-MM-yyyy HH:mm:ss,fff} %5level [%2thread] %line:%logger.%message%n"),
#if DEBUG
					Threshold = Level.Info
#else
					Threshold = Level.Fatal
#endif
				};
				lAppender.ActivateOptions();

				root.AddAppender(lAppender);
				// the log files from Info on: Debug only when the Log Level asks for it
				root.Level = Level.Info;
				root.Repository.Configured = true;
			}
		}

		static void LogRestore(RestoreResult aRestored)
		{
			foreach (string line in aRestored.Lines)
			{
				LogManager.GetLogger(typeof(Programm)).Warn("Main() " + line);
			}
		}

		/// <summary>
		/// After a FATAL about its data: XG must not run without it, nor start empty over it. Docker
		/// starts it again at once (restart: unless-stopped), so a cause that lasts would be a loop that
		/// logs and exits every few seconds: wait first. A stop (SIGTERM) still ends it at once, through
		/// Stop (app is null).
		/// </summary>
		static void WaitAndExit()
		{
			LogManager.GetLogger(typeof(Programm)).Fatal("XG waits 5 minutes before it exits, so that a restart does not loop; a stop ends the wait");
			System.Threading.Thread.Sleep(TimeSpan.FromMinutes(5));
			Environment.Exit(1);
		}
	}
}
