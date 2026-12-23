//
//  CompatJob.cs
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

namespace XG.Plugin.Webserver.Compat.Sabnzbd
{
	public enum CompatJobState
	{
		Active,
		Completed,
		Failed
	}

	/// <summary>
	/// A download submitted through the SABnzbd compatible api.
	/// The job has its own id, so the same packet can be grabbed again after a job ended.
	/// </summary>
	public class CompatJob
	{
		public const string IdPrefix = "XG_";

		/// <summary>
		/// The SABnzbd style id (nzo_id), stable for the whole life of the job.
		/// </summary>
		public string Id { get; set; }

		public Guid PacketGuid { get; set; }

		/// <summary>
		/// The same file on other bots, grabbed while this job was active: asked one after the other
		/// when the job's bot fails. Replaced as a whole, as the clones share it; null for none.
		/// </summary>
		public Guid[] OtherPackets { get; set; }

		/// <summary>
		/// The packets this job asked for and left, silent, queued for long or failed: not chosen again as
		/// a free bot (CompatJobTracker.FreeBot), only as OtherPackets. Replaced as a whole; null for none.
		/// </summary>
		public Guid[] LeftPackets { get; set; }

		/// <summary>
		/// The packet was started by hand before the application asked for it: the job stays on its bot.
		/// </summary>
		public bool KeepsBot { get; set; }

		public string Title { get; set; }

		public string Category { get; set; }

		/// <summary>
		/// The application that added the job, from its User-Agent (Sonarr, Radarr, Prowlarr); null if not known.
		/// </summary>
		public string Client { get; set; }

		public int Priority { get; set; }

		public DateTime Added { get; set; }

		public CompatJobState State { get; set; }

		/// <summary>
		/// The download is complete and XG is moving it into the ready folder.
		/// </summary>
		public bool Finishing { get; set; }

		/// <summary>
		/// Name of the downloaded file as sent by the bot.
		/// </summary>
		public string FileName { get; set; }

		/// <summary>
		/// Size in bytes; the packet size until the download finished, then the real file size.
		/// </summary>
		public Int64 Size { get; set; }

		/// <summary>
		/// Full path of the finished file, as seen by XG.
		/// </summary>
		public string StoragePath { get; set; }

		/// <summary>
		/// The folder XG made for the job's file (JobFolders), its storage for the client; null for none.
		/// </summary>
		public string JobFolder { get; set; }

		/// <summary>
		/// JobFolder with every symbolic link on its way followed, when XG made it: a delete is refused
		/// when it no longer leads there (a folder on the way swapped for a link).
		/// </summary>
		public string JobFolderRealPath { get; set; }

		public DateTime? Finished { get; set; }

		public string FailMessage { get; set; }

		/// <summary>
		/// The product name a User-Agent starts with ("Sonarr" of "Sonarr/4.0.11 (ubuntu 22.04)"),
		/// letters, digits, dots, dashes and underscores only, at most 32 characters; null for none.
		/// </summary>
		public static string ClientFromUserAgent(string aUserAgent)
		{
			if (string.IsNullOrWhiteSpace(aUserAgent))
			{
				return null;
			}
			var builder = new System.Text.StringBuilder();
			foreach (char c in aUserAgent.Trim())
			{
				if (c == '/' || char.IsWhiteSpace(c) || builder.Length == 32)
				{
					break;
				}
				if ((c < 128 && char.IsLetterOrDigit(c)) || c == '.' || c == '-' || c == '_')
				{
					builder.Append(c);
				}
			}
			return builder.Length > 0 ? builder.ToString() : null;
		}

		public static string CreateId()
		{
			return IdPrefix + Guid.NewGuid().ToString("N");
		}

		public CompatJob Clone()
		{
			return (CompatJob)MemberwiseClone();
		}
	}
}
