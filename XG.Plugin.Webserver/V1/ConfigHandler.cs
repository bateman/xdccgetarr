//
//  ConfigHandler.cs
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

using System.Collections.Generic;
using XG.Config.Properties;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The settings and the file handlers.
	/// </summary>
	public class ConfigHandler : V1Handler
	{
		public ConfigHandler(WebState aState) : base(aState) {}

		public HttpResponseData GetConfig(HttpRequestData aRequest)
		{
			return Ok(ConfigResource.From(State.Settings));
		}

		public HttpResponseData UpdateConfig(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var update = ConfigUpdate.Parse(body, errors);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var settings = State.Settings;
			update.ApplyTo(settings);
			settings.SaveOrUndo();
			Log.Info("UpdateConfig() saved the settings");
			return Ok(ConfigResource.From(settings));
		}

		// commands XG runs: behind the login and the CSRF header, as every other change
		public HttpResponseData UpdateFileHandlers(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var handlers = errors.Count == 0 ? FileHandlerUpdate.Parse(body, errors) : null;
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var settings = State.Settings;
			settings.SetFileHandlers(handlers);
			settings.SaveOrUndo();
			// who changed what XG runs, for the owner to find later
			Log.Warn("UpdateFileHandlers() " + aRequest.RemoteAddress + " saved " + handlers.Count + " file handlers");
			return Ok(ConfigResource.From(settings));
		}
	}
}
