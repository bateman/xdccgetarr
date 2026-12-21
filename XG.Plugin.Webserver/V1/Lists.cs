//
//  Lists.cs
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
using System.Linq;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Sabnzbd;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The orders and filters of the history (GET /history) and of the events (GET /notifications).
	/// </summary>
	public static class Lists
	{
		public const string All = "all";

		public const string Info = "info";
		public const string Warning = "warning";
		public const string Error = "error";
		/// <summary>an event nobody needs to see, like a channel parted on purpose; only "all" lists it</summary>
		public const string Debug = "debug";

		public static readonly string[] SortDirections = { Paging.Ascending, Paging.Descending };
		public static readonly string[] HistorySortKeys = { "completed", "name", "size" };
		public static readonly string[] HistoryFilters = { All, "completed", "failed" };
		public static readonly string[] NotificationLevels = { All, Info, Warning, Error };

		/// <summary>
		/// The finished jobs of one state, or all, in the order asked for.
		/// </summary>
		public static IEnumerable<CompatJob> History(IEnumerable<CompatJob> aJobs, string aSortKey, bool aDescending, string aFilter)
		{
			var jobs = aJobs;
			switch (aFilter)
			{
				case "completed":
					jobs = jobs.Where(j => j.State == CompatJobState.Completed);
					break;
				case "failed":
					jobs = jobs.Where(j => j.State == CompatJobState.Failed);
					break;
			}
			switch (aSortKey)
			{
				case "name":
					return aDescending
						? jobs.OrderByDescending(j => j.Title, StringComparer.OrdinalIgnoreCase)
						: jobs.OrderBy(j => j.Title, StringComparer.OrdinalIgnoreCase);
				case "size":
					return aDescending ? jobs.OrderByDescending(j => j.Size) : jobs.OrderBy(j => j.Size);
				default:
					return aDescending ? jobs.OrderByDescending(j => j.Finished) : jobs.OrderBy(j => j.Finished);
			}
		}

		/// <summary>
		/// The events of one level, or all, by time.
		/// </summary>
		public static IEnumerable<Notification> Notifications(IEnumerable<Notification> aNotifications, bool aDescending, string aLevel)
		{
			var notifications = aLevel == null || aLevel == All ? aNotifications : aNotifications.Where(n => Level(n.Type) == aLevel);
			return aDescending ? notifications.OrderByDescending(n => n.Time) : notifications.OrderBy(n => n.Time);
		}

		/// <summary>
		/// How bad an event is, as the events page shows and filters it.
		/// </summary>
		public static string Level(Notification.Types aType)
		{
			switch (aType)
			{
				case Notification.Types.PacketCompleted:
				case Notification.Types.PacketRequested:
				case Notification.Types.FileCompleted:
				case Notification.Types.ServerConnected:
				case Notification.Types.ChannelJoined:
				case Notification.Types.BotConnected:
				case Notification.Types.DownloadsResumed:
					return Info;

				case Notification.Types.PacketIncomplete:
				case Notification.Types.PacketNameDifferent:
				case Notification.Types.PacketRemoved:
				case Notification.Types.DownloadsPaused:
					return Warning;

				case Notification.Types.PacketBroken:
				case Notification.Types.PacketFileMismatch:
				case Notification.Types.FileFinishFailed:
				case Notification.Types.ServerConnectFailed:
				case Notification.Types.ChannelJoinFailed:
				case Notification.Types.ChannelBanned:
				case Notification.Types.ChannelKicked:
				case Notification.Types.BotConnectFailed:
				case Notification.Types.BotSubmittedWrongData:
				case Notification.Types.PacketTooBig:
					return Error;

				default:
					return Debug;
			}
		}

		/// <summary>
		/// Removes every event (DELETE /notifications).
		/// </summary>
		/// <returns>how many there were</returns>
		public static int Clear(Notifications aNotifications)
		{
			if (aNotifications == null)
			{
				return 0;
			}
			int removed = 0;
			foreach (var notification in aNotifications.All.ToList())
			{
				if (aNotifications.Remove(notification))
				{
					removed++;
				}
			}
			return removed;
		}
	}
}
