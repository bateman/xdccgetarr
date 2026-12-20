//
//  Json.cs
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
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The JSON of the web API v1 and its hub messages: camelCase names, ISO 8601 UTC dates and
	/// enums as camelCase strings. Only v1 uses it; /api/1.0 and the old hubs keep their settings.
	/// </summary>
	public static class Json
	{
		public static readonly JsonSerializerSettings Settings = CreateSettings();

		static JsonSerializerSettings CreateSettings()
		{
			var settings = new JsonSerializerSettings
			{
				ContractResolver = new CamelCasePropertyNamesContractResolver(),
				DateFormatHandling = DateFormatHandling.IsoDateFormat,
				DateTimeZoneHandling = DateTimeZoneHandling.Utc,
				DateParseHandling = DateParseHandling.None,
				NullValueHandling = NullValueHandling.Include
			};
			settings.Converters.Add(new StringEnumConverter(new CamelCaseNamingStrategy()));
			return settings;
		}

		public static string Serialize(object aObject)
		{
			return JsonConvert.SerializeObject(aObject, Settings);
		}

		/// <summary>
		/// The object as a JObject whose dates are already ISO strings, so that whatever serializer
		/// writes it later (SignalR's has other settings) sends exactly the v1 JSON.
		/// </summary>
		public static JObject ToJObject(object aObject)
		{
			return (JObject)Parse(Serialize(aObject));
		}

		/// <summary>
		/// Parses without turning date strings into dates.
		/// </summary>
		public static JToken Parse(string aJson)
		{
			using (var reader = new JsonTextReader(new StringReader(aJson)) { DateParseHandling = DateParseHandling.None })
			{
				var token = JToken.ReadFrom(reader);
				// anything after the value is an error too
				if (reader.Read() && reader.TokenType != JsonToken.Comment)
				{
					throw new JsonReaderException("Additional text after the JSON value");
				}
				return token;
			}
		}

		/// <summary>
		/// XG keeps local times (DateTime.Now) and dates that never happened as DateTime.MinValue:
		/// the first become UTC, the second null.
		/// </summary>
		public static DateTime? Utc(DateTime aDate)
		{
			if (aDate.Year < 2000)
			{
				return null;
			}
			switch (aDate.Kind)
			{
				case DateTimeKind.Utc:
					return aDate;
				case DateTimeKind.Local:
					return aDate.ToUniversalTime();
				default:
					// local times without their kind: those of XG 3.3, which 3.4 imported as they were
					return DateTime.SpecifyKind(aDate, DateTimeKind.Local).ToUniversalTime();
			}
		}

		public static DateTime? Utc(DateTime? aDate)
		{
			return aDate.HasValue ? Utc(aDate.Value) : null;
		}
	}
}
