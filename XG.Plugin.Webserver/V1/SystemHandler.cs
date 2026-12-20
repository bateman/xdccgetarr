//
//  SystemHandler.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The System pages: status, health, disk space, stats, the networks and the events.
	/// </summary>
	public class SystemHandler : V1Handler
	{
		public SystemHandler(WebState aState) : base(aState) {}

		public HttpResponseData GetStatus(HttpRequestData aRequest)
		{
			var start = State.StartTime;
			return Ok(new StatusResource
			{
				Version = State.Settings.XgVersion,
				StartTime = start,
				UptimeSeconds = (Int64)Math.Max(0, (DateTime.UtcNow - start).TotalSeconds),
				Runtime = RuntimeName()
			});
		}

		public HttpResponseData GetHealth(HttpRequestData aRequest)
		{
			return Ok(Health.Check(State.Servers.All, State.ApiKeys.All, Folders()));
		}

		public HttpResponseData GetDiskSpace(HttpRequestData aRequest)
		{
			return Ok(Folders().Select(f => DiskSpace.Measure(f.Value, f.Key)).ToList());
		}

		public HttpResponseData GetStats(HttpRequestData aRequest)
		{
			DateTime from, to;
			string error = Stats.ParseRange(Param(aRequest, "from"), Param(aRequest, "to"), DateTime.UtcNow, out from, out to);
			if (error != null)
			{
				return Error(HttpStatus.BadRequest, error);
			}
			// none while XG_DB_IMPORT=dry-run keeps XG on db4o: no samples then
			var samples = State.StatsSamples;
			return Ok(Stats.Create(samples != null ? samples(from, to) : new List<global::XG.DB.Snapshot>(), from, to));
		}

		public HttpResponseData ListNetworks(HttpRequestData aRequest)
		{
			bool nickServPassword = !string.IsNullOrEmpty(State.Settings.IrcPasswort);
			return Ok(LoadedNetworks.All.Select(n => Map.Network(n, nickServPassword)).ToList());
		}

		public HttpResponseData ListNotifications(HttpRequestData aRequest)
		{
			int page, pageSize;
			string error = Paging.Parse(Param(aRequest, "page"), Param(aRequest, "pageSize"), out page, out pageSize);
			if (error != null)
			{
				return Error(HttpStatus.BadRequest, error);
			}
			string sortDirection, level = null;
			error = Paging.ParseChoice("sortDirection", Param(aRequest, "sortDirection"), Paging.Descending, Lists.SortDirections, out sortDirection)
				?? Paging.ParseChoice("level", Param(aRequest, "level"), Lists.All, Lists.NotificationLevels, out level);
			if (error != null)
			{
				return Error(HttpStatus.BadRequest, error);
			}
			var notifications = State.Notifications != null ? State.Notifications.All : new Notification[0];
			var sorted = Lists.Notifications(notifications, sortDirection == Paging.Descending, level);
			return Ok(Paging.Create(sorted, page, pageSize, "time", sortDirection).Select(Map.Notification));
		}

		public HttpResponseData ClearNotifications(HttpRequestData aRequest)
		{
			int removed = Lists.Clear(State.Notifications);
			Log.Info("ClearNotifications() removed " + removed + " events");
			return NoContent();
		}

		// the folders XG writes to, named as in the general settings: the parts of the downloads, the finished files
		KeyValuePair<string, string>[] Folders()
		{
			return new[]
			{
				new KeyValuePair<string, string>("Temporary Folder", State.Settings.TempPath),
				new KeyValuePair<string, string>("Download Folder", State.Settings.ReadyPath)
			};
		}

		static string RuntimeName()
		{
			try
			{
				var mono = Type.GetType("Mono.Runtime");
				var displayName = mono != null ? mono.GetMethod("GetDisplayName", BindingFlags.NonPublic | BindingFlags.Static) : null;
				if (displayName != null)
				{
					return "Mono " + displayName.Invoke(null, null);
				}
			}
			catch (Exception)
			{
				// only informative
			}
			return ".NET " + Environment.Version;
		}
	}
}
