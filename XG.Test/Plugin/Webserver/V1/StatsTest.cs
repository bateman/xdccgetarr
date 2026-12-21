//
//  StatsTest.cs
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
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using XG.DB;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class StatsTest
	{
		static readonly DateTime Now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

		static string Parse(string aFrom, string aTo, out DateTime aFromTime, out DateTime aToTime)
		{
			return Stats.ParseRange(aFrom, aTo, Now, out aFromTime, out aToTime);
		}

		[Test]
		public void WithoutRangeTheLastDay()
		{
			DateTime from, to;
			Assert.IsNull(Parse(null, null, out from, out to));
			Assert.AreEqual(Now, to);
			Assert.AreEqual(Now.AddDays(-1), from);
		}

		[Test]
		public void UnixSecondsAndIsoDates()
		{
			DateTime from, to;
			// 2026-12-13T12:00:00Z
			Assert.IsNull(Parse("1797163200", "2026-12-20T12:00:00Z", out from, out to));
			Assert.AreEqual(new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc), from);
			Assert.AreEqual(DateTimeKind.Utc, from.Kind);
			Assert.AreEqual(Now, to);
			Assert.AreEqual(DateTimeKind.Utc, to.Kind);

			// without a zone it is UTC, with one it is turned into UTC
			Assert.IsNull(Parse("2026-12-20T10:00:00", "2026-12-20T13:00:00+01:00", out from, out to));
			Assert.AreEqual(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc), from);
			Assert.AreEqual(Now, to);
		}

		[Test]
		public void BadValuesAreRefused()
		{
			DateTime from, to;
			Assert.IsNotNull(Parse("yesterday", null, out from, out to));
			Assert.IsNotNull(Parse("May", null, out from, out to));
			Assert.IsNotNull(Parse(null, "-5", out from, out to));
			Assert.IsNotNull(Parse(null, "99999999999999", out from, out to));
			Assert.IsNotNull(Parse("2026-13-40", null, out from, out to));
		}

		[Test]
		public void FromAfterToIsRefused()
		{
			DateTime from, to;
			Assert.IsNotNull(Parse("2026-12-20T12:00:01Z", "2026-12-20T12:00:00Z", out from, out to));
		}

		[Test]
		public void RangeIsCapped()
		{
			DateTime from, to;
			Assert.IsNull(Parse(Now.AddDays(-35).ToString("o"), null, out from, out to));
			Assert.IsNotNull(Parse(Now.AddDays(-35).AddSeconds(-1).ToString("o"), null, out from, out to));
			// before 1970: a 400, not a range that can not be computed
			Assert.IsNotNull(Parse(null, "0001-01-01", out from, out to));
			Assert.IsNotNull(Parse("0", null, out from, out to));
		}

		[Test]
		public void SamplesAsJson()
		{
			var server = Guid.NewGuid();
			var snapshot = new Snapshot { Time = Now, BytesReceived = 3000000, BotsOnline = 12, Packets = 3456 };
			snapshot.Networks.Add(new NetworkSnapshot { Server = server, Name = "irc.test", Connected = true });
			var resource = Stats.Create(new List<Snapshot> { snapshot }, Now.AddDays(-1), Now, Now.AddDays(-3));

			var json = Json.ToJObject(resource);
			Assert.AreEqual(300, (int)json["intervalSeconds"]);
			Assert.AreEqual("2026-12-17T12:00:00Z", (string)json["firstSample"]);
			Assert.AreEqual("2026-12-19T12:00:00Z", (string)json["from"]);
			var sample = (JObject)json["samples"][0];
			Assert.AreEqual("2026-12-20T12:00:00Z", (string)sample["time"]);
			Assert.AreEqual(3000000, (long)sample["bytesReceived"]);
			Assert.AreEqual(12, (int)sample["botsOnline"]);
			Assert.AreEqual(3456, (int)sample["packets"]);
			var network = (JObject)sample["networks"][0];
			Assert.AreEqual(server.ToString(), (string)network["guid"]);
			Assert.AreEqual("irc.test", (string)network["name"]);
			Assert.AreEqual(true, (bool)network["connected"]);
		}

		[Test]
		public void NoSamples()
		{
			var resource = Stats.Create(new List<Snapshot>(), Now.AddDays(-1), Now);
			Assert.AreEqual(0, resource.Samples.Count);
			// none ever: the page draws no XG off
			Assert.AreEqual(JTokenType.Null, Json.ToJObject(resource)["firstSample"].Type);
		}
	}
}
