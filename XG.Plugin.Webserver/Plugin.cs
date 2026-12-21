// 
//  Plugin.cs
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
using System.Linq;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.Extensions;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat;
using XG.Plugin.Webserver.Compat.Sabnzbd;

namespace XG.Plugin.Webserver
{
	public class Plugin : APlugin
	{
		#region VARIABLES

		Kestrel.KestrelHost _server;
		V1.MessageForwarder _messageForwarder;
		CompatJobTracker _compatJobTracker;

		static readonly log4net.ILog Log = log4net.LogManager.GetLogger(typeof(Plugin));

		/// <summary>
		/// The samples of the Stats page from, to (App.StatsSamples).
		/// </summary>
		public Func<DateTime, DateTime, IList<global::XG.DB.Snapshot>> StatsSamples { get; set; }

		/// <summary>System → Backup (App.Backups)</summary>
		public Backups Backups { get; set; }

		/// <summary>stops XG cleanly with the reason, for the container to start it again (a restore)</summary>
		public Action<string> Restart { get; set; }
		/// <summary>
		/// The time of the oldest sample (App.FirstStatsSample).
		/// </summary>
		public Func<DateTime?> FirstStatsSample { get; set; }

		#endregion

		#region AWorker

		protected override void StartRun()
		{
			Search.Packets.Servers = Servers;
			Search.Packets.Initialize();
			// indexing every packet leaves a heap of garbage, and the collector keeps the memory it
			// grew to: collect it now and give it back, before XG runs for weeks
			GC.Collect(2, GCCollectionMode.Aggressive, true, true);

			StartCompat();

			AddRepeatingJob(typeof(Job.SearchUpdater), "SearchUpdater", "WebserverPlugin", Settings.Default.TakeSnapshotTimeInMinutes * 60,
				new JobItem("Searches", Searches));
			Scheduler.ListAsTask("SearchUpdater", "WebserverPlugin", "UpdateSearchIndex", "Update Search Index", true);
			WebState.Current.Scheduler = Scheduler;

			string salt = V1.Auth.NewSalt();
			string passwortHash = V1.Auth.HashPassword(salt, Settings.Default.Password);

			WebState.Current.Servers = Servers;
			WebState.Current.Files = Files;
			WebState.Current.Searches = Searches;
			WebState.Current.ApiKeys = ApiKeys;
			// the API keys never reach the log files
			var keys = ApiKeys;
			Action setKeys = () => LogSecrets.Set("apikeys", keys.All.SelectMany(k => new[] { k.Guid.ToString(), k.Guid.ToString("N") }).ToList());
			setKeys();
			keys.OnAdded += (sender, e) => setKeys();
			keys.OnRemoved += (sender, e) => setKeys();
			WebState.Current.Salt = salt;
			WebState.Current.PasswortHash = passwortHash;
			WebState.Current.Notifications = Notifications;
			WebState.Current.StartTime = DateTime.UtcNow;
			WebState.Current.StatsSamples = StatsSamples;
			WebState.Current.Backups = Backups;
			WebState.Current.Restart = Restart;
			WebState.Current.FirstStatsSample = FirstStatsSample;

			// XG__AUTH__* and XG__SERVER__* of the environment over xg.config, as Sonarr's SONARR__AUTH__*
			WebState.Current.SecurityEnvironment = Security.SecurityEnvironment.Read();

			// the security settings of XG 4.0 and before become Sonarr's, once
			try
			{
				if (Security.SecuritySettings.Migrate(Settings.Default, WebState.Current.SecurityEnvironment.AllowedHosts))
				{
					Settings.Default.SaveOrUndo();
				}
			}
			catch (Exception ex)
			{
				// undone: DisabledForTrustedNetworks is unknown now and stands for Enabled, which fails closed
				Log.Error("StartRun() can not save the security settings of Sonarr's model; they are migrated again at the next start", ex);
			}

			WebState.Current.Security = Security.SecuritySettings.PolicyFrom(Settings.Default, WebState.Current.SecurityEnvironment);
			_server = new Kestrel.KestrelHost(HostOptions.From(Settings.Default), WebState.Current);
			_server.Start();

			_messageForwarder = new V1.MessageForwarder();
			_messageForwarder.Hub = _server.Messages;
			_messageForwarder.Servers = Servers;
			_messageForwarder.Files = Files;
			_messageForwarder.Searches = Searches;
			_messageForwarder.Notifications = Notifications;
			_messageForwarder.ApiKeys = ApiKeys;
			_messageForwarder.Start(typeof(V1.MessageForwarder).ToString());
		}

