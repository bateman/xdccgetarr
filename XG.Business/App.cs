// 
//  App.cs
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
using System.Linq;
using System.Reflection;
using XG.Config.Properties;
using XG.DB;
using XG.Model.Domain;
using XG.Plugin;
using log4net;
using XG.Business.Helper;
using XG.Extensions;

namespace XG.Business
{
	public class App : APlugin
	{
		#region VARIABLES

		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		readonly Storage _storage;

		readonly Plugins _plugins;

		public bool ShutdownInProgress { get; private set; }

		/// <summary>
		/// The samples of the Stats page from aFrom to aTo (Job.StatsSampler); none once XG has shut down.
		/// </summary>
		/// <summary>System → Backup</summary>
		public Backups Backups { get; private set; }

		/// <summary>Activity › History</summary>
		public DownloadHistory History { get; private set; }

		public IList<Snapshot> StatsSamples(DateTime aFrom, DateTime aTo)
		{
			var store = _storage.Store;
			return store != null ? store.Snapshots(aFrom, aTo) : new List<Snapshot>();
		}

		/// <summary>
		/// The time of the oldest sample of the Stats page; null without any.
		/// </summary>
		public DateTime? FirstStatsSample()
		{
			var store = _storage.Store;
			return store != null ? store.FirstSnapshotTime() : null;
		}

		#endregion

		#region EVENTS

		public virtual event EventHandler OnShutdownComplete = delegate {};

		protected void FireShutdownComplete(object aSender, EventArgs aEventArgs)
		{
			OnShutdownComplete(aSender, aEventArgs);
		}

		#endregion

		#region FUNCTIONS

		/// <param name="aLock">the lock on the data folder if the caller took it already (Storage.Lock()),
		/// kept until the shutdown; null takes it here</param>
		public App(InstanceLock aLock = null)
		{
			Scheduler = new Scheduler();

			// throws a StorageException (logged) if XG must stop
			_storage = Storage.Open(Settings.Default.GetAppDataPath(), Settings.Default.XgVersion, aLock);
			LoadObjects();
			Backups = new Backups(Settings.Default.GetAppDataPath(), () => Settings.Default.BackupFolder, Settings.Default.XgVersion,
				_storage.Store, () => Settings.Default.Save());

			History = new DownloadHistory(_storage.Store, () => Settings.Default.HistoryMaxAge);

			_forgetFileNotifications = KeepFileNotifications(Notifications);

			_plugins = new Plugins();

			Objects.CheckAndRemoveDuplicates(Servers);
			int duplicates = Objects.RemoveDuplicatePackets(Servers);
			if (duplicates > 0)
			{
				Log.Info("App() removed " + duplicates + " packets a bot offers in several channels");
			}
			ClearOldDownloads();
			TryToRecoverOpenFiles();
		}

		void TryToRecoverOpenFiles()
		{
			foreach (XG.Model.Domain.File file in Files.All)
			{
				var info = new FileInfo(Settings.Default.TempPath + file.TmpName);

				// lets check if the file is still on the harddisk
				if (!info.Exists)
				{
					Log.Warn("TryToRecoverOpenFiles() " + info.FullName + " is missing ");
					Files.Remove(file);
					continue;
				}
				if (!file.Enabled)
				{
					// check if the real file and the part is actual the same
					if (file.CurrentSize != info.Length)
					{
						Log.Warn("TryToRecoverOpenFiles() size mismatch of " + file + " - db:" + file.CurrentSize + " real:" + info.Length);
						file.CurrentSize = info.Length;
					}

					// uhh, this is bad - close it and hope it works again
					if (file.Connected)
					{
						file.Connected = false;
					}

					file.Commit();
					if (!file.Enabled && file.MissingSize == 0)
					{
						// at the first check, once the SABnzbd API names the category folders
						FileActions.FinishFileLater(file);
					}
				}
			}
		}

