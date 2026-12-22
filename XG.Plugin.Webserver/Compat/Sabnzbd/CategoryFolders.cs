//
//  CategoryFolders.cs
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
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using log4net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XG.Config.Properties;

namespace XG.Plugin.Webserver.Compat.Sabnzbd
{
	/// <summary>
	/// One row of Settings › Downloads › Category Folders.
	/// </summary>
	public class CategoryFolder
	{
		public string Category { get; set; }
		/// <summary>relative to the Download Folder; null: named as the client writes the category (a category of XG_CATEGORY_FOLDERS)</summary>
		public string Folder { get; set; }
	}

	/// <summary>
	/// Where the downloads of a SABnzbd category go: a folder named below the Download Folder (which
	/// may be a symbolic link the owner made, to another disk), never XG's ui folder. In xg.config (CategoryFolders, AllCategoryFolders), unless XG_CATEGORY_FOLDERS
	/// sets them; replaced as a whole on a change, so it is in effect at once.
	/// </summary>
	public sealed class CategoryFolders
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const string Variable = "XG_CATEGORY_FOLDERS";
		public const int MaxEntries = 100;
		public const int MaxCategoryLength = 64;
		public const int MaxFolderLength = 255;

		// categories come from the clients and may become folders (Folder for Every Category)
		static readonly Regex PlainName = new Regex("^[A-Za-z0-9 _.-]+$");

		public static readonly CategoryFolders None = new CategoryFolders(false, new List<CategoryFolder>());

		/// <summary>what XG_CATEGORY_FOLDERS sets, read at the start; null when it is not set</summary>
		public static CategoryFolders Environment { get; set; }

		/// <summary>Folder for Every Category: a category without a row gets a folder named after it</summary>
		public bool All { get; private set; }

		public IList<CategoryFolder> Folders { get; private set; }

		public CategoryFolders(bool aAll, IList<CategoryFolder> aFolders)
		{
			All = aAll;
			Folders = aFolders;
		}

		/// <summary>the folder of a category below the Download Folder, null when its downloads stay in the Download Folder</summary>
		public string FolderOf(string aCategory)
		{
			string category = (aCategory ?? "").Trim();
			if (CategoryError(category) != null)
			{
				return null;
			}
			var row = Folders.FirstOrDefault(f => string.Equals(f.Category, category, StringComparison.OrdinalIgnoreCase));
			if (row != null)
			{
				return row.Folder ?? category;
			}
			return All ? category : null;
		}

		/// <summary>what the start logs of xg.config's folders, as FromVariable() does of the environment's</summary>
		public string Describe()
		{
			if (Folders.Count == 0)
			{
				return All ? "downloads of every category go into a folder named after it" : "no category folders: downloads go into the Download Folder";
			}
			string rows = string.Join(", ", Folders.Select(f => f.Category + " into /" + (f.Folder ?? f.Category)));
			return "downloads of " + rows + (All ? ", every other category into a folder named after it" : "");
		}

		/// <summary>logs xg.config's folders at the start, when no XG_CATEGORY_FOLDERS overrides them</summary>
		public static void LogFromSettings(CategoryFolders aFolders)
		{
			Log.Info("FromSettings() " + aFolders.Describe());
		}

		/// <summary>the settings in effect: the environment's, else xg.config's</summary>
		public static CategoryFolders Effective(Settings aSettings)
		{
			return Environment ?? FromSettings(aSettings);
		}

		#region READ

