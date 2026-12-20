//
//  UiHandler.cs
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
using System.IO;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.Ui
{
	/// <summary>
	/// The web interface, built from ui/ into the image's ui folder and served at /.
	/// Its files are the host's static files (UiPaths.MayBeFile); any other path is a page
	/// of the single-page app and gets its index.html, but for the paths of the APIs and
	/// the hubs, which get their own answer or a 404. The files hold no secret: the
	/// data needs the login. /v2, where it was served next to the old interface,
	/// redirects to the same page at /.
	/// </summary>
	public class UiHandler
	{
		/// <summary>
		/// The folder of the UI, next to XG's assemblies.
		/// </summary>
		public const string Folder = "ui";

		readonly string _folder;

		public UiHandler() : this(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Folder)) {}

		/// <param name="aFolder">the full path of the folder with the UI's index.html</param>
		public UiHandler(string aFolder)
		{
			_folder = aFolder;
		}

		/// <summary>
		/// The answer to a GET of a path no file answered.
		/// </summary>
		public HttpResponseData Page(HttpRequestData aRequest)
		{
			string path = aRequest.Path ?? "";
			if (UiPaths.Below(path, UiPaths.OldBasePath))
			{
				var response = new HttpResponseData(HttpStatus.Found);
				response.Headers["Location"] = UiPaths.FromOldBasePath(path, aRequest.QueryString);
				return response;
			}
			if (!UiPaths.IsPage(path))
			{
				return new HttpResponseData(HttpStatus.NotFound);
			}
			return Index();
		}

		/// <summary>
		/// The index.html, which the browser asks again each time: its name stays, the files it links change.
		/// </summary>
		public HttpResponseData Index()
		{
			var file = Path.Combine(_folder, "index.html");
			if (!File.Exists(file))
			{
				return new HttpResponseData(HttpStatus.NotFound);
			}
			var response = new HttpResponseData(HttpStatus.OK) { ContentType = "text/html", FilePath = file };
			response.Headers["Cache-Control"] = "no-cache";
			return response;
		}
	}
}
