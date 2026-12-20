//
//  HubJson.cs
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

using System.Text.Json;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The JSON of the hub's messages: written by Json.NET with the settings SignalR 2 had, then
	/// handed to SignalR's own JSON protocol as it is.
	/// </summary>
	public static class HubJson
	{
		public static JsonSerializerSettings Settings()
		{
			var settings = new JsonSerializerSettings
			{
				DateFormatHandling = DateFormatHandling.MicrosoftDateFormat,
				DateParseHandling = DateParseHandling.DateTime,
				DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind
			};
			settings.Converters.Add(new DoubleConverter());
			return settings;
		}

		static readonly JsonSerializerSettings Current = Settings();

		public static string Text(JObject aMessage)
		{
			return JsonConvert.SerializeObject(aMessage, Current);
		}

		/// <summary>
		/// The message as System.Text.Json writes it: the same text.
		/// </summary>
		public static JsonElement ToElement(JObject aMessage)
		{
			using (var document = JsonDocument.Parse(Text(aMessage)))
			{
				return document.RootElement.Clone();
			}
		}
	}
}
