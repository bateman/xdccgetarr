//
//  Resources.cs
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
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Newznab;
using XG.Plugin.Webserver.Compat.Sabnzbd;

namespace XG.Plugin.Webserver.V1
{
	// The resources of the web API v1, also sent by the messages hub. Names are camelCased by Json.Settings.

	public class ServerResource
	{
		public Guid Guid { get; set; }
		public string Name { get; set; }
		public int Port { get; set; }
		public bool Enabled { get; set; }
		public bool Connected { get; set; }
		/// <summary>null while there is no error</summary>
		public SocketErrorCode? ErrorCode { get; set; }
		public int ChannelCount { get; set; }
	}

	public class ChannelResource
	{
		public Guid Guid { get; set; }
		public Guid ServerGuid { get; set; }
		public string Name { get; set; }
		public bool Enabled { get; set; }
		public bool Connected { get; set; }
		public int UserCount { get; set; }
		public string Topic { get; set; }
		/// <summary>the IRC numeric of the last refusal (474 banned, ...), null while there is none</summary>
		public int? ErrorCode { get; set; }
		public int BotCount { get; set; }
		public bool AskForVersion { get; set; }
		/// <summary>what XG sends to the channel after it joined it, null for nothing</summary>
		public string MessageAfterConnect { get; set; }
	}

	public class BotResource
	{
		public Guid Guid { get; set; }
		public Guid ChannelGuid { get; set; }
		public string Name { get; set; }
		public bool Enabled { get; set; }
		public bool Connected { get; set; }
		public Bot.States State { get; set; }
		public int QueuePosition { get; set; }
		public int QueueTime { get; set; }
		/// <summary>bytes per second of the downloads from the bot</summary>
		public Int64 Speed { get; set; }
		public int PacketCount { get; set; }
		public string LastMessage { get; set; }
		public DateTime? LastMessageTime { get; set; }
		public DateTime? LastContact { get; set; }
		public Int64 InfoSpeedMax { get; set; }
		public Int64 InfoSpeedCurrent { get; set; }
		public int InfoSlotTotal { get; set; }
		public int InfoSlotCurrent { get; set; }
		public int InfoQueueTotal { get; set; }
		public int InfoQueueCurrent { get; set; }
		public bool HasNetworkProblems { get; set; }
		public bool OffersPassiveDccOnly { get; set; }
	}

	public class PacketResource
	{
		public Guid Guid { get; set; }
		public Guid BotGuid { get; set; }
		public string BotName { get; set; }
		public string ChannelName { get; set; }
		public string ServerName { get; set; }
		public int Id { get; set; }
		public string Name { get; set; }
		public Int64 Size { get; set; }
		public bool Enabled { get; set; }
		public bool Connected { get; set; }
		public DateTime? LastUpdated { get; set; }
		public DateTime? LastMentioned { get; set; }
		public bool Downloading { get; set; }
		/// <summary>percent, 0 to 100; 0 without a download</summary>
		public double Progress { get; set; }
	}

	public class ArrJobResource
	{
		public string NzoId { get; set; }
		public string Category { get; set; }
		public string Client { get; set; }
	}

	public class FileResource
	{
		public Guid Guid { get; set; }
		public string Name { get; set; }
		public Int64 Size { get; set; }
		public Int64 CurrentSize { get; set; }
		public Int64 Speed { get; set; }
		public Int64 TimeMissing { get; set; }
		public Guid? PacketGuid { get; set; }
		public string BotName { get; set; }
		/// <summary>downloading, or incomplete: a part kept for a resume</summary>
		public string State { get; set; }
		public ArrJobResource ArrJob { get; set; }
	}

	public class HistoryResource
	{
		public Int64 Id { get; set; }
		public string NzoId { get; set; }
		public string Name { get; set; }
		public string Category { get; set; }
		/// <summary>started in XG's own pages: no application, no nzoId</summary>
		public bool Manual { get; set; }
		public string Client { get; set; }
		public string Bot { get; set; }
		public string Network { get; set; }
		public CompatJobState Status { get; set; }
		public Int64 Size { get; set; }
		public DateTime? Added { get; set; }
		public DateTime? Completed { get; set; }
		/// <summary>seconds from Added to Completed</summary>
		public Int64? Duration { get; set; }
		public string FailMessage { get; set; }
		public string Storage { get; set; }
	}

	public class SearchResource
	{
		public Guid Guid { get; set; }
		public string Name { get; set; }
		public Int64 Size { get; set; }
	}

