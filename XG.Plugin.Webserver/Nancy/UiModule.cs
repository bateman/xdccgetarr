//
//  UiModule.cs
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
using Nancy;
using XG.Plugin.Webserver.Http;
using Nancy.Conventions;
using XG.Plugin.Webserver.Ui;

namespace XG.Plugin.Webserver.Nancy
{
	// The web interface on Nancy: its files come from the static convention (Files),
	// every other path from UiHandler.
	public class UiModule : NancyModule
	{
		public const string Folder = UiHandler.Folder;

		static readonly Func<NancyContext, string, Response> UiFolder = StaticContentConventionBuilder.AddDirectory("/", Folder);

		static readonly UiHandler Handler = new UiHandler();

		public UiModule()
		{
			Get["/"] = _ => NancyHttp.ToNancy(Handler.Index());
			// only the path and the query: a page never needs the body
			Get["/{path*}"] = _ => NancyHttp.ToNancy(Handler.Page(new HttpRequestData { Method = Request.Method, Path = Request.Path ?? "", QueryString = Request.Url.Query ?? "" }));
		}

		/// <summary>
		/// The files of the UI, for CustomBootstrapper's static convention.
		/// </summary>
		public static Response Files(NancyContext aContext, string aRootPath)
		{
			return UiPaths.MayBeFile(aContext.Request.Path ?? "") ? UiFolder(aContext, aRootPath) : null;
		}
	}
}
