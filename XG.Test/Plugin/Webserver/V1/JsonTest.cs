//
//  JsonTest.cs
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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class JsonTest
	{
		static readonly DateTime Time = new DateTime(2026, 12, 19, 10, 30, 0, DateTimeKind.Utc);

		[Test]
		public void CamelCaseIsoDatesAndEnumNames()
		{
			var guid = Guid.NewGuid();
			var json = (JObject)Json.Parse(Json.Serialize(new BotResource
			{
				Guid = guid,
				Name = "[XG]Bot",
				State = Bot.States.Waiting,
				LastContact = Time,
				QueuePosition = 3
			}));

			Assert.AreEqual(guid.ToString("D"), (string)json["guid"]);
			Assert.AreEqual("[XG]Bot", (string)json["name"]);
			Assert.AreEqual("waiting", (string)json["state"]);
			Assert.AreEqual("2026-12-19T10:30:00Z", (string)json["lastContact"]);
			Assert.AreEqual(JTokenType.Null, json["lastMessageTime"].Type);
			Assert.AreEqual(3, (int)json["queuePosition"]);
			Assert.IsNull(json["Name"]);
			Assert.IsNull(json["QueuePosition"]);

			json = (JObject)Json.Parse(Json.Serialize(new ServerResource { ErrorCode = SocketErrorCode.ConnectionRefused }));
			Assert.AreEqual("connectionRefused", (string)json["errorCode"]);
			Assert.AreEqual("packetCompleted", (string)((JObject)Json.Parse(Json.Serialize(new NotificationResource { Type = Notification.Types.PacketCompleted })))["type"]);
		}

		[Test]
		public void HubMessagesKeepTheirJsonUnderSignalRSettings()
		{
			// what Startup registers for SignalR
			var signalR = new JsonSerializerSettings
			{
				DateFormatHandling = DateFormatHandling.MicrosoftDateFormat,
				DateParseHandling = DateParseHandling.DateTime,
				DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind
			};
			signalR.Converters.Add(new XG.Plugin.Webserver.DoubleConverter());

			var resource = Json.ToJObject(new NotificationResource { Type = Notification.Types.FileCompleted, Time = Time, ObjectName1 = "Some.File.mkv" });
			var packet = Json.ToJObject(new PacketResource { Progress = 12.5, LastUpdated = Time });
			string text = JsonConvert.SerializeObject(new JObject { { "a", resource }, { "b", packet } }, signalR);

			StringAssert.Contains("\"time\":\"2026-12-19T10:30:00Z\"", text);
			StringAssert.Contains("\"type\":\"fileCompleted\"", text);
			StringAssert.Contains("\"objectName1\":\"Some.File.mkv\"", text);
			StringAssert.Contains("\"lastUpdated\":\"2026-12-19T10:30:00Z\"", text);
			StringAssert.Contains("\"progress\":12.5", text);
			Assert.IsFalse(text.Contains("Date("), text);
		}

		[Test]
		public void LocalAndNeverDates()
		{
			Assert.IsNull(Json.Utc(DateTime.MinValue));
			Assert.IsNull(Json.Utc(DateTime.MinValue.ToUniversalTime()));
			Assert.IsNull(Json.Utc((DateTime?)null));

			var local = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Local);
			Assert.AreEqual(local.ToUniversalTime(), Json.Utc(local).Value);
			Assert.AreEqual(DateTimeKind.Utc, Json.Utc(local).Value.Kind);
			// what 3.3 kept, imported by 3.4: a local time without its kind
			Assert.AreEqual(local.ToUniversalTime(), Json.Utc(new DateTime(local.Ticks, DateTimeKind.Unspecified)).Value);
			Assert.AreEqual(Time, Json.Utc(Time).Value);
		}

		[Test]
		public void ParseKeepsDateStringsAndRefusesTrailingText()
		{
			var json = (JObject)Json.Parse("{\"a\":\"2026-12-19T10:30:00Z\"}");
			Assert.AreEqual(JTokenType.String, json["a"].Type);
			Assert.Catch<JsonException>(() => Json.Parse("{} x"));
			Assert.Catch<JsonException>(() => Json.Parse("{\"a\":"));
			Assert.Catch<JsonException>(() => Json.Parse(""));
		}

		[Test]
		public void ListsAreArrays()
		{
			var text = Json.Serialize(new List<SearchResource> { new SearchResource { Name = "some show", Size = 5 } });
			StringAssert.StartsWith("[{\"guid\":", text);
			StringAssert.Contains("\"name\":\"some show\",\"size\":5", text);
		}
	}
}
