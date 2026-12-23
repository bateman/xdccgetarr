//
//  V1RouterTest.cs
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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Webserver;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.V1;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// The web API v1 through its router, without Nancy: what the browser sends, what it gets.
	/// The router matches the routes itself here (Dispatch), as the Kestrel host of PR 14 will; on
	/// Nancy today, Nancy matches them and calls Invoke, so the matching cases test the router only.
	/// </summary>
	public abstract class V1RouterFixture
	{
		// the login cookie of xdccgetarr and xgisgreat
		protected static readonly string Hash = TestCredentials.Cookie;

		protected WebState State;
		protected V1Router Router;
		protected List<TimeSpan> Delays;

		// what a change saves goes to the tests' xg.config: put back, for the next test's new Settings()
		XgConfigSnapshot _config;

		[SetUp]
		public void SetUpRouter()
		{
			_config = new XgConfigSnapshot();
			State = new WebState
			{
				Servers = new Servers(),
				Files = new Files(),
				Searches = new Searches(),
				ApiKeys = new ApiKeys(),
				Notifications = new Notifications(),
				// one of its own; what it saves is put back after the test
				Settings = new Settings(),
				Credentials = TestCredentials.Of(),
				StartTime = DateTime.UtcNow
			};
			Delays = new List<TimeSpan>();
			Router = new V1Router(State);
			Router.Delay = aDelay =>
			{
				Delays.Add(aDelay);
				return Task.FromResult(0);
			};
		}

		[TearDown]
		public void PutBackXgConfig()
		{
			_config.Dispose();
		}

		/// <summary>
		/// A request of the logged in UI: the cookie and the X-Requested-With header.
		/// </summary>
		protected static HttpRequestData Request(string aMethod, string aPathAndQuery, string aBody = null, bool aLoggedIn = true, bool aRequestedWith = true)
		{
			string path = aPathAndQuery;
			string query = "";
			int question = aPathAndQuery.IndexOf('?');
			if (question >= 0)
			{
				path = aPathAndQuery.Substring(0, question);
				query = aPathAndQuery.Substring(question + 1);
			}
			var request = new HttpRequestData { Method = aMethod, Path = path, QueryString = query, RemoteAddress = "192.0.2.1" };
			foreach (string pair in query.Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
			{
				int equals = pair.IndexOf('=');
				request.Query[equals < 0 ? pair : pair.Substring(0, equals)] = equals < 0 ? "" : Uri.UnescapeDataString(pair.Substring(equals + 1));
			}
			if (aBody != null)
			{
				request.Body = Encoding.UTF8.GetBytes(aBody);
			}
			if (aLoggedIn)
			{
				request.Cookies[Auth.CookieName] = Hash;
			}
			if (aRequestedWith)
			{
				request.Headers["X-Requested-With"] = "XMLHttpRequest";
			}
			return request;
		}

		/// <summary>the ticket a response sets as the login cookie, null without one</summary>
		protected static string TicketOf(HttpResponseData aResponse)
		{
			var cookie = aResponse.SetCookies.SingleOrDefault(c => c.StartsWith(Auth.CookieName + "=", StringComparison.Ordinal));
			return cookie == null ? null : cookie.Substring(Auth.CookieName.Length + 1).Split(';')[0];
		}

		/// <summary>a request with a ticket of the credentials XG has now</summary>
		protected HttpRequestData Current(string aMethod, string aPath, string aBody = null)
		{
			var request = Request(aMethod, aPath, aBody);
			request.Cookies[Auth.CookieName] = State.Credentials.IssueTicket(State.Clock(), true);
			return request;
		}

		protected HttpResponseData Send(HttpRequestData aRequest)
		{
			return Router.Dispatch(aRequest).Result;
		}

		protected HttpResponseData Send(string aMethod, string aPathAndQuery, string aBody = null)
		{
			var response = Send(Request(aMethod, aPathAndQuery, aBody));
			Assert.IsNotNull(response, aMethod + " " + aPathAndQuery + " has no route");
			return response;
		}

		protected static JToken Body(HttpResponseData aResponse)
		{
			Assert.AreEqual("application/json; charset=utf-8", aResponse.ContentType);
			return Json.Parse(aResponse.BodyText());
		}

		protected static void AssertError(HttpResponseData aResponse, int aStatus, string aMessage)
		{
			Assert.AreEqual(aStatus, aResponse.StatusCode, aResponse.BodyText());
			Assert.AreEqual(aMessage, (string)Body(aResponse)["message"]);
		}
	}

	[TestFixture]
	public class V1RouterTest : V1RouterFixture
	{
		[Test]
		public void TheRoutesAreTheOnesOfTheModule()
		{
			var expected = new[]
			{
				"POST /login", "POST /logout", "GET /auth", "POST /reset-password/request", "POST /reset-password",
				"GET /system/status", "GET /health", "GET /diskspace", "GET /stats",
				"GET /system/task", "GET /system/task/{id}", "GET /command", "GET /command/{id}", "POST /command",
				"GET /system/backup", "POST /system/backup", "POST /system/backup/restore/upload", "POST /system/backup/restore/{id}",
				"GET /system/backup/{id}/file", "DELETE /system/backup/{id}",
				"GET /log/file", "GET /log/file/{filename}", "DELETE /log/file",
				"GET /servers", "POST /servers", "PUT /servers/{guid}", "DELETE /servers/{guid}",
				"GET /channels", "POST /channels", "PUT /channels/{guid}", "DELETE /channels/{guid}",
				"GET /bots",
				"GET /packets", "PUT /packets/{guid}",
				"GET /files", "DELETE /files/{guid}",
				"GET /history", "DELETE /history",
				"GET /searches", "POST /searches", "PUT /searches/{guid}", "DELETE /searches/{guid}",
				"GET /apikeys", "POST /apikeys", "PUT /apikeys/{id}", "DELETE /apikeys/{id}",
				"GET /networks",
				"GET /notifications", "DELETE /notifications",
				"GET /notification", "GET /notification/schema", "POST /notification", "POST /notification/test", "PUT /notification/{id}", "DELETE /notification/{id}",
				"GET /config", "PUT /config", "PUT /config/filehandlers", "PUT /password",
				"GET /release", "POST /release"
			};
			CollectionAssert.AreEqual(expected, Router.Routes.Select(r => r.Method + " " + r.Pattern).ToArray());
		}

		[Test]
		public void WithoutTheCookieIs401()
		{
			foreach (var request in new[] { Request("GET", "/api/v1/servers", null, false), Request("POST", "/api/v1/servers", "{\"name\":\"irc.test\"}", false), Request("PUT", "/api/v1/password", "{}", false) })
			{
				AssertError(Send(request), HttpStatus.Unauthorized, "Not logged in");
			}
			var wrong = Request("GET", "/api/v1/servers");
			wrong.Cookies[Auth.CookieName] = Hash.ToUpperInvariant();
			AssertError(Send(wrong), HttpStatus.Unauthorized, "Not logged in");
			CollectionAssert.IsEmpty(State.Servers.All);
		}

		[Test]
		public void WithoutTheRequestedWithHeaderIs403()
		{
			foreach (string method in new[] { "GET", "POST" })
			{
				AssertError(Send(Request(method, "/api/v1/servers", "{\"name\":\"irc.test\"}", true, false)), HttpStatus.Forbidden, "Writes need the X-Requested-With header");
			}
			CollectionAssert.IsEmpty(State.Servers.All);
		}

		[Test]
		public void LoginSetsTheCookie()
		{
			var response = Send(Request("POST", "/api/v1/login", "{\"username\":\"xdccgetarr\",\"password\":\"xgisgreat\"}", false));
			Assert.AreEqual(HttpStatus.NoContent, response.StatusCode);
			Assert.IsNull(response.Body);
			Assert.AreEqual(1, response.SetCookies.Count);
			// without Remember Me, a cookie of the browser's session
			StringAssert.IsMatch("^xg\\.password=2\\.[0-9a-f]{32}\\.[0-9]+\\.[0-9]+\\.0\\.[0-9a-f]{64}; Path=/; HttpOnly; SameSite=Strict$", response.SetCookies[0]);
			Assert.IsTrue(State.IsLoggedIn(TicketOf(response)));
			CollectionAssert.IsEmpty(Delays);
			// with it, one of 7 days
			var remembered = Send(Request("POST", "/api/v1/login", "{\"username\":\"xdccgetarr\",\"password\":\"xgisgreat\",\"rememberMe\":true}", false));
			StringAssert.EndsWith("; Max-Age=604800", remembered.SetCookies.Single());
			Assert.AreEqual("1", TicketOf(remembered).Split('.')[4]);
			// two logins of the same second are two: each has its own id
			Assert.AreNotEqual(TicketOf(response), TicketOf(Send(Request("POST", "/api/v1/login", "{\"username\":\"xdccgetarr\",\"password\":\"xgisgreat\"}", false))));

			// the username in any case, as Sonarr's
			Assert.AreEqual(HttpStatus.NoContent, Send(Request("POST", "/api/v1/login", "{\"username\":\"XdccGetarr\",\"password\":\"xgisgreat\"}", false)).StatusCode);

			// behind a TLS proxy the cookie is Secure
			var proxied = Request("POST", "/api/v1/login", "{\"username\":\"xdccgetarr\",\"password\":\"xgisgreat\"}", false);
			proxied.Headers["X-Forwarded-Proto"] = "https";
			StringAssert.EndsWith("; Secure", Send(proxied).SetCookies[0]);
		}

		[Test]
		public void AWrongUsernameOrPasswordWaits()
		{
			foreach (string body in new[]
			{
				"{\"username\":\"xdccgetarr\",\"password\":\"xgisgreat \"}",
				"{\"username\":\"xdccgetarr\",\"password\":\"XGISGREAT\"}",
				"{\"username\":\"admin\",\"password\":\"xgisgreat\"}",
				"{\"username\":\"xdccgetarr \",\"password\":\"xgisgreat\"}",
				"{\"username\":\"\",\"password\":\"xgisgreat\"}",
				"{\"username\":\"xdccgetarr\",\"password\":\"\"}"
			})
			{
				Delays.Clear();
				// the lockout is LockoutTest's
				State.Lockout.RecordSuccess("192.0.2.1");
				var response = Send(Request("POST", "/api/v1/login", body, false));
				// Sonarr's words: neither is named
				AssertError(response, HttpStatus.Unauthorized, "Incorrect Username or Password");
				CollectionAssert.IsEmpty(response.SetCookies, body);
				CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, Delays, body);
			}

			Delays.Clear();
			foreach (string body in new[] { "{}", "{\"password\":", "{\"password\":\"xgisgreat\"}", "{\"username\":\"xdccgetarr\"}" })
			{
				AssertError(Send(Request("POST", "/api/v1/login", body, false)), HttpStatus.BadRequest, "username and password are required");
			}
			CollectionAssert.IsEmpty(Delays);
		}

		[Test]
		public void LogoutClearsTheCookieAlsoWithoutOne()
		{
			var response = Send(Request("POST", "/api/v1/logout", null, false, true));
			Assert.AreEqual(HttpStatus.NoContent, response.StatusCode);
			StringAssert.StartsWith("xg.password=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0", response.SetCookies[0]);
		}

		[Test]
		public void AuthTellsWhetherTheBrowserIsLoggedIn()
		{
			Assert.IsFalse((bool)Body(Send(Request("GET", "/api/v1/auth", null, false, false)))["loggedIn"]);
			Assert.IsTrue((bool)Body(Send(Request("GET", "/api/v1/auth", null, true, false)))["loggedIn"]);
		}

		[Test]
		public void APasswordChangeWithAWrongCurrentOneWaits()
		{
			State.Settings.Password = "";
			var response = Send("PUT", "/api/v1/password", "{\"currentPassword\":\"wrong\",\"newPassword\":\"new\"}");
			AssertError(response, HttpStatus.BadRequest, PasswordChange.WrongCurrent);
			CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, Delays);
			Assert.AreEqual("", State.Settings.Password);
			Assert.IsTrue(State.IsLoggedIn(Hash));
			AssertError(Send("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\"}"), HttpStatus.BadRequest, "newPassword must not be empty");
		}

		[Test]
		public void AnUnknownRouteIsNoneOfTheApi()
		{
			// the host answers those (Nancy and UiHandler with a 404), without asking for the login
			foreach (var request in new[]
			{
				Request("GET", "/api/v1/nonexistent", null, false, false),
				Request("GET", "/api/v1/servers/x/y"),
				Request("PATCH", "/api/v1/servers"),
				Request("GET", "/api/v1x/servers"),
				Request("GET", "/api/1.0/servers"),
				Request("GET", "/servers")
			})
			{
				Assert.IsNull(Send(request), request.Method + " " + request.Path);
			}
		}

		[Test]
		public void CaseAndATrailingSlashDoNotMatter()
		{
			Assert.AreEqual(HttpStatus.OK, Send("GET", "/API/V1/Servers/").StatusCode);
			Assert.AreEqual(HttpStatus.OK, Send("HEAD", "/api/v1/servers").StatusCode);
		}

		[Test]
		public void WhatAHandlerThrowsIs500()
		{
			State.Servers = null;
			AssertError(Send("GET", "/api/v1/servers"), HttpStatus.InternalServerError, "Internal error");
		}

		[Test]
		public void ABodyMustBeASmallJsonObject()
		{
			AssertError(Send("POST", "/api/v1/servers", "{\"name\":"), HttpStatus.BadRequest, "The body is not valid JSON");
			AssertError(Send("POST", "/api/v1/servers", "[]"), HttpStatus.BadRequest, "The body must be a JSON object");
			AssertError(Send("POST", "/api/v1/servers", "{\"name\":\"" + new string('a', V1Handler.MaxBodyBytes) + "\"}"), HttpStatus.BadRequest, "The body is too large");
			CollectionAssert.IsEmpty(State.Servers.All);
		}
	}
}
