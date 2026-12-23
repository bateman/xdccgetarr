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
		System.Threading.Timer _healthTimer;
		Connect.ConnectService _connect;

		static readonly log4net.ILog Log = log4net.LogManager.GetLogger(typeof(Plugin));

		/// <summary>
		/// The samples of the Stats page from, to (App.StatsSamples).
		/// </summary>
		public Func<DateTime, DateTime, IList<global::XG.DB.Snapshot>> StatsSamples { get; set; }

		/// <summary>System → Backup (App.Backups)</summary>
		public Backups Backups { get; set; }

		/// <summary>Activity › History (App.History)</summary>
		public DownloadHistory History { get; set; }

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
			WebState.Current.Notifications = Notifications;
			WebState.Current.StartTime = DateTime.UtcNow;
			WebState.Current.StatsSamples = StatsSamples;
			WebState.Current.Backups = Backups;
			WebState.Current.History = History;
			WebState.Current.Restart = Restart;
			WebState.Current.FirstStatsSample = FirstStatsSample;

			// XG__AUTH__* and XG__SERVER__* of the environment over xg.config, as Sonarr's SONARR__AUTH__*
			WebState.Current.SecurityEnvironment = Security.SecurityEnvironment.Read();

			// the key the login cookies are signed with, kept over restarts; the start (Programm) already
			// hashed a password of xg.config in plain text and saved it
			string problem;
			byte[] sessionKey = Security.SessionKeyFile.Load(Settings.Default.GetAppDataPath(), out problem);
			if (problem != null)
			{
				Log.Warn("StartRun() " + problem);
			}
			WebState.Current.Credentials = Security.WebCredentials.FromSettings(Settings.Default, WebState.Current.SecurityEnvironment.Username, sessionKey, out problem);
			if (problem != null)
			{
				Log.Error("StartRun() " + problem);
			}

			// Sonarr's SONARR__AUTH__RESETTOKEN, read once: never in the log files
			string resetToken = Environment.GetEnvironmentVariable(Security.PasswordReset.TokenVariable);
			if (!string.IsNullOrEmpty(resetToken))
			{
				LogSecrets.Set("resettoken", new[] { resetToken });
			}
			WebState.Current.Reset = new Security.PasswordReset(resetToken, () => WebState.Current.Clock());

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
			StartConnect();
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
			StopConnect();
		}

		#endregion

		#region CONNECT

		// Settings › Connect: what happened, to Discord or a webhook
		void StartConnect()
		{
			_connect = new Connect.ConnectService(() => Connect.ConnectContext.From(Settings.Default));
			_connect.SetConnections(Connect.Connection.Parse(Settings.Default.Connections));
			WebState.Current.Connect = _connect;
			Notifications.OnAdded += NotificationAdded;
			FileActions.OnFileFinished += FileFinishedForConnect;
			if (_compatJobTracker != null)
			{
				_compatJobTracker.OnJobFailed += JobFailed;
			}
			_healthTimer = new System.Threading.Timer(CheckHealth, null, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1));
		}

		void StopConnect()
		{
			var connect = _connect;
			if (connect == null)
			{
				return;
			}
			// first no one finds it any more (ObjectEnabledChanged and the others read _connect), then it stops
			_connect = null;
			WebState.Current.Connect = null;
			_healthTimer.Dispose();
			Notifications.OnAdded -= NotificationAdded;
			FileActions.OnFileFinished -= FileFinishedForConnect;
			if (_compatJobTracker != null)
			{
				_compatJobTracker.OnJobFailed -= JobFailed;
			}
			connect.Dispose();
		}

		static Connect.ConnectEvent EventOf(Connect.ConnectEventType aType, Packet aPacket)
		{
			var bot = aPacket.Parent;
			var channel = bot != null ? bot.Parent : null;
			var server = channel != null ? channel.Parent : null;
			return new Connect.ConnectEvent
			{
				Type = aType,
				Title = string.IsNullOrEmpty(aPacket.RealName) ? aPacket.Name : aPacket.RealName,
				Size = aPacket.RealSize > 0 ? aPacket.RealSize : aPacket.Size,
				Bot = bot != null ? bot.Name : null,
				Channel = channel != null ? channel.Name : null,
				Network = server != null ? server.Name : null,
				PacketGuid = aPacket.Guid
			};
		}

		// a packet failed for good: the bot refused it three times, sent wrong data, or the file could not be finished
		void NotificationAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			var connect = _connect;
			var ev = connect != null ? FailureOf(aEventArgs.Value2 as Notification) : null;
			if (ev != null)
			{
				// with the packet: its SABnzbd job's failure is the same and sent once (ConnectService.Publish)
				connect.Publish(ev);
			}
		}

		/// <summary>the On Failure message of an event of a packet that failed for good, null for others</summary>
		public static Connect.ConnectEvent FailureOf(Notification aNotification)
		{
			if (aNotification == null)
			{
				return null;
			}
			var notification = aNotification;
			string reason;
			switch (notification.Type)
			{
				case Notification.Types.BotConnectFailed:
					reason = "XG could not connect to the bot";
					break;
				case Notification.Types.BotSubmittedWrongData:
					reason = "The bot sent wrong data";
					break;
				case Notification.Types.PacketFileMismatch:
					reason = "The bot sent another file than the packet";
					break;
				case Notification.Types.PacketTooBig:
					reason = "The file does not fit on XG's disk";
					break;
				default:
					return null;
			}
			var packet = notification.Object1 as Packet;
			if (packet == null)
			{
				return null;
			}
			var ev = EventOf(Connect.ConnectEventType.Failure, packet);
			ev.Message = reason;
			return ev;
		}

		void FileFinishedForConnect(object aSender, EventArgs<File, Packet[], string, bool> aEventArgs)
		{
			var connect = _connect;
			if (connect == null)
			{
				return;
			}
			connect.Publish(FinishedEvent(aEventArgs.Value1, aEventArgs.Value2, aEventArgs.Value3, aEventArgs.Value4));
		}

		/// <summary>
		/// A finished file: Download, or Failure when it could not be moved, with the packet, so the
		/// SABnzbd job's failure of the same move is the same failure and sent once.
		/// </summary>
		public static Connect.ConnectEvent FinishedEvent(File aFile, Packet[] aPackets, string aPath, bool aMoved)
		{
			var type = aMoved ? Connect.ConnectEventType.Download : Connect.ConnectEventType.Failure;
			// the bot that sent it, not another one asked for the same file
			var sender = aFile.PacketGuid != Guid.Empty ? aFile.PacketGuid : aFile.PacketGuidOld;
			var packet = aPackets != null ? aPackets.FirstOrDefault(p => p.Guid == sender) ?? aPackets.FirstOrDefault() : null;
			var ev = packet != null ? EventOf(type, packet) : new Connect.ConnectEvent { Type = type };
			ev.Title = aMoved ? System.IO.Path.GetFileName(aPath) : aFile.Name;
			ev.Size = aFile.Size;
			if (aMoved)
			{
				ev.Path = aPath;
			}
			else
			{
				ev.Message = "XG could not move the finished file into its download folder";
			}
			return ev;
		}

		void JobFailed(CompatJob aJob, string aMessage)
		{
			var connect = _connect;
			if (connect == null)
			{
				return;
			}
			var packet = Search.Packets.GetPacket(aJob.PacketGuid);
			var ev = packet != null ? EventOf(Connect.ConnectEventType.Failure, packet)
				: new Connect.ConnectEvent { Type = Connect.ConnectEventType.Failure, Title = aJob.Title, PacketGuid = aJob.PacketGuid };
			ev.Message = aMessage;
			connect.Publish(ev);
		}

		void CheckHealth(object aState)
		{
			var connect = _connect;
			if (connect == null)
			{
				return;
			}
			try
			{
				var folders = new[]
				{
					new KeyValuePair<string, string>("Temporary Folder", Settings.Default.TempPath),
					new KeyValuePair<string, string>("Download Folder", Settings.Default.ReadyPath)
				};
				connect.Health(V1.Health.ForConnect(V1.Health.Check(Servers.All, ApiKeys.All, folders, WebState.Current.Security, WebState.Current.Reset.ConfiguredToken)));
			}
			catch (Exception ex)
			{
				Log.Error("CheckHealth()", ex);
			}
		}

		#endregion

		#region COMPATIBILITY APIS

		void StartCompat()
		{
			CompatApiKeys.ApiKeys = ApiKeys;

			_compatJobTracker = new CompatJobTracker(
				new CompatJobStore(Settings.Default.GetAppDataPath() + "arr-jobs.json"),
				Search.Packets.GetPacket,
				() => Settings.Default.ReadyPath) { PacketsLike = Search.Packets.GetLike };

			// XG_COMPAT_SILENT_BOT_SECONDS changes how long a silent bot is waited for
			int seconds;
			if (int.TryParse(Environment.GetEnvironmentVariable("XG_COMPAT_SILENT_BOT_SECONDS"), out seconds) && seconds > 0)
			{
				_compatJobTracker.SilentBotTimeout = TimeSpan.FromSeconds(seconds);
			}

			// Settings › Downloads, under XG_CATEGORY_FOLDERS ("all" or a list of categories), read once
			CategoryFolders.Environment = CategoryFolders.FromVariable(Environment.GetEnvironmentVariable(CategoryFolders.Variable));
			_compatJobTracker.Folders = CategoryFolders.Effective(Settings.Default);
			if (CategoryFolders.Environment == null)
			{
				CategoryFolders.LogFromSettings(_compatJobTracker.Folders);
			}
			// XG_JOB_FOLDER_CATEGORIES: the categories whose file goes into a folder of its own, music when not set
			_compatJobTracker.JobFolders = JobFolders.FromVariable(Environment.GetEnvironmentVariable(JobFolders.Variable));
			FileActions.ReadyFolderResolver = _compatJobTracker.ReadyFolder;
			FileActions.RestartsFile = _compatJobTracker.RestartsFile;
			WebState.Current.CompatJobTracker = _compatJobTracker;

			FileActions.OnFileFinishing += FileFinishing;
			FileActions.OnFileFinished += FileFinished;
			if (History != null)
			{
				_compatJobTracker.OnDownloadEnded += History.Add;
				_compatJobTracker.TellFinishedJobs = History.IsNew;
			}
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
			FileActions.RestartsFile = null;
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
			// a packet asked for: the download started (On Grab), once for a job that moves to another bot
			var connect = _connect;
			if (packet != null && packet.Enabled && connect != null && (_compatJobTracker == null || !_compatJobTracker.IsMoved(packet.Guid)))
			{
				connect.Publish(EventOf(Connect.ConnectEventType.Grab, packet));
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
