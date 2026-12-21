//
//  KestrelSecurityTest.cs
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
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Webserver;
using XG.Plugin.Webserver.Kestrel;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// The security settings on the real web server, over HTTP from 127.0.0.1: what reaches the
	/// UI, the web API v1, the hub and the compat APIs in each mode.
	/// </summary>
	[TestFixture]
	public class KestrelSecurityTest
	{
		// SHA-256 of "salt" + "xgisgreat" + "salt", as in AuthTest
		const string Hash = "5b78064319300e59600c208a24c611db167ab35bee1fcbbe54f3a6d994f0aff8";

		string _folder;
		readonly List<KestrelHost> _hosts = new List<KestrelHost>();
		HttpClient _client;
		List<TimeSpan> _delays;

		[SetUp]
		public void SetUp()
		{
			_folder = Path.Combine(Path.GetTempPath(), "xg-kestrel-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(Path.Combine(_folder, "assets"));
			System.IO.File.WriteAllText(Path.Combine(_folder, "index.html"), "<!DOCTYPE html><html><head><base href=\"/\" /><title>XDCCGetarr</title></head><body>lab-ui</body></html>");
			System.IO.File.WriteAllText(Path.Combine(_folder, "assets", "app.js"), "console.log(1)");
			_client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
			_delays = new List<TimeSpan>();
		}

		[TearDown]
		public void TearDown()
		{
			foreach (var host in _hosts)
			{
				host.Dispose();
			}
			_hosts.Clear();
			_client.Dispose();
			Directory.Delete(_folder, true);
		}

		WebState State(NetworkPolicy aPolicy)
		{
			return new WebState
			{
				Servers = new Servers(),
				Files = new Files(),
				Searches = new Searches(),
				ApiKeys = new ApiKeys(),
				Notifications = new Notifications(),
				Settings = new Settings(),
				Salt = "salt",
				PasswortHash = Hash,
				StartTime = DateTime.UtcNow,
				Security = aPolicy
			};
		}

		static NetworkPolicy Policy(AuthenticationMethod aMethod, AuthenticationRequired aRequired, string aTrusted, string aAllowed = "", string aHostNames = "")
		{
			var invalid = new List<string>();
			return new NetworkPolicy(aMethod, aRequired, IpNetwork.ParseList(aTrusted, invalid), IpNetwork.ParseList(aAllowed, invalid),
				HostName.ParseList(IpNetwork.Split(aHostNames), invalid));
		}

		string Start(WebState aState, string aUrlBase = "")
		{
			var host = new KestrelHost(new HostOptions { BindAddress = "127.0.0.1", Port = 0, UrlBase = aUrlBase }, aState, _folder);
			host.Gate.Delay = aDelay =>
			{
				_delays.Add(aDelay);
				return Task.CompletedTask;
			};
			host.Start();
			_hosts.Add(host);
			return "http://127.0.0.1:" + host.Port;
		}

		HttpResponseMessage Get(string aUrl, params string[] aHeaders)
		{
			return Send(HttpMethod.Get, aUrl, null, aHeaders);
		}

		HttpResponseMessage Send(HttpMethod aMethod, string aUrl, string aBody, params string[] aHeaders)
		{
			var request = new HttpRequestMessage(aMethod, aUrl);
			if (aBody != null)
			{
				request.Content = new StringContent(aBody, Encoding.UTF8, "application/json");
			}
			for (int i = 0; i + 1 < aHeaders.Length; i += 2)
			{
				request.Headers.TryAddWithoutValidation(aHeaders[i], aHeaders[i + 1]);
			}
			return _client.SendAsync(request).GetAwaiter().GetResult();
		}

		static string Text(HttpResponseMessage aResponse)
		{
			return aResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult();
		}

		static string Basic(string aUser, string aPassword)
		{
			return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(aUser + ":" + aPassword));
		}

		static void AssertFramed(HttpResponseMessage aResponse, string aWhat)
		{
			Assert.AreEqual("DENY", aResponse.Headers.GetValues("X-Frame-Options").Single(), aWhat);
		}

		static readonly string[] Everything =
		{
			"/", "/networks", "/assets/app.js", "/api/v1/auth", "/api/v1/system/status", "/sabnzbd/api?mode=version",
			"/newznab/api?t=caps", "/signalr/messages/negotiate?negotiateVersion=1", "/api/nonexistent"
		};

		[Test]
		public void OutsideTheAllowedNetworksEverythingIs403()
		{
			var state = State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, "127.0.0.0/8", "10.0.0.0/8"));
			string url = Start(state);
			foreach (string path in Everything)
			{
				var response = Get(url + path, "Cookie", "xg.password=" + Hash, "X-Requested-With", "test");
				Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode, path);
				AssertFramed(response, path);
				StringAssert.Contains("127.0.0.1 is not in the Allowed Networks", Text(response), path);
			}
			var post = Send(HttpMethod.Post, url + "/signalr/messages/negotiate?negotiateVersion=1", "", "Cookie", "xg.password=" + Hash);
			Assert.AreEqual(HttpStatusCode.Forbidden, post.StatusCode);
			// a header can not name an allowed client: the peer must be allowed too
			Assert.AreEqual(HttpStatusCode.Forbidden, Get(url + "/", "X-Forwarded-For", "10.0.0.1").StatusCode);

			// in effect at once
			state.Security = Policy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, "127.0.0.0/8", "10.0.0.0/8, 127.0.0.1");
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/").StatusCode);
		}

		[Test]
		public void TrustedNetworksNeedNoLoginButTheApiKeyAndTheHeaderStay()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks, "127.0.0.0/8")));
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			Assert.AreEqual(HttpStatusCode.Forbidden, Get(url + "/api/v1/system/status").StatusCode);
			StringAssert.Contains("\"loginRequired\":false", Text(Get(url + "/api/v1/auth")));
			// the hub too
			Assert.AreEqual(HttpStatusCode.OK, Send(HttpMethod.Post, url + "/signalr/messages/negotiate?negotiateVersion=1", "").StatusCode);
			// the API of Prowlarr, Sonarr and Radarr: its key, trusted or not
			StringAssert.Contains("code=\"100\"", Text(Get(url + "/newznab/api?t=search&q=x")));

			// behind the proxy on this host, a client that is not trusted needs the login
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "203.0.113.5").StatusCode);
			// what the client wrote itself does not count
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "127.0.0.1, 203.0.113.5").StatusCode);
			// a second header of the proxy counts too
			var request = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/system/status");
			request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
			request.Headers.TryAddWithoutValidation("X-Forwarded-For", new[] { "127.0.0.1", "203.0.113.5" });
			Assert.AreEqual(HttpStatusCode.Unauthorized, _client.SendAsync(request).GetAwaiter().GetResult().StatusCode);
		}

		[Test]
		public void ANameThatIsNotLocalStillNeedsTheLogin()
		{
			// DNS rebinding: a page of evil.example points its own name at XG, so it is of the same
			// origin as itself, sends X-Requested-With and passes the hub's origin check
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks, "127.0.0.0/8")));
			string port = new Uri(url).Port.ToString();
			foreach (string host in new[] { "evil.example:" + port, "xg.home.lan:" + port })
			{
				var request = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/config");
				request.Headers.Host = host;
				request.Headers.TryAddWithoutValidation("Origin", "http://" + host);
				request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
				Assert.AreEqual(HttpStatusCode.Unauthorized, _client.SendAsync(request).GetAwaiter().GetResult().StatusCode, host);

				var negotiate = new HttpRequestMessage(HttpMethod.Post, url + "/signalr/messages/negotiate?negotiateVersion=1") { Content = new StringContent("") };
				negotiate.Headers.Host = host;
				negotiate.Headers.TryAddWithoutValidation("Origin", "http://" + host);
				Assert.AreEqual(HttpStatusCode.Unauthorized, _client.SendAsync(negotiate).GetAwaiter().GetResult().StatusCode, host);
			}
			// an address, localhost or a name without dots still skips it
			foreach (string host in new[] { "127.0.0.1:" + port, "localhost:" + port, "nas:" + port, "[::1]:" + port })
			{
				var request = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/system/status");
				request.Headers.Host = host;
				request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
				Assert.AreEqual(HttpStatusCode.OK, _client.SendAsync(request).GetAwaiter().GetResult().StatusCode, host);
			}
		}

		[Test]
		public void ATrustedHostNameSkipsTheLoginAsALocalName()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks, "127.0.0.0/8", "", "xg.home.lan")));
			string port = new Uri(url).Port.ToString();
			Func<string, string, HttpStatusCode> get = (aHost, aPath) =>
			{
				var request = new HttpRequestMessage(HttpMethod.Get, url + aPath);
				request.Headers.Host = aHost;
				request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
				return _client.SendAsync(request).GetAwaiter().GetResult().StatusCode;
			};
			Func<string, HttpStatusCode> negotiate = aHost =>
			{
				var request = new HttpRequestMessage(HttpMethod.Post, url + "/signalr/messages/negotiate?negotiateVersion=1") { Content = new StringContent("") };
				request.Headers.Host = aHost;
				request.Headers.TryAddWithoutValidation("Origin", "http://" + aHost);
				return _client.SendAsync(request).GetAwaiter().GetResult().StatusCode;
			};
			foreach (string host in new[] { "xg.home.lan:" + port, "XG.Home.Lan.:" + port })
			{
				Assert.AreEqual(HttpStatusCode.OK, get(host, "/api/v1/system/status"), host);
				Assert.AreEqual(HttpStatusCode.OK, negotiate(host), host);
			}
			// a name that is not listed, a subdomain of one included
			foreach (string host in new[] { "nas.home.lan:" + port, "a.xg.home.lan:" + port, "evil.example:" + port })
			{
				Assert.AreEqual(HttpStatusCode.Unauthorized, get(host, "/api/v1/system/status"), host);
				Assert.AreEqual(HttpStatusCode.Unauthorized, negotiate(host), host);
			}
			// still the header against cross-site requests
			var bare = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/system/status");
			bare.Headers.Host = "xg.home.lan:" + port;
			Assert.AreNotEqual(HttpStatusCode.OK, _client.SendAsync(bare).GetAwaiter().GetResult().StatusCode);
			// and a client that is not trusted needs the login under the name too
			string other = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks, "10.0.0.0/8", "", "xg.home.lan")));
			url = other;
			port = new Uri(url).Port.ToString();
			Assert.AreEqual(HttpStatusCode.Unauthorized, get("xg.home.lan:" + port, "/api/v1/system/status"));
		}

		[Test]
		public void TheEnvironmentLetsATrustedHostNameIn()
		{
			var variables = new Dictionary<string, string>
			{
				{ "XG__AUTH__REQUIRED", "DisabledForTrustedNetworks" },
				{ "XG__AUTH__TRUSTEDHOSTNAMES", "xg.home.lan" }
			};
			var env = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			var state = State(NetworkPolicy.Default);
			state.SecurityEnvironment = env;
			// xg.config as it comes: login required everywhere
			state.Security = SecuritySettings.PolicyFrom(state.Settings, env);
			string url = Start(state);
			Func<string, HttpStatusCode> get = aHost =>
			{
				var request = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/system/status");
				request.Headers.Host = aHost;
				request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
				return _client.SendAsync(request).GetAwaiter().GetResult().StatusCode;
			};
			string port = new Uri(url).Port.ToString();
			Assert.AreEqual(HttpStatusCode.OK, get("xg.home.lan:" + port));
			Assert.AreEqual(HttpStatusCode.Unauthorized, get("evil.example:" + port));
			Assert.AreEqual("Enabled", state.Settings.AuthenticationRequired);
		}

		[Test]
		public void AHostThatIsNotAllowedGets400Everywhere()
		{
			var policy = new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.Enabled, null, null, null, new[] { "xg", "localhost", "127.0.0.1" });
			string url = Start(State(policy));
			string port = new Uri(url).Port.ToString();
			Func<string, string, HttpResponseMessage> get = (aHost, aPath) =>
			{
				var request = new HttpRequestMessage(HttpMethod.Get, url + aPath);
				request.Headers.Host = aHost;
				request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
				return _client.SendAsync(request).GetAwaiter().GetResult();
			};
			foreach (string path in Everything)
			{
				var response = get("evil.example:" + port, path);
				Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, path);
				AssertFramed(response, path);
				StringAssert.Contains("not in the Allowed Hosts", Text(response), path);
				Assert.AreNotEqual(HttpStatusCode.BadRequest, get("XG.:" + port, path).StatusCode, path);
			}
			Assert.AreEqual(HttpStatusCode.OK, get("localhost:" + port, "/api/v1/system/status").StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, get("127.0.0.1:" + port, "/api/v1/system/status").StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
		}

		[Test]
		public void TheAllowedHostsComeFirstAndEmptyIsAnyHost()
		{
			var outside = new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.Enabled, null, IpNetwork.ParseList("10.0.0.0/8", new List<string>()), null, new[] { "xg" });
			var state = State(outside);
			string url = Start(state);
			// a 400 for the host, not the 403 of the network
			Assert.AreEqual(HttpStatusCode.BadRequest, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			state.Security = new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.Enabled, null, null);
			var request = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/system/status");
			request.Headers.Host = "anything.example";
			request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
			Assert.AreEqual(HttpStatusCode.OK, _client.SendAsync(request).GetAwaiter().GetResult().StatusCode);
		}

		[Test]
		public void TheEnvironmentSetsTheAllowedHosts()
		{
			var variables = new Dictionary<string, string> { { "XG__SERVER__ALLOWEDHOSTS", "xg,xg.home.local,localhost" } };
			var env = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			var state = State(NetworkPolicy.Default);
			state.Settings.AllowedHosts = "";
			state.SecurityEnvironment = env;
			state.Security = SecuritySettings.PolicyFrom(state.Settings, env);
			string url = Start(state);
			// 127.0.0.1 is not listed
			Assert.AreEqual(HttpStatusCode.BadRequest, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			var request = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/system/status");
			request.Headers.Host = "xg.home.local:" + new Uri(url).Port;
			request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
			// past the host, at the login
			Assert.AreEqual(HttpStatusCode.Unauthorized, _client.SendAsync(request).GetAwaiter().GetResult().StatusCode);
		}

		[Test]
		public void XForwardedForOfAPeerThatIsNotTrustedIsIgnored()
		{
			// 127.0.0.1 is not trusted here: it can not name a trusted client
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks, "10.0.0.0/8")));
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "10.0.0.1").StatusCode);
			StringAssert.Contains("\"clientAddress\":\"127.0.0.1\"", Text(Get(url + "/api/v1/config", "X-Requested-With", "test", "Cookie", "xg.password=" + Hash, "X-Forwarded-For", "10.0.0.1")));
		}

		[Test]
		public void BasicAsksForThePasswordEverywhereButTheCompatApis()
		{
			string url = Start(State(Policy(AuthenticationMethod.Basic, AuthenticationRequired.Enabled, "127.0.0.0/8")));
			foreach (string path in new[] { "/", "/networks", "/assets/app.js", "/api/v1/auth", "/api/v1/system/status", "/signalr/messages/negotiate?negotiateVersion=1" })
			{
				var response = Get(url + path);
				Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, path);
				Assert.AreEqual("Basic realm=\"XDCCGetarr\"", response.Headers.WwwAuthenticate.Single().ToString(), path);
				AssertFramed(response, path);
			}
			CollectionAssert.IsEmpty(_delays);

			// any user name, the web password
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/", "Authorization", Basic("admin", "xgisgreat")).StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "Authorization", Basic("", "xgisgreat"), "X-Requested-With", "test").StatusCode);
			// the CSRF guard stays
			Assert.AreEqual(HttpStatusCode.Forbidden, Get(url + "/api/v1/system/status", "Authorization", Basic("", "xgisgreat")).StatusCode);

			var wrong = Get(url + "/", "Authorization", Basic("admin", "wrong"));
			Assert.AreEqual(HttpStatusCode.Unauthorized, wrong.StatusCode);
			Assert.AreEqual("Basic realm=\"XDCCGetarr\"", wrong.Headers.WwwAuthenticate.Single().ToString());
			CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, _delays);

			// no WWW-Authenticate for the compat APIs: they answer with their own error
			var compat = Get(url + "/newznab/api?t=search&q=x");
			Assert.AreEqual(HttpStatusCode.OK, compat.StatusCode);
			Assert.IsFalse(compat.Headers.WwwAuthenticate.Any());
			StringAssert.Contains("code=\"100\"", Text(compat));
		}

		[Test]
		public void OnlyBasicSendsWwwAuthenticate()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, "127.0.0.0/8")));
			var response = Get(url + "/api/v1/system/status", "X-Requested-With", "test");
			Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
			Assert.IsFalse(response.Headers.WwwAuthenticate.Any());
			// the UI's files need no login
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/assets/app.js").StatusCode);
			// the cookie still works
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "Cookie", "xg.password=" + Hash).StatusCode);
		}

		[Test]
		public void ExternalAsksForNoLoginButTheHeaderAndTheApiKeyStay()
		{
			string url = Start(State(Policy(AuthenticationMethod.External, AuthenticationRequired.Enabled, "")));
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			Assert.AreEqual(HttpStatusCode.Forbidden, Get(url + "/api/v1/system/status").StatusCode);
			StringAssert.Contains("code=\"100\"", Text(Get(url + "/newznab/api?t=search&q=x")));
		}

		[Test]
		public void ABindAddressThisHostDoesNotHaveListensOnLocalhostOnly()
		{
			// an address of TEST-NET-1: not on any host, never reachable at all if XG insisted
			var options = new HostOptions { BindAddress = "192.0.2.1", Port = 0 };
			var host = new KestrelHost(options, State(NetworkPolicy.Default), _folder);
			_hosts.Add(host);
			host.Start();
			// never more interfaces than the owner chose
			Assert.AreEqual("127.0.0.1", options.BindAddress);
			Assert.AreEqual(HttpStatusCode.OK, Get("http://127.0.0.1:" + host.Port + "/").StatusCode);
		}

		[Test]
		public void BelowAUrlBaseTheUiAndTheApisAnswerThere()
		{
			string url = Start(State(NetworkPolicy.Default), "/xg");
			var index = Get(url + "/xg/");
			Assert.AreEqual(HttpStatusCode.OK, index.StatusCode);
			StringAssert.Contains("<base href=\"/xg/\" />", Text(index));
			StringAssert.Contains("<base href=\"/xg/\" />", Text(Get(url + "/xg/settings/general")));
			StringAssert.Contains("<base href=\"/xg/\" />", Text(Get(url + "/XG")));
			Assert.AreEqual("console.log(1)", Text(Get(url + "/xg/assets/app.js")));
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/xg/api/v1/auth").StatusCode);
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/xg/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			Assert.AreEqual(HttpStatusCode.NotFound, Get(url + "/xg/api/v1/nonexistent").StatusCode);
			// Newznab answers there, with its own error without a key
			StringAssert.Contains("code=\"100\"", Text(Get(url + "/xg/newznab/api?t=caps")));
			Assert.AreEqual(HttpStatusCode.Unauthorized, Send(HttpMethod.Post, url + "/xg/signalr/messages/negotiate?negotiateVersion=1", "").StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, Send(HttpMethod.Post, url + "/xg/signalr/messages/negotiate?negotiateVersion=1", "", "Cookie", "xg.password=" + Hash).StatusCode);
			// the old path of the UI, below the base
			var old = Get(url + "/xg/v2/networks?x=1");
			Assert.AreEqual(HttpStatusCode.Found, old.StatusCode);
			Assert.AreEqual("/xg/networks?x=1", old.Headers.Location.OriginalString);

			// outside it: / leads there, nothing else answers
			var root = Get(url + "/");
			Assert.AreEqual(HttpStatusCode.Found, root.StatusCode);
			Assert.AreEqual("/xg/", root.Headers.Location.OriginalString);
			foreach (string path in new[] { "/api/v1/auth", "/networks", "/assets/app.js", "/sabnzbd/api?mode=version", "/xgx/", "/v2" })
			{
				var response = Get(url + path);
				Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode, path);
				AssertFramed(response, path);
			}
			Assert.AreEqual(HttpStatusCode.NotFound, Send(HttpMethod.Post, url + "/signalr/messages/negotiate?negotiateVersion=1", "", "Cookie", "xg.password=" + Hash).StatusCode);
		}
	}
}
