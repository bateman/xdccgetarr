//
//  PacketHandler.cs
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
using System.Globalization;
using System.Linq;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Newznab;
using XG.Plugin.Webserver.Compat.Sabnzbd;
using XG.Plugin.Webserver.Http;
using PacketIndex = XG.Plugin.Webserver.Search.Packets;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The packets, the files being downloaded, the history of the *Arr jobs and the releases.
	/// </summary>
	public class PacketHandler : V1Handler
	{
		static readonly string[] SortKeys = { "name", "id", "size", "lastUpdated", "lastMentioned" };

		public PacketHandler(WebState aState) : base(aState) {}

		#region PACKETS

		public HttpResponseData ListPackets(HttpRequestData aRequest)
		{
			int page, pageSize;
			string error = Paging.Parse(Param(aRequest, "page"), Param(aRequest, "pageSize"), out page, out pageSize);
			if (error != null)
			{
				return Error(HttpStatus.BadRequest, error);
			}
			string sortKey = Param(aRequest, "sortKey") ?? "name";
			if (!SortKeys.Contains(sortKey))
			{
				return Error(HttpStatus.BadRequest, "sortKey must be one of " + string.Join(", ", SortKeys));
			}
			string sortDirection = Param(aRequest, "sortDirection") ?? Paging.Ascending;
			if (sortDirection != Paging.Ascending && sortDirection != Paging.Descending)
			{
				return Error(HttpStatus.BadRequest, "sortDirection must be ascending or descending");
			}
			bool descending = sortDirection == Paging.Descending;
			bool offline;
			if (!ParseBool(Param(aRequest, "offline"), false, out offline))
			{
				return Error(HttpStatus.BadRequest, "offline must be true or false");
			}
			Int64 size = 0;
			string sizeText = Param(aRequest, "size");
			if (!string.IsNullOrWhiteSpace(sizeText) && (!Int64.TryParse(sizeText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out size) || size < 0))
			{
				return Error(HttpStatus.BadRequest, "size must be a whole number from 0");
			}

			string botGuid = Param(aRequest, "bot");
			if (!string.IsNullOrWhiteSpace(botGuid))
			{
				HttpResponseData notFound;
				var bot = Find(botGuid, FindBot, out notFound);
				if (bot == null)
				{
					return notFound;
				}
				return Ok(Paging.Create(SortPackets(bot.Packets, sortKey, descending), page, pageSize, sortKey, sortDirection).Select(Map.Packet));
			}

			if (HasControl(Param(aRequest, "term")))
			{
				return Error(HttpStatus.BadRequest, "term must not contain control characters");
			}
			// the search of the old web interface; its sort fields are the PascalCase ones
			string field = char.ToUpperInvariant(sortKey[0]) + sortKey.Substring(1);
			var results = PacketIndex.GetResults(new XG.Model.Domain.Search { Name = Param(aRequest, "term") ?? "", Size = size }, offline, (page - 1) * pageSize, pageSize, field, descending);
			var records = (from packets in results.Packets.Values from packet in packets where packet != null select Map.Packet(packet)).ToList();
			return Ok(new PagedResult<PacketResource>
			{
				Page = page,
				PageSize = pageSize,
				SortKey = sortKey,
				SortDirection = sortDirection,
				TotalRecords = results.Total,
				Records = records
			});
		}

		static IEnumerable<Packet> SortPackets(IEnumerable<Packet> aPackets, string aSortKey, bool aDescending)
		{
			switch (aSortKey)
			{
				case "id":
					return aDescending ? aPackets.OrderByDescending(p => p.Id) : aPackets.OrderBy(p => p.Id);
				case "size":
					return aDescending ? aPackets.OrderByDescending(NewznabHandler.PacketSize) : aPackets.OrderBy(NewznabHandler.PacketSize);
				case "lastUpdated":
					return aDescending ? aPackets.OrderByDescending(p => p.LastUpdated) : aPackets.OrderBy(p => p.LastUpdated);
				case "lastMentioned":
					return aDescending ? aPackets.OrderByDescending(p => p.LastMentioned) : aPackets.OrderBy(p => p.LastMentioned);
				default:
					return aDescending
						? aPackets.OrderByDescending(NewznabHandler.PacketTitle, StringComparer.OrdinalIgnoreCase)
						: aPackets.OrderBy(NewznabHandler.PacketTitle, StringComparer.OrdinalIgnoreCase);
			}
		}

		public HttpResponseData UpdatePacket(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var packet = Find(aRequest.RouteValue("guid"), PacketIndex.GetPacket, out error);
			if (packet == null)
			{
				return error;
			}
			bool? enabled;
			if (!ReadEnabled(aRequest, out enabled, out error))
			{
				return error;
			}
			if (!enabled.Value)
			{
				StoppedByUser(packet);
			}
			// like the packet hub: the IRC plugin requests or cancels the download
			packet.Enabled = enabled.Value;
			return Ok(Map.Packet(packet));
		}

		#endregion

		#region FILES AND HISTORY

		public HttpResponseData ListFiles(HttpRequestData aRequest)
		{
			var jobs = ActiveJobs();
			return Ok(State.Files.All.OrderBy(f => f.Name).Select(f => Map.File(f, jobs)).ToList());
		}

		public HttpResponseData DeleteFile(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var file = Find(aRequest.RouteValue("guid"), g => State.Files.WithGuid(g) as File, out error);
			if (file == null)
			{
				return error;
			}
			// like the file hub: a running download is cancelled, a part is removed
			if (file.Packet != null)
			{
				StoppedByUser(file.Packet);
				file.Packet.Enabled = false;
				file.Packet.Commit();
			}
			else
			{
				State.Files.Remove(file);
			}
			return NoContent();
		}

		void StoppedByUser(Packet aPacket)
		{
			var tracker = State.CompatJobTracker;
			if (tracker != null)
			{
				tracker.StoppedByUser(aPacket.Guid);
			}
		}

		List<CompatJob> ActiveJobs()
		{
			var tracker = State.CompatJobTracker;
			return tracker != null ? tracker.Active() : new List<CompatJob>();
		}

		public HttpResponseData ListHistory(HttpRequestData aRequest)
		{
			int page, pageSize;
			string error = Paging.Parse(Param(aRequest, "page"), Param(aRequest, "pageSize"), out page, out pageSize);
			if (error != null)
			{
				return Error(HttpStatus.BadRequest, error);
			}
			string sortKey, sortDirection = null, filter = null;
			error = Paging.ParseChoice("sortKey", Param(aRequest, "sortKey"), "completed", Lists.HistorySortKeys, out sortKey)
				?? Paging.ParseChoice("sortDirection", Param(aRequest, "sortDirection"), Paging.Descending, Lists.SortDirections, out sortDirection)
				?? Paging.ParseChoice("filter", Param(aRequest, "filter"), Lists.All, Lists.HistoryFilters, out filter);
			if (error != null)
			{
				return Error(HttpStatus.BadRequest, error);
			}
			int total = 0;
			var history = State.History;
			var downloads = history != null ? history.Page(filter, sortKey, sortDirection == Paging.Descending, page, pageSize, out total) : new List<global::XG.DB.DownloadRecord>();
			return Ok(new PagedResult<HistoryResource>
			{
				Page = page,
				PageSize = pageSize,
				SortKey = sortKey,
				SortDirection = sortDirection,
				TotalRecords = total,
				Records = downloads.Select(Map.History).ToList()
			});
		}

		/// <summary>the history of XG only: the jobs the *Arr apps still see stay</summary>
		public HttpResponseData ClearHistory(HttpRequestData aRequest)
		{
			int removed = State.History != null ? State.History.Clear() : 0;
			Log.Info("ClearHistory() removed " + removed + " downloads");
			return NoContent();
		}

		#endregion

		#region RELEASES

		/// <summary>
		/// The search of the Newznab api, with the same asks to the bots and xdcc.eu.
		/// </summary>
		public HttpResponseData SearchReleases(HttpRequestData aRequest)
		{
			if (HasControl(Param(aRequest, "term")))
			{
				return Error(HttpStatus.BadRequest, "term must not contain control characters");
			}
			string season = Param(aRequest, "season");
			string episode = Param(aRequest, "ep");
			if (string.IsNullOrWhiteSpace(season) && !string.IsNullOrWhiteSpace(episode))
			{
				return Error(HttpStatus.BadRequest, "ep needs season");
			}
			var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
			{
				{ "t", string.IsNullOrWhiteSpace(season) ? "search" : "tvsearch" },
				{ "q", Param(aRequest, "term") ?? "" },
				{ "season", season },
				{ "ep", episode }
			};
			NewznabRequest request;
			try
			{
				request = NewznabRequest.Parse(parameters);
			}
			catch (NewznabException ex)
			{
				return Error(HttpStatus.BadRequest, ex.Message);
			}

			var result = NewznabHandler.FindPackets(request);
			var now = DateTime.UtcNow;
			var releases = (from packet in result.Packets
			                where packet != null && !string.IsNullOrWhiteSpace(NewznabHandler.PacketTitle(packet))
			                select Map.Release(packet, now)).ToList();
			Log.Info("SearchReleases() '" + (Param(aRequest, "term") ?? "") + "' returned " + releases.Count + " of " + result.Total);
			return Ok(releases);
		}

		public HttpResponseData DownloadRelease(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var guid = new BodyReader(body, errors).ReadGuid("guid");
			if (errors.Count == 0 && guid == null)
			{
				errors.Add("guid is required");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var packet = PacketIndex.GetPacket(guid.Value);
			if (packet == null)
			{
				return Error(HttpStatus.NotFound, "Unknown packet");
			}
			packet.Enabled = true;
			return Ok(Map.Packet(packet));
		}

		#endregion
	}
}
