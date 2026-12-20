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
		// SHA-256 of "salt" + "xgisgreat" + "salt"
		const string Hash = "5b78064319300e59600c208a24c611db167ab35bee1fcbbe54f3a6d994f0aff8";

		[Test]
		public void NewSaltTest()
		{
			// as long as the salt was before, so cookies look the same; never the same twice
			string salt = Auth.NewSalt();
			StringAssert.IsMatch("^[0-9a-f]{64}$", salt);
			Assert.AreNotEqual(salt, Auth.NewSalt());
		}

		[Test]
		public void HashIsTheOneOfTheOldWebInterface()
		{
			Assert.AreEqual(Hash, Auth.HashPassword("salt", "xgisgreat"));
			Assert.AreNotEqual(Hash, Auth.HashPassword("salt", "xgisgreat "));
		}

		[Test]
		public void LoginAndAuthNeedNoCookie()
		{
			Assert.AreEqual(Access.Allowed, Auth.Decide("POST", "/login", null, Hash, null));
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/auth", null, Hash, null));
			Assert.AreEqual(Access.Allowed, Auth.Decide("get", "/auth/", null, Hash, null));
		}

		[Test]
		public void EverythingElseNeedsTheCookie()
		{
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", null, Hash, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", "", Hash, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", Hash.ToUpperInvariant(), Hash, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/config", Hash.Substring(1), Hash, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("PUT", "/servers/1", null, Hash, "XMLHttpRequest"));
			// only a POST logs in, only a GET asks
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/login", null, Hash, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("POST", "/auth", null, Hash, "XMLHttpRequest"));
			// before the webserver set its hash nobody is logged in
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", null, null, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", "", "", null));

			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/servers", Hash, Hash, "XMLHttpRequest"));
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/packets", Hash, Hash, "XMLHttpRequest"));
		}

		[Test]
		public void EveryRouteButLoginNeedsTheRequestedWithHeader()
		{
			// reads too: the release search starts IRC and xdcc.eu traffic, and the old web
			// interface's cookie has no SameSite, so an <img> on another site may carry it
			foreach (string method in new[] { "GET", "HEAD", "POST", "PUT", "DELETE", "PATCH" })
			{
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide(method, "/servers", Hash, Hash, null), method);
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide(method, "/servers", Hash, Hash, " "), method);
				Assert.AreEqual(Access.Allowed, Auth.Decide(method, "/servers", Hash, Hash, "XMLHttpRequest"), method);
			}
			Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("GET", "/release", Hash, Hash, null));
			// clearing the events, as every other change
			Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("DELETE", "/notifications", Hash, Hash, null));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("DELETE", "/notifications", null, Hash, "XMLHttpRequest"));
			Assert.AreEqual(Access.Allowed, Auth.Decide("DELETE", "/notifications", Hash, Hash, "XMLHttpRequest"));
			// the health and disk space of the status page, as every other read
			foreach (string path in new[] { "/health", "/diskspace" })
			{
				Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", path, null, Hash, "XMLHttpRequest"), path);
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("GET", path, Hash, Hash, null), path);
				Assert.AreEqual(Access.Allowed, Auth.Decide("GET", path, Hash, Hash, "XMLHttpRequest"), path);
			}
			// the login and /auth are the only routes without it
			Assert.AreEqual(Access.Allowed, Auth.Decide("POST", "/login", null, Hash, null));
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/auth", Hash, Hash, null));
			// the logout needs no valid cookie, but the header
			Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("POST", "/logout", null, Hash, null));
			Assert.AreEqual(Access.Allowed, Auth.Decide("POST", "/logout", null, Hash, "1"));
		}

		[Test]
		public void FixedTimeEquals()
		{
			Assert.IsTrue(Auth.FixedTimeEquals(Hash, string.Copy(Hash)));
			Assert.IsFalse(Auth.FixedTimeEquals(Hash, Hash.Substring(0, 63) + "0"));
			Assert.IsFalse(Auth.FixedTimeEquals(Hash, Hash + "0"));
			Assert.IsFalse(Auth.FixedTimeEquals(Hash, null));
			Assert.IsFalse(Auth.FixedTimeEquals(null, Hash));
			Assert.IsTrue(Auth.IsLoggedIn(Hash, Hash));
			Assert.IsFalse(Auth.IsLoggedIn("", ""));
		}

		[Test]
		public void LoginCookie()
		{
			string cookie = Auth.LoginCookie(Hash, null);
			StringAssert.StartsWith("xg.password=" + Hash + ";", cookie);
			StringAssert.Contains("; Path=/;", cookie);
			StringAssert.Contains("; HttpOnly;", cookie);
			StringAssert.Contains("; SameSite=Strict;", cookie);
			StringAssert.Contains("; Max-Age=1814400", cookie);
			Assert.IsFalse(cookie.Contains("Secure"), cookie);
			Assert.IsFalse(Auth.LoginCookie(Hash, "http").Contains("Secure"));

			// Secure only when the browser talked TLS to the proxy in front of XG
			StringAssert.EndsWith("; Secure", Auth.LoginCookie(Hash, "https"));
			StringAssert.EndsWith("; Secure", Auth.LoginCookie(Hash, "HTTPS, http"));
			Assert.IsFalse(Auth.LoginCookie(Hash, "http, https").Contains("Secure"));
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