		void CreateJobs()
		{
			AddRepeatingJob(typeof(Job.BotWatchdog), "BotWatchdog", "Core", Settings.Default.BotOfflineCheckTime,
				new JobItem("Servers", Servers));
			Scheduler.ListAsTask("BotWatchdog", "Core", "RemoveOfflineBots", "Remove Offline Bots", true);

			// the Stats page's samples, kept in the store; not on demand: a sample stands for an Interval
			AddRepeatingJob(typeof(Job.StatsSampler), "StatsSampler", "Core", Job.StatsSampler.Interval, Job.StatsSampler.Interval,
				new JobItem("Store", _storage.Store), new JobItem("Servers", Servers));
			Scheduler.ListAsTask("StatsSampler", "Core", "StatsSample", "Stats Sample", false);

			// Minimum Free Space: every few seconds, so the downloads go on soon after there is space
			AddRepeatingJob(typeof(Job.FreeSpaceCheck), "FreeSpace", "Core", TimeSpan.Zero, FreeSpace.PollInterval);

			// System → Backup: the scheduled backups
			AddRepeatingJob(typeof(Job.BackupJob), "Backup", "Core", Job.BackupJob.FirstCheck, Job.BackupJob.CheckInterval,
				new JobItem("Backups", Backups));
			var backups = Backups;
			Scheduler.ListAsTask("Backup", "Core", "Backup", "Backup", true, new TaskSchedule
			{
				Interval = () => Job.BackupJob.Interval(Settings.Default.BackupInterval),
				DueUtc = () => Job.BackupJob.DueUtc(backups, Settings.Default.BackupInterval)
			});
		}

		void ClearOldDownloads()
		{
			List<string> files = Directory.GetFiles(Settings.Default.TempPath).ToList();

			foreach (XG.Model.Domain.File file in Files.All)
			{
				if (file.Enabled)
				{
					Files.Remove(file);
					Log.Info("Run() removing ready " + file);
				}
				else
				{
					string path = Settings.Default.TempPath + file.TmpName;
					files.Remove(path);
				}
			}

			foreach (string dir in files)
			{
				FileSystem.DeleteFile(dir);
			}
		}

		void LoadObjects()
		{
			Servers = _storage.Servers;
			Files = _storage.Files;
			Searches = _storage.Searches;
			ApiKeys = _storage.ApiKeys;

			FileActions.Files = Files;
			FileActions.Servers = Servers;

			Notifications = new Notifications();
		}

		public void Shutdown(object sender)
		{
			if (!ShutdownInProgress)
			{
				ShutdownInProgress = true;
				// a normal stop (SIGTERM, the nightly power-off) is no warning
				Log.Info("OnShutdown() triggered by " + sender);
				Stop();
				Log.Info("OnShutdown() done: plugins stopped, the store written and closed");
				FireShutdownComplete(sender, null);
			}
		}

		#endregion

		#region AWorker

		protected override void StartRun()
		{
			CreateJobs();
			_plugins.StartAll();

			Scheduler.Start();
		}

		protected override void StopRun()
		{
			Scheduler.Shutdown();
			_plugins.StopAll();
			// after the plugins: what they change while they stop (connections closed, downloads
			// stopped) goes into the store's last batch
			_storage.Dispose();

			_forgetFileNotifications();
		}

		Action _forgetFileNotifications;

		/// <summary>
		/// Keeps the events of FileActions (a file that could not be finished) with the others,
		/// until the returned action is called. Not NotificationAdded: that one is called for the
		/// events already kept, and does nothing here.
		/// </summary>
		public static Action KeepFileNotifications(Notifications aNotifications)
		{
			EventHandler<EventArgs<Notification>> handler = (aSender, aEventArgs) => aNotifications.Add(aEventArgs.Value1);
			FileActions.OnNotificationAdded += handler;
			return () => FileActions.OnNotificationAdded -= handler;
		}

		public void AddPlugin(APlugin aPlugin)
		{
			aPlugin.Servers = Servers;
			aPlugin.Files = Files;
			aPlugin.Searches = Searches;
			aPlugin.Notifications = Notifications;
			aPlugin.ApiKeys = ApiKeys;
			aPlugin.Scheduler = Scheduler;

			_plugins.Add(aPlugin);
		}

		#endregion
	}
}
