//
//  DownloadRecord.cs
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

namespace XG.DB
{
	/// <summary>
	/// A download that ended, finished or failed, as Activity › History keeps it (SqliteStore.AddDownload).
	/// </summary>
	public class DownloadRecord
	{
		public Int64 Id { get; set; }
		/// <summary>the id of its SABnzbd job; null for a download started in XG's own pages</summary>
		public string NzoId { get; set; }
		public string Name { get; set; }
		/// <summary>started in XG's own pages, not by an application</summary>
		public bool Manual { get; set; }
		/// <summary>the application that asked for it; null if not known, or for a manual one</summary>
		public string Client { get; set; }
		public string Category { get; set; }
		public string Bot { get; set; }
		public string Network { get; set; }
		public Int64 Size { get; set; }
		/// <summary>UTC, when it was asked for; null if not known</summary>
		public DateTime? Started { get; set; }
		/// <summary>UTC</summary>
		public DateTime Finished { get; set; }
		public bool Completed { get; set; }
		/// <summary>why it failed</summary>
		public string Message { get; set; }
		/// <summary>where the file was stored</summary>
		public string Path { get; set; }
	}
}
