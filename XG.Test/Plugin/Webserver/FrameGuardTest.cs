//
//  FrameGuardTest.cs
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
using System.Threading.Tasks;
using NUnit.Framework;
using XG.Plugin.Webserver;

namespace XG.Test.Plugin.Webserver
{
	[TestFixture]
	public class FrameGuardTest
	{
		static IDictionary<string, object> Request(IDictionary<string, string[]> aResponseHeaders)
		{
			return new Dictionary<string, object> { { "owin.ResponseHeaders", aResponseHeaders } };
		}

		[Test]
		public void ForbidsFramingBeforeTheAnswer()
		{
			var headers = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
			string[] seenByNext = null;
			var app = FrameGuard.Middleware(aEnvironment =>
			{
				// what Nancy or SignalR find when they answer
				seenByNext = headers.ContainsKey("X-Frame-Options") ? headers["X-Frame-Options"] : null;
				headers["Content-Type"] = new[] { "text/html" };
				return Task.FromResult(0);
			});

			app(Request(headers)).Wait();

			Assert.AreEqual(new[] { "DENY" }, seenByNext);
			Assert.AreEqual(new[] { "DENY" }, headers["X-Frame-Options"]);
			Assert.AreEqual(new[] { "frame-ancestors 'none'" }, headers["Content-Security-Policy"]);
			Assert.AreEqual(new[] { "text/html" }, headers["Content-Type"]);
		}
	}
}
