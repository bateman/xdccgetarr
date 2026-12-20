//
//  HubOriginTest.cs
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

using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// The hub refuses a page of another origin: SameSite=Strict sends the cookie from every host of
	/// the same site, and SignalR takes a WebSocket without negotiate.
	/// </summary>
	[TestFixture]
	public class HubOriginTest
	{
		static HttpRequest Request(string aHost, string aOrigin)
		{
			var context = new DefaultHttpContext();
			context.Request.Host = new HostString(aHost);
			if (aOrigin != null)
			{
				context.Request.Headers.Origin = aOrigin;
			}
			return context.Request;
		}

		[Test]
		public void SameOriginOrNoneIsLetIn()
		{
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan:5556", null)), Is.True);
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan:5556", "http://xg.home.lan:5556")), Is.True);
			Assert.That(HubAuthorize.SameOrigin(Request("XG.home.lan:5556", "http://xg.HOME.lan:5556")), Is.True);
			// the default port, written or not
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan", "https://xg.home.lan")), Is.True);
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan:443", "https://xg.home.lan")), Is.True);
		}

		[Test]
		public void AnotherOriginIsRefused()
		{
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan:5556", "http://evil.home.lan:5556")), Is.False);
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan:5556", "http://xg.home.lan:8080")), Is.False);
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan:5556", "null")), Is.False);
			Assert.That(HubAuthorize.SameOrigin(Request("xg.home.lan:5556", "not a url")), Is.False);
		}
	}
}