	public class ApiKeyResource
	{
		/// <summary>
		/// Names the key in URLs. Not the key: a URL ends up in the access log of a proxy.
		/// </summary>
		public string Id { get; set; }
		public string Name { get; set; }
		public string Key { get; set; }
		public bool Enabled { get; set; }
		public int SuccessCount { get; set; }
		public int ErrorCount { get; set; }
	}

	public class NotificationResource
	{
		public Guid Guid { get; set; }
		public Notification.Types Type { get; set; }
		/// <summary>info, warning, error or debug (Lists.Level)</summary>
		public string Level { get; set; }
		public DateTime? Time { get; set; }
		public string ObjectName1 { get; set; }
		public string ParentName1 { get; set; }
		public string ObjectName2 { get; set; }
		public string ParentName2 { get; set; }
		/// <summary>why it failed, as logged, with the secrets masked as in the log; null when the event says it all</summary>
		public string Reason { get; set; }
	}

	public class NetworkResource
	{
		public string Id { get; set; }
		public string File { get; set; }
		public string Name { get; set; }
		public string Host { get; set; }
		public int Port { get; set; }
		public bool Tls { get; set; }
		public List<string> Channels { get; set; }
		public bool XdccEu { get; set; }
		public bool Search { get; set; }
		public List<string> Showcases { get; set; }
		public bool HasNickServPassword { get; set; }
	}

	public class ReleaseResource
	{
		public Guid Guid { get; set; }
		public string Title { get; set; }
		public Int64 Size { get; set; }
		public string BotName { get; set; }
		public string ChannelName { get; set; }
		public string ServerName { get; set; }
		public int PacketId { get; set; }
		/// <summary>seconds since the bot started to offer the file, null if XG does not know</summary>
		public Int64? Age { get; set; }
	}

	public class StatusResource
	{
		public string Version { get; set; }
		public DateTime? StartTime { get; set; }
		public Int64 UptimeSeconds { get; set; }
		public string Runtime { get; set; }
		/// <summary>XG's folder of xg.config, the store and the logs, as Sonarr's appData</summary>
		public string AppData { get; set; }
		public bool IsNetCore { get; set; }
		/// <summary>like "10.0.1"</summary>
		public string RuntimeVersion { get; set; }
		public string RuntimeName { get; set; }
		public bool IsDocker { get; set; }
		/// <summary>Docker, Podman or a .NET image, as Sonarr tells it</summary>
		public bool IsContainerized { get; set; }
		/// <summary>"sqLite", as Sonarr writes its DatabaseType</summary>
		public string DatabaseType { get; set; }
		/// <summary>the native SQLite's, like "3.54.0"</summary>
		public string DatabaseVersion { get; set; }
		/// <summary>the store's schema version</summary>
		public int MigrationVersion { get; set; }
		/// <summary>the folder of XG's binaries</summary>
		public string StartupPath { get; set; }
	}

	public class HealthResource
	{
		/// <summary>the check that found it (Health.ServerCheck, ...)</summary>
		public string Source { get; set; }
		/// <summary>warning or error</summary>
		public string Type { get; set; }
		public string Message { get; set; }
	}

	public class DiskSpaceResource
	{
		public string Path { get; set; }
		public string Label { get; set; }
		/// <summary>bytes XG may still write; null with an error</summary>
		public Int64? FreeSpace { get; set; }
		public Int64? TotalSpace { get; set; }
		/// <summary>why the space is not known, null while it is</summary>
		public string Error { get; set; }
	}

	/// <summary>
	/// Turns XG objects into resources. Names are sent as they are, the client escapes them.
	/// </summary>
	public static class Map
	{
		public static ServerResource Server(Server aServer)
		{
			return new ServerResource
			{
				Guid = aServer.Guid,
				Name = aServer.Name,
				Port = aServer.Port,
				Enabled = aServer.Enabled,
				Connected = aServer.Connected,
				ErrorCode = aServer.ErrorCode == SocketErrorCode.None ? (SocketErrorCode?)null : aServer.ErrorCode,
				ChannelCount = aServer.ChildCount
			};
		}

		public static ChannelResource Channel(Channel aChannel)
		{
			return new ChannelResource
			{
				Guid = aChannel.Guid,
				ServerGuid = aChannel.ParentGuid,
				Name = aChannel.Name,
				Enabled = aChannel.Enabled,
				Connected = aChannel.Connected,
				UserCount = aChannel.UserCount,
				Topic = aChannel.Topic,
				ErrorCode = aChannel.ErrorCode == 0 ? (int?)null : aChannel.ErrorCode,
				BotCount = aChannel.ChildCount,
				AskForVersion = aChannel.AskForVersion,
				MessageAfterConnect = string.IsNullOrWhiteSpace(aChannel.MessageAfterConnect) ? null : aChannel.MessageAfterConnect
			};
		}

