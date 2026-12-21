//
//  Connection.cs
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
using Newtonsoft.Json;

namespace XG.Plugin.Webserver.Connect
{
	/// <summary>
	/// What happened, for Settings › Connect, as Sonarr's notification events: a download started
	/// (Grab), finished (Download) or failed (Failure, XG's own), a health problem came or went.
	/// </summary>
	public enum ConnectEventType
	{
		Test,
		Grab,
		Download,
		Failure,
		Health,
		HealthRestored
	}

	public class ConnectEvent
	{
		public ConnectEventType Type { get; set; }

		/// <summary>the file or packet name; the check's name for health</summary>
		public string Title { get; set; }

		public long Size { get; set; }
		public string Bot { get; set; }
		public string Channel { get; set; }
		public string Network { get; set; }

		/// <summary>where a finished file is</summary>
		public string Path { get; set; }

		/// <summary>why it failed; the health problem</summary>
		public string Message { get; set; }

		/// <summary>warning or error, for health</summary>
		public string Level { get; set; }

		/// <summary>a failure for the same packet within a few minutes is the same failure</summary>
		[JsonIgnore]
		public Guid PacketGuid { get; set; }

		public DateTime Time { get; set; } = DateTime.UtcNow;
	}

	/// <summary>
	/// A connection of Settings › Connect, as Sonarr's notification: its provider, the events it
	/// is sent for, and the provider's fields. Kept in xg.config (Connections), as the file handlers.
	/// </summary>
	public class Connection
	{
		public int Id { get; set; }
		public string Name { get; set; }

		/// <summary>Discord or Webhook</summary>
		public string Implementation { get; set; }

		public bool OnGrab { get; set; }
		public bool OnDownload { get; set; }
		public bool OnFailure { get; set; }
		public bool OnHealthIssue { get; set; }
		public bool OnHealthRestored { get; set; }
		public bool IncludeHealthWarnings { get; set; }

		public Dictionary<string, string> Fields { get; set; } = new Dictionary<string, string>();

		public string Field(string aName)
		{
			string value;
			return Fields != null && Fields.TryGetValue(aName, out value) ? value ?? "" : "";
		}

		/// <summary>whether it is sent for this event</summary>
		public bool Wants(ConnectEvent aEvent)
		{
			switch (aEvent.Type)
			{
				case ConnectEventType.Test:
					return true;
				case ConnectEventType.Grab:
					return OnGrab;
				case ConnectEventType.Download:
					return OnDownload;
				case ConnectEventType.Failure:
					return OnFailure;
				case ConnectEventType.Health:
					return OnHealthIssue && (aEvent.Level != HealthLevels.Warning || IncludeHealthWarnings);
				case ConnectEventType.HealthRestored:
					return OnHealthRestored && (aEvent.Level != HealthLevels.Warning || IncludeHealthWarnings);
				default:
					return false;
			}
		}

		public static List<Connection> Parse(string aJson)
		{
			try
			{
				return (JsonConvert.DeserializeObject<List<Connection>>(string.IsNullOrWhiteSpace(aJson) ? "[]" : aJson) ?? new List<Connection>())
					.Where(c => c != null).ToList();
			}
			catch (JsonException)
			{
				return new List<Connection>();
			}
		}

		public static string Serialize(IEnumerable<Connection> aConnections)
		{
			return JsonConvert.SerializeObject(aConnections.ToList());
		}
	}

	public static class HealthLevels
	{
		public const string Warning = "warning";
		public const string Error = "error";
	}
}