		/// <summary>
		/// XG_CATEGORY_FOLDERS: "0" or "false" for none, "1", "true" or "all" for every category,
		/// or a list of categories; null when it is empty or not set. A wrong category is logged and left out.
		/// JobFolders reads its variable the same way (aVariable), and logs what it makes of it itself.
		/// </summary>
		public static CategoryFolders FromVariable(string aValue, string aVariable = Variable)
		{
			bool log = aVariable == Variable;
			string value = (aValue ?? "").Trim();
			if (value == "")
			{
				return null;
			}
			if (value == "0" || value.Equals("false", StringComparison.OrdinalIgnoreCase))
			{
				return None;
			}
			if (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("all", StringComparison.OrdinalIgnoreCase))
			{
				if (log)
				{
					Log.Info("FromVariable() downloads go into a folder per category");
				}
				return new CategoryFolders(true, new List<CategoryFolder>());
			}
			var folders = new List<CategoryFolder>();
			foreach (string category in value.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim()))
			{
				string error = CategoryError(category);
				if (error != null)
				{
					Log.Error("FromVariable() " + aVariable + ": " + error);
				}
				else if (!folders.Any(f => string.Equals(f.Category, category, StringComparison.OrdinalIgnoreCase)))
				{
					folders.Add(new CategoryFolder { Category = category });
				}
			}
			if (log)
			{
				Log.Info("FromVariable() downloads of " + string.Join(", ", folders.Select(f => f.Category)) + " go into a folder per category");
			}
			return new CategoryFolders(false, folders);
		}

		/// <summary>xg.config's; a row that is wrong (written by hand) is logged and left out</summary>
		public static CategoryFolders FromSettings(Settings aSettings)
		{
			var folders = new List<CategoryFolder>();
			try
			{
				foreach (var row in JsonConvert.DeserializeObject<List<CategoryFolder>>(aSettings.CategoryFolders ?? "[]") ?? new List<CategoryFolder>())
				{
					string error = row == null ? "an empty row" : RowError(row.Category, row.Folder);
					if (error != null)
					{
						Log.Error("FromSettings() CategoryFolders: " + error + " is left out");
					}
					else if (!folders.Any(f => string.Equals(f.Category, row.Category.Trim(), StringComparison.OrdinalIgnoreCase)))
					{
						folders.Add(new CategoryFolder { Category = row.Category.Trim(), Folder = NormalizeFolder(row.Folder) });
					}
				}
			}
			catch (JsonException ex)
			{
				Log.Error("FromSettings() CategoryFolders is no list of category folders: " + ex.Message);
			}
			return new CategoryFolders(aSettings.AllCategoryFolders, folders);
		}

		/// <summary>
		/// The categoryFolders of a PUT /config: [{category, folder}], each checked as text (Place checks
		/// where it ends up); null when it is wrong, the reasons in aErrors.
		/// </summary>
		public static List<CategoryFolder> Parse(JToken aToken, List<string> aErrors)
		{
			if (aToken.Type != JTokenType.Array || aToken.Count() > MaxEntries)
			{
				aErrors.Add("categoryFolders must be a list of at most " + MaxEntries + " {category, folder}");
				return null;
			}
			var folders = new List<CategoryFolder>();
			int errors = aErrors.Count;
			foreach (var item in aToken)
			{
				var category = item.Type == JTokenType.Object ? item["category"] : null;
				var folder = item.Type == JTokenType.Object ? item["folder"] : null;
				if (category == null || category.Type != JTokenType.String || folder == null || folder.Type != JTokenType.String)
				{
					aErrors.Add("categoryFolders: each must be {category, folder}, both strings");
					continue;
				}
				string error = RowError((string)category, (string)folder);
				if (error != null)
				{
					aErrors.Add("categoryFolders: " + error);
				}
				else if (folders.Any(f => string.Equals(f.Category, ((string)category).Trim(), StringComparison.OrdinalIgnoreCase)))
				{
					aErrors.Add("categoryFolders: the category '" + ((string)category).Trim() + "' is there twice");
				}
				else
				{
					folders.Add(new CategoryFolder { Category = ((string)category).Trim(), Folder = NormalizeFolder((string)folder) });
				}
			}
			return aErrors.Count > errors ? null : folders;
		}

		/// <summary>the rows as xg.config keeps them</summary>
		public static string Serialize(IEnumerable<CategoryFolder> aFolders)
		{
			return JsonConvert.SerializeObject(aFolders.Select(f => new CategoryFolder { Category = f.Category, Folder = f.Folder ?? f.Category }));
		}

		#endregion

		#region CHECKS

		/// <summary>what is wrong with a category, null when nothing is: a plain name, as clients send them</summary>
		public static string CategoryError(string aCategory)
		{
			string category = (aCategory ?? "").Trim();
			if (category == "" || category == "*")
			{
				return "a category must not be empty or *";
			}
			if (category.Length > MaxCategoryLength || category.StartsWith(".", StringComparison.Ordinal) || !PlainName.IsMatch(category))
			{
				return "the category '" + category + "' must be a plain name of at most " + MaxCategoryLength + " letters, digits, spaces, '.', '_' or '-', not starting with '.'";
			}
			return null;
		}

		/// <summary>what is wrong with a folder as text, null when nothing is: relative, and no '..'</summary>
		public static string FolderError(string aFolder)
		{
			string folder = (aFolder ?? "").Trim();
			if (folder == "")
			{
				return "a folder must not be empty";
			}
			// format characters (right-to-left marks, zero-width spaces, the tags beyond U+FFFF) would show another name than the one written
			if (folder.Length > MaxFolderLength || folder.EnumerateRunes().Any(r => Rune.IsControl(r) || Rune.GetUnicodeCategory(r) == UnicodeCategory.Format) ||
			    folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
			{
				return "the folder '" + folder + "' must be at most " + MaxFolderLength + " characters, without control or format characters";
			}
			if (Path.IsPathRooted(folder) || folder.StartsWith("~", StringComparison.Ordinal) ||
			    folder.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(".."))
			{
				return "the folder '" + folder + "' must be relative to the Download Folder: not absolute, and without '..'";
			}
			return null;
		}

		static string RowError(string aCategory, string aFolder)
		{
			return CategoryError(aCategory) ?? FolderError(aFolder);
		}

		/// <summary>
		/// What is wrong with where a folder ends up, null when nothing is: never XG's ui folder, whose
		/// files are served without the login, also through a symbolic link. A link to elsewhere is the
		/// owner's own (dl/tv on another disk), so it is followed, as it always was.
		/// </summary>
		public static string PlaceError(string aFolder, string aReadyPath)
		{
			if (V1.ConfigUpdate.InsideTheUi(Path.Combine(aReadyPath, aFolder), System.Environment.CurrentDirectory))
			{
				return "the folder '" + aFolder + "' must not be inside XG's ui folder, whose files are served to anyone";
			}
			return null;
		}

		static string NormalizeFolder(string aFolder)
		{
			return aFolder.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		}

		#endregion
	}
}
