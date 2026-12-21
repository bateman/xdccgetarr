//
//  StaticFiles.cs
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
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;
using XG.Plugin.Webserver.Ui;

namespace XG.Plugin.Webserver.Kestrel
{
	/// <summary>
	/// The files of the UI, as Nancy's static convention served them: a file of the ui folder with
	/// an extension, nothing outside it, with an ETag and a Last-Modified of its write time and a
	/// 304 when the browser has it already. No Cache-Control: the browser asks again, the
	/// index.html (UiHandler) says no-cache itself. Only the kinds of file a web interface is made of,
	/// and nothing whose name or folder starts with a dot: a backup (a zip, the store's copy) is never
	/// served, whatever path its folder was set into the ui folder by.
	/// </summary>
	public class StaticFiles
	{
		static readonly FileExtensionContentTypeProvider ContentTypes = new FileExtensionContentTypeProvider();

		static readonly HashSet<string> WebFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			".html", ".js", ".mjs", ".css", ".map", ".png", ".svg", ".ico", ".jpg", ".webp", ".gif", ".woff", ".woff2", ".webmanifest"
		};

		readonly string _folder;

		/// <param name="aFolder">the full path of the ui folder</param>
		public StaticFiles(string aFolder)
		{
			_folder = Path.GetFullPath(aFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		}

		/// <summary>
		/// The file of the ui folder a path names, null for none.
		/// </summary>
		/// <param name="aPath">the path as sent, see KestrelHttp.RawPath</param>
		public string Find(string aPath)
		{
			if (!UiPaths.MayBeFile(aPath))
			{
				return null;
			}
			try
			{
				string relative = aPath.TrimStart('/');
				if (relative.Length == 0 || !WebFiles.Contains(Path.GetExtension(relative)) || relative.Split('/').Any(part => part.StartsWith(".", StringComparison.Ordinal)))
				{
					return null;
				}
				string file = Path.GetFullPath(Path.Combine(_folder, relative.Replace('/', Path.DirectorySeparatorChar)));
				return file.StartsWith(_folder, StringComparison.Ordinal) && File.Exists(file) ? file : null;
			}
			catch (Exception)
			{
				// a name the system refuses: no file of the UI
				return null;
			}
		}

		public static string ContentType(string aFile)
		{
			string type;
			return ContentTypes.TryGetContentType(aFile, out type) ? type : "application/octet-stream";
		}

		/// <summary>
		/// Sends a file, or a 304 for the browser's copy of it, or a 404 when it is gone.
		/// </summary>
		public static async Task Send(HttpContext aContext, string aFile, string aContentType)
		{
			var response = aContext.Response;
			var info = new FileInfo(aFile);
			if (!info.Exists)
			{
				response.StatusCode = StatusCodes.Status404NotFound;
				return;
			}
			var lastWrite = info.LastWriteTimeUtc;
			string etag = "\"" + lastWrite.Ticks.ToString("x", CultureInfo.InvariantCulture) + "\"";
			if (NotModified(aContext.Request, etag, lastWrite))
			{
				response.StatusCode = StatusCodes.Status304NotModified;
				return;
			}
			response.Headers[HeaderNames.ETag] = etag;
			response.Headers[HeaderNames.LastModified] = lastWrite.ToString("R", CultureInfo.InvariantCulture);
			response.ContentType = aContentType ?? ContentType(aFile);
			response.ContentLength = info.Length;
			if (!HttpMethods.IsHead(aContext.Request.Method) && info.Length > 0)
			{
				await response.SendFileAsync(aFile);
			}
		}

		static bool NotModified(HttpRequest aRequest, string aEtag, DateTime aLastWrite)
		{
			string ifNoneMatch = aRequest.Headers[HeaderNames.IfNoneMatch].ToString();
			if (ifNoneMatch.Length > 0)
			{
				return string.Equals(ifNoneMatch, aEtag, StringComparison.Ordinal);
			}
			DateTimeOffset since;
			string ifModifiedSince = aRequest.Headers[HeaderNames.IfModifiedSince].ToString();
			// the header has whole seconds
			return ifModifiedSince.Length > 0
				&& DateTimeOffset.TryParse(ifModifiedSince, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out since)
				&& (int)(aLastWrite - since.UtcDateTime).TotalSeconds <= 0;
		}
	}
}
