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

using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using XG.Plugin.Webserver;

namespace XG.Test.Plugin.Webserver
{
	[TestFixture]
	public class FrameGuardTest
	{
		[Test]
		public void ForbidsFramingBeforeTheAnswer()
		{
			var context = new DefaultHttpContext();
			var headers = context.Response.Headers;
			string seenByNext = null;
			var app = FrameGuard.Middleware(aContext =>
			{
				// what the routes or SignalR find when they answer
				seenByNext = headers.ContainsKey("X-Frame-Options") ? headers["X-Frame-Options"].ToString() : null;
				headers["Content-Type"] = "text/html";
				return Task.CompletedTask;
			});

			app(context).Wait();

			Assert.AreEqual("DENY", seenByNext);
			Assert.AreEqual(new[] { "DENY" }, headers["X-Frame-Options"].ToArray());
			Assert.AreEqual(new[] { "frame-ancestors 'none'" }, headers["Content-Security-Policy"].ToArray());
			Assert.AreEqual(new[] { "text/html" }, headers["Content-Type"].ToArray());
		}
	}
}
