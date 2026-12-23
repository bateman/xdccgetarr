//
//  DownloadHistory.cs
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
using System.Reflection;
using log4net;
using XG.DB;

namespace XG.Business.Helper
{
	/// <summary>
	/// Activity › History: every download that ended, in the store, for Maximum Age days
	/// (Settings › General › History; 0 keeps them all).
	/// </summary>
	public class DownloadHistory
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		readonly SqliteStore _store;
		readonly Func<int> _maxAgeInDays;

		public DownloadHistory(SqliteStore aStore, Func<int> aMaxAgeInDays)
		{
			_store = aStore;
			_maxAgeInDays = aMaxAgeInDays;
		}

		/// <summary>the first start with a history: the finished jobs XG still has go into it</summary>
		public bool IsNew
		{
			get { return _store.HistoryIsNew; }
		}

		DateTime Oldest()
		{
			int days = _maxAgeInDays();
			return days > 0 ? DateTime.UtcNow.AddDays(-days) : DateTime.MinValue;
		}

		/// <summary>
		/// Keeps a download and drops those past the maximum age. A store that can not be written
		/// costs the entry, never the download.
		/// </summary>
		public void Add(DownloadRecord aDownload)
		{
			try
			{
				_store.AddDownload(aDownload, Oldest());
			}
			catch (Exception ex)
			{
				Log.Error("Add(" + aDownload.Name + ") is not in the history", ex);
			}
		}

		/// <summary>a page (from 1) of the downloads of a filter, and how many there are in all</summary>
		public IList<DownloadRecord> Page(string aFilter, string aSortKey, bool aDescending, int aPage, int aPageSize, out int aTotal)
		{
			return _store.Downloads(Oldest(), aFilter, aSortKey, aDescending, (aPage - 1L) * aPageSize, aPageSize, out aTotal);
		}

		/// <returns>how many there were</returns>
		public int Clear()
		{
			return _store.ClearDownloads();
		}
	}
}