		/// <param name="aFiles">the running downloads, for the speed: Bot.Speed would copy all its packets</param>
		public static BotResource Bot(Bot aBot, IEnumerable<File> aFiles)
		{
			return new BotResource
			{
				Guid = aBot.Guid,
				ChannelGuid = aBot.ParentGuid,
				Name = aBot.Name,
				Enabled = aBot.Enabled,
				Connected = aBot.Connected,
				State = aBot.State,
				QueuePosition = aBot.QueuePosition,
				QueueTime = aBot.QueueTime,
				Speed = aFiles == null ? 0 : aFiles.Where(f => f.Packet != null && f.Packet.Parent == aBot).Sum(f => f.Speed),
				PacketCount = aBot.ChildCount,
				LastMessage = aBot.LastMessage,
				LastMessageTime = Json.Utc(aBot.LastMessageTime),
				LastContact = Json.Utc(aBot.LastContact),
				InfoSpeedMax = aBot.InfoSpeedMax,
				InfoSpeedCurrent = aBot.InfoSpeedCurrent,
				InfoSlotTotal = aBot.InfoSlotTotal,
				InfoSlotCurrent = aBot.InfoSlotCurrent,
				InfoQueueTotal = aBot.InfoQueueTotal,
				InfoQueueCurrent = aBot.InfoQueueCurrent,
				HasNetworkProblems = aBot.HasNetworkProblems,
				OffersPassiveDccOnly = aBot.OffersPassiveDccOnly
			};
		}

		public static PacketResource Packet(Packet aPacket)
		{
			var bot = aPacket.Parent;
			var channel = bot != null ? bot.Parent : null;
			var server = channel != null ? channel.Parent : null;
			var file = aPacket.File;
			return new PacketResource
			{
				Guid = aPacket.Guid,
				BotGuid = aPacket.ParentGuid,
				BotName = bot != null ? bot.Name : null,
				ChannelName = channel != null ? channel.Name : null,
				ServerName = server != null ? server.Name : null,
				Id = aPacket.Id,
				Name = NewznabHandler.PacketTitle(aPacket),
				Size = NewznabHandler.PacketSize(aPacket),
				Enabled = aPacket.Enabled,
				Connected = aPacket.Connected,
				LastUpdated = Json.Utc(aPacket.LastUpdated),
				LastMentioned = Json.Utc(aPacket.LastMentioned),
				Downloading = file != null,
				Progress = file != null ? Progress(file.CurrentSize, file.Size) : 0
			};
		}

		public static double Progress(Int64 aCurrent, Int64 aSize)
		{
			if (aSize <= 0)
			{
				return 0;
			}
			return Math.Round(100.0 * Math.Max(0, Math.Min(aCurrent, aSize)) / aSize, 1);
		}

		/// <param name="aActiveJobs">the unfinished jobs of the SABnzbd api</param>
		public static FileResource File(File aFile, IEnumerable<CompatJob> aActiveJobs)
		{
			var packet = aFile.Packet;
			var bot = packet != null ? packet.Parent : null;
			// a part kept for a resume remembers the packet it was downloaded for
			var packetGuid = packet != null ? packet.Guid : aFile.PacketGuidOld;
			return new FileResource
			{
				Guid = aFile.Guid,
				Name = aFile.Name,
				Size = aFile.Size,
				CurrentSize = aFile.CurrentSize,
				Speed = aFile.Speed,
				TimeMissing = aFile.TimeMissing,
				PacketGuid = packet != null ? packet.Guid : (Guid?)null,
				BotName = bot != null ? bot.Name : null,
				State = packet != null ? "downloading" : "incomplete",
				ArrJob = ArrJob(packetGuid, aActiveJobs)
			};
		}

		/// <summary>
		/// The SABnzbd job that waits for the packet, null if no *Arr asked for it.
		/// </summary>
		public static ArrJobResource ArrJob(Guid aPacketGuid, IEnumerable<CompatJob> aActiveJobs)
		{
			if (aPacketGuid == Guid.Empty || aActiveJobs == null)
			{
				return null;
			}
			var job = aActiveJobs.FirstOrDefault(j => j.State == CompatJobState.Active && j.PacketGuid == aPacketGuid);
			return job == null ? null : new ArrJobResource { NzoId = job.Id, Category = job.Category, Client = job.Client };
		}

