//
//  UiPaths.cs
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
using System.Linq;
using System.Text;

namespace XG.Plugin.Webserver.Ui
{
	/// <summary>
	/// What a path below / is to the UI. Without the web server, to be testable.
	/// </summary>
	public static class UiPaths
	{
		/// <summary>
		/// Where the UI was served next to the old interface.
		/// </summary>
		public const string OldBasePath = "/v2";

		// the APIs and the hubs: never a page or a file of the UI
		static readonly string[] NotUi = { "/api", "/sabnzbd", "/newznab", "/signalr" };

		/// <summary>
		/// Whether the path is aPrefix or below it, e.g. /api/v1/servers below /api.
		/// </summary>
		public static bool Below(string aPath, string aPrefix)
		{
			return aPath.StartsWith(aPrefix, StringComparison.OrdinalIgnoreCase)
				&& (aPath.Length == aPrefix.Length || aPath[aPrefix.Length] == '/');
		}

		/// <summary>
		/// Whether the path, which no module and no file answered, gets the index.html: not the APIs'
		/// and the hubs' paths, nor a file the ui folder does not have (a name with a dot).
		/// </summary>
		public static bool IsPage(string aPath)
		{
			return !NotUi.Any(p => Below(aPath, p)) && !aPath.Substring(aPath.LastIndexOf('/') + 1).Contains(".");
		}

		/// <summary>
		/// Whether the static convention may look for the path in the ui folder: not for the APIs, and
		/// nothing that could leave the folder (Nancy's own check would let ../ui2/ through). The UI's
		/// files have plain names.
		/// </summary>
		public static bool MayBeFile(string aPath)
		{
			return !aPath.Contains("..") && !aPath.Contains("%") && !aPath.Contains("\\") && !NotUi.Any(p => Below(aPath, p));
		}

		/// <summary>
		/// The Location of /v2/some/page?x=1: /some/page?x=1, a page of this XG only (//host or /\host
		/// would be another site). Nowin passes the path and query with ASCII still escaped and the
		/// rest decoded, so that rest is escaped again, and any control character or space in case
		/// they arrive decoded.
		/// </summary>
		public static string FromOldBasePath(string aPath, string aQuery)
		{
			string path = "/" + aPath.Substring(OldBasePath.Length).TrimStart('/', '\\');
			string query = string.IsNullOrEmpty(aQuery) ? "" : (aQuery.StartsWith("?", StringComparison.Ordinal) ? aQuery : "?" + aQuery);
			return EscapeNonAscii(path + query);
		}

		static string EscapeNonAscii(string aText)
		{
			var escaped = new StringBuilder();
			int start = -1;
			for (int i = 0; i <= aText.Length; i++)
			{
				// beyond ASCII, and the controls and space: a browser drops a tab from a URL (/<tab>/host
				// is //host), and CR LF would end the Location header
				if (i < aText.Length && (aText[i] >= 0x7F || aText[i] <= 0x20))
				{
					if (start < 0)
					{
						start = i;
					}
					continue;
				}
				// the run of other characters at once, so that a surrogate pair stays one character
				if (start >= 0)
				{
					foreach (byte b in Encoding.UTF8.GetBytes(aText.Substring(start, i - start)))
					{
						escaped.Append('%').Append(b.ToString("X2"));
					}
					start = -1;
				}
				if (i < aText.Length)
				{
					escaped.Append(aText[i]);
				}
			}
			return escaped.ToString();
		}
	}
}
