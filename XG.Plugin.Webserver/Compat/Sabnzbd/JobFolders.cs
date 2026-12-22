//
//  JobFolders.cs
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
using System.Reflection;
using log4net;

namespace XG.Plugin.Webserver.Compat.Sabnzbd
{
	/// <summary>
	/// The categories whose finished file goes into a folder of its own, named after the job, as
	/// SABnzbd's job folders: Lidarr imports a folder, and Unpackerr unpacks an album's archive there.
	/// From XG_JOB_FOLDER_CATEGORIES, read once at the start; music when it is not set.
	/// </summary>
	public sealed class JobFolders
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const string Variable = "XG_JOB_FOLDER_CATEGORIES";
		public const string DefaultCategories = "music";

		public static readonly JobFolders None = new JobFolders(CategoryFolders.None);

		readonly CategoryFolders _categories;

		JobFolders(CategoryFolders aCategories)
		{
			_categories = aCategories;
		}

		/// <summary>every category gets job folders</summary>
		public bool All
		{
			get { return _categories.All; }
		}

		public IList<string> Categories
		{
			get { return _categories.Folders.Select(f => f.Category).ToList(); }
		}

		public bool Includes(string aCategory)
		{
			string category = (aCategory ?? "").Trim();
			return CategoryFolders.CategoryError(category) == null && (All || _categories.Folders.Any(f => string.Equals(f.Category, category, StringComparison.OrdinalIgnoreCase)));
		}

		/// <summary>
		/// XG_JOB_FOLDER_CATEGORIES, read as XG_CATEGORY_FOLDERS: music when it is not set, none when
		/// it is empty, "0" or "false", every category for "1", "true" or "all", or a list of categories
		/// split at commas, semicolons and spaces. A wrong category is logged and left out.
		/// </summary>
		public static JobFolders FromVariable(string aValue)
		{
			var categories = CategoryFolders.FromVariable(aValue ?? DefaultCategories, Variable);
			var folders = categories == null || (!categories.All && categories.Folders.Count == 0) ? None : new JobFolders(categories);
			Log.Info("FromVariable() " + (folders.All ? "the finished file of every job goes into a folder of its own"
				: folders.Categories.Count > 0 ? "the finished file of a job of " + string.Join(", ", folders.Categories) + " goes into a folder of its own"
				: "no job folders: the finished files of every category go into its folder"));
			return folders;
		}
	}
}
