//
//  AuthTest.cs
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

using NUnit.Framework;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class AuthTest
	{
		// whether the cookie is a valid ticket (WebState.IsLoggedIn, WebCredentialsTest)
		const bool In = true, Out = false;

		[Test]
		public void LoginAndAuthNeedNoCookie()
		{
			Assert.AreEqual(Access.Allowed, Auth.Decide("POST", "/login", Out, "XMLHttpRequest"));
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/auth", Out, null));
			Assert.AreEqual(Access.Allowed, Auth.Decide("get", "/auth/", Out, null));
		}

		[Test]
		public void EverythingElseNeedsTheCookie()
		{
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", Out, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("PUT", "/servers/1", Out, "XMLHttpRequest"));
			// only a POST logs in, only a GET asks
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/login", Out, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("POST", "/auth", Out, "XMLHttpRequest"));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/reset-password", Out, "XMLHttpRequest"));
			// the security settings let it in
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/servers", Out, "XMLHttpRequest", true));

			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/servers", In, "XMLHttpRequest"));
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/packets", In, "XMLHttpRequest"));
		}

		[Test]
		public void EveryRouteButAuthNeedsTheRequestedWithHeader()
		{
			// reads too: the release search starts IRC and xdcc.eu traffic, and the old web
			// interface's cookie has no SameSite, so an <img> on another site may carry it
			foreach (string method in new[] { "GET", "HEAD", "POST", "PUT", "DELETE", "PATCH" })
			{
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide(method, "/servers", In, null), method);
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide(method, "/servers", In, " "), method);
				Assert.AreEqual(Access.Allowed, Auth.Decide(method, "/servers", In, "XMLHttpRequest"), method);
			}
			Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("GET", "/release", In, null));
			// clearing the events, as every other change
			Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("DELETE", "/notifications", In, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("DELETE", "/notifications", Out, "XMLHttpRequest"));
			Assert.AreEqual(Access.Allowed, Auth.Decide("DELETE", "/notifications", In, "XMLHttpRequest"));
			// the health and disk space of the status page, as every other read
			foreach (string path in new[] { "/health", "/diskspace" })
			{
				Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", path, Out, "XMLHttpRequest"), path);
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("GET", path, In, null), path);
				Assert.AreEqual(Access.Allowed, Auth.Decide("GET", path, In, "XMLHttpRequest"), path);
			}
			// /auth is the only route without it
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/auth", In, null));
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/auth", Out, null));
			// the login, the logout and the reset need no valid cookie, but the header: another
			// site's form could otherwise post wrong passwords and lock the browser's address out
			foreach (string path in new[] { "/login", "/logout", "/reset-password", "/reset-password/request" })
			{
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("POST", path, Out, null), path);
				Assert.AreEqual(Access.Allowed, Auth.Decide("POST", path, Out, "1"), path);
			}
		}

		[Test]
		public void FixedTimeEquals()
		{
			string hash = "5b78064319300e59600c208a24c611db167ab35bee1fcbbe54f3a6d994f0aff8";
			Assert.IsTrue(Auth.FixedTimeEquals(hash, new string(hash.ToCharArray())));
			Assert.IsFalse(Auth.FixedTimeEquals(hash, hash.Substring(0, 63) + "0"));
			Assert.IsFalse(Auth.FixedTimeEquals(hash, hash + "0"));
			Assert.IsFalse(Auth.FixedTimeEquals(hash, null));
			Assert.IsFalse(Auth.FixedTimeEquals(null, hash));
		}

		[Test]
		public void LoginCookie()
		{
			const string ticket = "1.2.3.1.abc";
			string cookie = Auth.LoginCookie(ticket, true, null);
			StringAssert.StartsWith("xg.password=" + ticket + ";", cookie);
			StringAssert.Contains("; Path=/;", cookie);
			StringAssert.Contains("; HttpOnly;", cookie);
			StringAssert.Contains("; SameSite=Strict", cookie);
			// Remember Me: the ticket's 7 days
			StringAssert.EndsWith("; Max-Age=604800", cookie);
			Assert.IsFalse(cookie.Contains("Secure"), cookie);
			Assert.IsFalse(Auth.LoginCookie(ticket, true, "http").Contains("Secure"));
			// without it, one of the browser's session
			Assert.AreEqual("xg.password=" + ticket + "; Path=/; HttpOnly; SameSite=Strict", Auth.LoginCookie(ticket, false, null));

			// Secure only when the browser talked TLS to the proxy in front of XG
			StringAssert.EndsWith("; Secure", Auth.LoginCookie(ticket, true, "https"));
			StringAssert.EndsWith("; Secure", Auth.LoginCookie(ticket, false, "HTTPS, http"));
			Assert.IsFalse(Auth.LoginCookie(ticket, true, "http, https").Contains("Secure"));
		}

		[Test]
		public void LogoutCookie()
		{
			string cookie = Auth.LogoutCookie(null);
			StringAssert.StartsWith("xg.password=;", cookie);
			StringAssert.Contains("; Max-Age=0", cookie);
			StringAssert.Contains("; HttpOnly;", cookie);
			StringAssert.Contains("; SameSite=Strict;", cookie);
			StringAssert.EndsWith("; Secure", Auth.LogoutCookie("https"));
		}
	}
}
