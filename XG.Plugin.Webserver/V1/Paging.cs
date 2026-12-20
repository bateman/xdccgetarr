//
//  Paging.cs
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
using System.Globalization;
using System.Linq;

namespace XG.Plugin.Webserver.V1
{
	public class PagedResult<T>
	{
		public int Page { get; set; }
		public int PageSize { get; set; }
		public string SortKey { get; set; }
		public string SortDirection { get; set; }
		public int TotalRecords { get; set; }
		public List<T> Records { get; set; }

		/// <summary>
		/// The same page with its records converted, so that only the records of the page are.
		/// </summary>
		public PagedResult<TOut> Select<TOut>(Func<T, TOut> aConvert)
		{
			return new PagedResult<TOut>
			{
				Page = Page,
				PageSize = PageSize,
				SortKey = SortKey,
				SortDirection = SortDirection,
				TotalRecords = TotalRecords,
				Records = Records.Select(aConvert).ToList()
			};
		}
	}

	public static class Paging
	{
		public const int DefaultPageSize = 50;
		public const int MaxPageSize = 500;
		public const string Ascending = "ascending";
		public const string Descending = "descending";

		/// <summary>
		/// Reads page (from 1) and pageSize, both optional; a page size above the maximum is cut to it.
		/// </summary>
		/// <returns>the error, null if the values are fine</returns>
		public static string Parse(string aPage, string aPageSize, out int aPageNumber, out int aPageSizeNumber)
		{
			aPageNumber = 1;
			aPageSizeNumber = DefaultPageSize;
			if (!string.IsNullOrWhiteSpace(aPage) && (!int.TryParse(aPage.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out aPageNumber) || aPageNumber < 1))
			{
				return "page must be a number from 1";
			}
			if (!string.IsNullOrWhiteSpace(aPageSize) && (!int.TryParse(aPageSize.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out aPageSizeNumber) || aPageSizeNumber < 1))
			{
				return "pageSize must be a number from 1";
			}
			aPageSizeNumber = Math.Min(aPageSizeNumber, MaxPageSize);
			// the last record of the page, skip + take, must fit an int: there are never that many
			if ((long)aPageNumber * aPageSizeNumber > int.MaxValue)
			{
				return "page is too large";
			}
			return null;
		}

		/// <summary>
		/// Reads an optional parameter that takes one of a few words (a sortKey, a sortDirection, a filter);
		/// without it the default.
		/// </summary>
		/// <returns>the error, null if the value is fine</returns>
		public static string ParseChoice(string aName, string aValue, string aDefault, string[] aChoices, out string aChoice)
		{
			aChoice = string.IsNullOrWhiteSpace(aValue) ? aDefault : aValue.Trim();
			return aChoices.Contains(aChoice) ? null : aName + " must be one of " + string.Join(", ", aChoices);
		}

		/// <summary>
		/// The page of a list that is already sorted.
		/// </summary>
		public static PagedResult<T> Create<T>(IEnumerable<T> aSorted, int aPage, int aPageSize, string aSortKey, string aSortDirection)
		{
			var all = aSorted as ICollection<T> ?? aSorted.ToList();
			return new PagedResult<T>
			{
				Page = aPage,
				PageSize = aPageSize,
				SortKey = aSortKey,
				SortDirection = aSortDirection,
				TotalRecords = all.Count,
				Records = all.Skip((aPage - 1) * aPageSize).Take(aPageSize).ToList()
			};
		}
	}
}