		protected override void StopRun()
		{
			// StartRun runs on its own thread: XG can stop before it started the web server
			if (_messageForwarder != null)
			{
				_messageForwarder.Stop();
			}
			if (_server != null)
			{
				_server.Dispose();
			}
			StopCompat();
		}

		#endregion

		#region COMPATIBILITY APIS

		void StartCompat()
		{
			CompatApiKeys.ApiKeys = ApiKeys;

			_compatJobTracker = new CompatJobTracker(
				new CompatJobStore(Settings.Default.GetAppDataPath() + "arr-jobs.json"),
				Search.Packets.GetPacket,
				() => Settings.Default.ReadyPath);

			// XG_COMPAT_SILENT_BOT_SECONDS changes how long a silent bot is waited for
			int seconds;
			if (int.TryParse(Environment.GetEnvironmentVariable("XG_COMPAT_SILENT_BOT_SECONDS"), out seconds) && seconds > 0)
			{
				_compatJobTracker.SilentBotTimeout = TimeSpan.FromSeconds(seconds);
			}

			// XG_CATEGORY_FOLDERS: "all" or a list of categories whose downloads get their own folder
			_compatJobTracker.ConfigureCategoryFolders(Environment.GetEnvironmentVariable("XG_CATEGORY_FOLDERS"));
			FileActions.ReadyFolderResolver = _compatJobTracker.ReadyFolder;
			WebState.Current.CompatJobTracker = _compatJobTracker;

			FileActions.OnFileFinishing += FileFinishing;
			FileActions.OnFileFinished += FileFinished;
			_compatJobTracker.Start();

			var interval = TimeSpan.FromSeconds(Math.Max(5, Math.Min(60, _compatJobTracker.SilentBotTimeout.TotalSeconds / 4)));
			AddRepeatingJob(typeof(Job.SilentBotCheck), "SilentBots", "WebserverPlugin", interval, interval,
				new JobItem("Tracker", _compatJobTracker));
			Scheduler.ListAsTask("SilentBots", "WebserverPlugin", "CheckSilentBots", "Check Silent Bots", true);

			WebState.Current.Sabnzbd = new SabnzbdHandler(_compatJobTracker, CompatApiKeys.IsValid, () => Settings.Default.ReadyPath);
		}

		void StopCompat()
		{
			WebState.Current.Sabnzbd = null;
			WebState.Current.CompatJobTracker = null;
			// the silent bots' job goes with the plugin's other jobs (AWorker.Stop)
			FileActions.OnFileFinishing -= FileFinishing;
			FileActions.OnFileFinished -= FileFinished;
			FileActions.ReadyFolderResolver = null;
		}

		void FileFinishing(object aSender, EventArgs<File, Packet[]> aEventArgs)
		{
			_compatJobTracker.FileFinishing(aEventArgs.Value1, aEventArgs.Value2);
		}

		void FileFinished(object aSender, EventArgs<File, Packet[], string, bool> aEventArgs)
		{
			_compatJobTracker.FileFinished(aEventArgs.Value1, aEventArgs.Value2, aEventArgs.Value3, aEventArgs.Value4);
		}

		protected override void ObjectEnabledChanged(object aSender, EventArgs<AObject> aEventArgs)
		{
			var packet = aEventArgs.Value1 as Packet;
			if (packet != null && _compatJobTracker != null)
			{
				_compatJobTracker.PacketEnabledChanged(packet);
			}
		}

		protected override void ObjectRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			if (_compatJobTracker == null)
			{
				return;
			}
			// removing a bot, channel or server removes its packets without separate events
			foreach (var packet in PacketsOf(aEventArgs.Value2))
			{
				_compatJobTracker.PacketRemoved(packet);
			}
		}

		static IEnumerable<Packet> PacketsOf(AObject aObject)
		{
			var packet = aObject as Packet;
			if (packet != null)
			{
				return new[] { packet };
			}
			var objects = aObject as AObjects;
			if (objects != null)
			{
				return objects.Children.SelectMany(PacketsOf).ToArray();
			}
			return new Packet[0];
		}

		#endregion
	}
}