		public static HistoryResource History(global::XG.DB.DownloadRecord aDownload)
		{
			return new HistoryResource
			{
				Id = aDownload.Id,
				NzoId = aDownload.NzoId,
				Name = aDownload.Name,
				Category = aDownload.Category,
				Manual = aDownload.Manual,
				Client = aDownload.Client,
				Bot = aDownload.Bot,
				Network = aDownload.Network,
				Status = aDownload.Completed ? CompatJobState.Completed : CompatJobState.Failed,
				Size = aDownload.Size,
				Added = Json.Utc(aDownload.Started),
				Completed = Json.Utc(aDownload.Finished),
				Duration = aDownload.Started.HasValue ? (Int64?) Math.Max(0, (Int64) (aDownload.Finished - aDownload.Started.Value).TotalSeconds) : null,
				FailMessage = aDownload.Message,
				Storage = aDownload.Path
			};
		}

		public static SearchResource Search(XG.Model.Domain.Search aSearch)
		{
			return new SearchResource { Guid = aSearch.Guid, Name = aSearch.Name, Size = aSearch.Size };
		}

		public static ApiKeyResource ApiKey(ApiKey aApiKey)
		{
			return new ApiKeyResource
			{
				Id = ApiKeyId(aApiKey.Guid),
				Name = aApiKey.Name,
				// the key the *Arr apps send is the guid, see CompatApiKeys
				Key = aApiKey.Guid.ToString("D"),
				Enabled = aApiKey.Enabled,
				SuccessCount = aApiKey.SuccessCount,
				ErrorCount = aApiKey.ErrorCount
			};
		}

		/// <summary>
		/// 16 hex characters of the SHA-256 of the key: they name it and do not give it away.
		/// </summary>
		public static string ApiKeyId(Guid aKey)
		{
			using (var sha256 = System.Security.Cryptography.SHA256.Create())
			{
				var hash = sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes("apikey:" + aKey.ToString("D")));
				return BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
			}
		}

		public static NotificationResource Notification(Notification aNotification)
		{
			return new NotificationResource
			{
				Guid = aNotification.Guid,
				Type = aNotification.Type,
				Level = Lists.Level(aNotification.Type),
				Time = Json.Utc(aNotification.Time),
				ObjectName1 = NameOf(aNotification.Object1),
				ParentName1 = aNotification.Object1 != null ? NameOf(aNotification.Object1.Parent) : null,
				ObjectName2 = NameOf(aNotification.Object2),
				ParentName2 = aNotification.Object2 != null ? NameOf(aNotification.Object2.Parent) : null,
				// masked before it is cut: a cut secret would no longer be found
				Reason = global::XG.Model.Domain.Helper.Shorten(LogSecrets.Redact(aNotification.Reason), global::XG.Model.Domain.Notification.MaxReasonLength)
			};
		}

		static string NameOf(AObject aObject)
		{
			return aObject != null ? aObject.Name : null;
		}

		/// <param name="aNickServPassword">whether the settings have a NickServ password, the one every network uses</param>
		public static NetworkResource Network(NetworkSummary aNetwork, bool aNickServPassword)
		{
			return new NetworkResource
			{
				Id = aNetwork.Id,
				File = aNetwork.File,
				Name = string.IsNullOrWhiteSpace(aNetwork.Name) ? aNetwork.Id : aNetwork.Name,
				Host = aNetwork.Host,
				Port = aNetwork.Port,
				// like XdccClient: port 6697 or an ircs:// host
				Tls = aNetwork.Port == 6697 || (aNetwork.Host ?? "").StartsWith("ircs://", StringComparison.OrdinalIgnoreCase),
				Channels = aNetwork.Channels ?? new List<string>(),
				XdccEu = aNetwork.XdccEu,
				Search = aNetwork.Search,
				Showcases = aNetwork.Showcases ?? new List<string>(),
				HasNickServPassword = aNickServPassword
			};
		}

		public static ReleaseResource Release(Packet aPacket, DateTime aNowUtc)
		{
			var bot = aPacket.Parent;
			var channel = bot != null ? bot.Parent : null;
			var server = channel != null ? channel.Parent : null;
			// like NewznabHandler.PublishDate, without its fallback to now
			var published = Json.Utc(aPacket.LastUpdated) ?? Json.Utc(aPacket.LastMentioned);
			return new ReleaseResource
			{
				Guid = aPacket.Guid,
				Title = NewznabHandler.PacketTitle(aPacket),
				Size = NewznabHandler.PacketSize(aPacket),
				BotName = bot != null ? bot.Name : null,
				ChannelName = channel != null ? channel.Name : null,
				ServerName = server != null ? server.Name : null,
				PacketId = aPacket.Id,
				Age = published.HasValue ? (Int64)Math.Max(0, (aNowUtc - published.Value).TotalSeconds) : (Int64?)null
			};
		}
	}
}
