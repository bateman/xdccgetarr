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

		public static readonly JobFolders None = new JobFolders(false, new string[0]);

		/// <summary>every category gets job folders</summary>
		public bool All { get; private set; }

		public IList<string> Categories { get; private set; }

		JobFolders(bool aAll, IList<string> aCategories)
		{
			All = aAll;
			Categories = aCategories;
		}

		public bool Includes(string aCategory)
		{
			string category = (aCategory ?? "").Trim();
			return CategoryFolders.CategoryError(category) == null && (All || Categories.Contains(category, StringComparer.OrdinalIgnoreCase));
		}

		/// <summary>
		/// XG_JOB_FOLDER_CATEGORIES as XG_CATEGORY_FOLDERS: not set for music, empty, "0" or "false"
		/// for none, "1", "true" or "all" for every category, or a list of categories. A wrong
		/// category is logged and left out.
		/// </summary>
		public static JobFolders FromVariable(string aValue)
		{
			string value = aValue == null ? DefaultCategories : aValue.Trim();
			if (value == "" || value == "0" || value.Equals("false", StringComparison.OrdinalIgnoreCase))
			{
				Log.Info("FromVariable() no job folders: the finished files of every category go into its folder");
				return None;
			}
			if (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("all", StringComparison.OrdinalIgnoreCase))
			{
				Log.Info("FromVariable() the finished file of every job goes into a folder of its own");
				return new JobFolders(true, new string[0]);
			}
			var categories = new List<string>();
			foreach (string category in value.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim()))
			{
				string error = CategoryFolders.CategoryError(category);
				if (error != null)
				{
					Log.Error("FromVariable() " + Variable + ": " + error);
				}
				else if (!categories.Contains(category, StringComparer.OrdinalIgnoreCase))
				{
					categories.Add(category);
				}
			}
			if (categories.Count == 0)
			{
				return None;
			}
			Log.Info("FromVariable() the finished file of a job of " + string.Join(", ", categories) + " goes into a folder of its own");
			return new JobFolders(false, categories);
		}
	}
}
