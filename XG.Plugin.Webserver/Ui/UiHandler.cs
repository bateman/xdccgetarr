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
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.Ui
{
	/// <summary>
	/// The web interface, built from ui/ into the image's ui folder and served at the URL base
	/// (/ without one). Its files are the host's static files (UiPaths.MayBeFile); any other path
	/// is a page of the single-page app and gets its index.html, but for the paths of the APIs and
	/// the hubs, which get their own answer or a 404. The files hold no secret: the data needs the
	/// login. /v2, where it was served next to the old interface, redirects to the same page.
	/// The index.html gets the URL base as its &lt;base href&gt;, which the interface reads for its
	/// links and its API calls (its files are linked relative to it), and the instance name as
	/// its title.
	/// </summary>
	public class UiHandler
	{
		/// <summary>
		/// The folder of the UI, next to XG's assemblies.
		/// </summary>
		public const string Folder = "ui";

		static readonly Regex BaseTag = new Regex(@"<base\s[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		static readonly Regex HeadTag = new Regex(@"<head(\s[^>]*)?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		static readonly Regex TitleTag = new Regex(@"<title>[^<]*</title>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		readonly string _folder;
		readonly string _urlBase;
		readonly string _instanceName;

		public UiHandler() : this(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Folder)) {}

		/// <param name="aFolder">the full path of the folder with the UI's index.html</param>
		public UiHandler(string aFolder) : this(aFolder, "", HostOptions.DefaultInstanceName) {}

		/// <param name="aUrlBase">empty, or a path like /xg (HostOptions.NormalizeUrlBase)</param>
		public UiHandler(string aFolder, string aUrlBase, string aInstanceName)
		{
			_folder = aFolder;
			_urlBase = aUrlBase ?? "";
			_instanceName = aInstanceName ?? HostOptions.DefaultInstanceName;
		}

		/// <summary>
		/// The answer to a GET of a path no file answered, a path below the URL base.
		/// </summary>
		public HttpResponseData Page(HttpRequestData aRequest)
		{
			string path = aRequest.Path ?? "";
			if (UiPaths.Below(path, UiPaths.OldBasePath))
			{
				var response = new HttpResponseData(HttpStatus.Found);
				response.Headers["Location"] = _urlBase + UiPaths.FromOldBasePath(path, aRequest.QueryString);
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
			string html;
			try
			{
				html = File.ReadAllText(file, Encoding.UTF8);
			}
			catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
			{
				return new HttpResponseData(HttpStatus.NotFound);
			}
			var response = new HttpResponseData(HttpStatus.OK) { ContentType = "text/html; charset=utf-8", Body = Encoding.UTF8.GetBytes(Rewrite(html)) };
			response.Headers["Cache-Control"] = "no-cache";
			return response;
		}

		/// <summary>
		/// The index.html with the URL base in its &lt;base href&gt; (added after &lt;head&gt; if it has
		/// none and there is a URL base) and the instance name as its title, if it is not the default.
		/// </summary>
		public string Rewrite(string aHtml)
		{
			string html = aHtml;
			// the URL base has letters, digits and - . _ ~ only: nothing to escape
			string baseTag = "<base href=\"" + _urlBase + "/\" />";
			if (BaseTag.IsMatch(html))
			{
				html = BaseTag.Replace(html, baseTag, 1);
			}
			else if (_urlBase.Length > 0)
			{
				var head = HeadTag.Match(html);
				int at = head.Success ? head.Index + head.Length : 0;
				if (!head.Success && html.TrimStart().StartsWith("<!doctype", StringComparison.OrdinalIgnoreCase))
				{
					at = html.IndexOf('>') + 1;
				}
				html = html.Insert(at, baseTag);
			}
			if (_instanceName != HostOptions.DefaultInstanceName)
			{
				// an evaluator: the encoded name (&#39;) would otherwise be read as $-substitutions
				string title = "<title>" + WebUtility.HtmlEncode(_instanceName) + "</title>";
				html = TitleTag.Replace(html, m => title, 1);
			}
			return html;
		}
	}
}
