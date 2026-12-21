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
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Webserver;
using XG.Plugin.Webserver.Kestrel;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;
using XG.Config.Properties;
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
		// the login cookie of xdccgetarr and xgisgreat
		static readonly string Hash = TestCredentials.Cookie;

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
				Credentials = TestCredentials.Of(),
				StartTime = DateTime.UtcNow,
				Security = aPolicy
			};
		}

		static NetworkPolicy Policy(AuthenticationMethod aMethod, AuthenticationRequired aRequired, string aTrusted = "", string aHosts = "")
		{
			var invalid = new List<string>();
			return new NetworkPolicy(aMethod, aRequired, IpNetwork.ParseList(aTrusted, invalid), AllowedHosts.ParseList(IpNetwork.Split(aHosts), invalid));
		}

		HttpStatusCode Status(string aUrl, string aHost, params string[] aHeaders)
		{
			var request = new HttpRequestMessage(HttpMethod.Get, aUrl);
			request.Headers.Host = aHost;
			for (int i = 0; i + 1 < aHeaders.Length; i += 2)
			{
				request.Headers.TryAddWithoutValidation(aHeaders[i], aHeaders[i + 1]);
			}
			return _client.SendAsync(request).GetAwaiter().GetResult().StatusCode;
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
		public void ARestoreUploadAsksForTheWebPasswordAlsoWhereTheLoginIsSkipped()
		{
			string data = Path.Combine(_folder, "data") + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(data);
			System.IO.File.WriteAllText(data + Backups.ConfigFile, "<configuration><userSettings><XG.Config.Properties.Settings /></userSettings></configuration>");
			var restarts = new List<string>();
			using (var store = new XG.DB.SqliteStore(data + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1)))
			{
				var state = State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses));
				state.Backups = new Backups(data, () => "Backups", "4.0.0.0", store, () => {});
				state.Restart = restarts.Add;
				string url = Start(state);
				var zip = System.IO.File.ReadAllBytes(state.Backups.Create(BackupType.Manual).Path);

				Func<string, HttpResponseMessage> upload = aPassword =>
				{
					var request = new HttpRequestMessage(HttpMethod.Post, url + "/api/v1/system/backup/restore/upload") { Content = new ByteArrayContent(zip) };
					request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/zip");
					request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
					if (aPassword != null)
					{
						request.Headers.TryAddWithoutValidation("X-XG-Password", Uri.EscapeDataString(aPassword));
					}
					return _client.SendAsync(request).GetAwaiter().GetResult();
				};

				// no login asked of this address, but the password is
				var refused = upload(null);
				Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
				StringAssert.Contains("\"passwordRequired\":true", Text(refused));
				Assert.IsEmpty(Directory.GetFiles(data, "*.restore"));
				Assert.IsEmpty(restarts);

				var restored = upload("xgisgreat");
				Assert.AreEqual(HttpStatusCode.OK, restored.StatusCode, Text(restored));
				StringAssert.Contains("\"restartRequired\":true", Text(restored));
				CollectionAssert.AreEqual(new[] { "the restore of a backup" }, restarts);
				Assert.IsTrue(System.IO.File.Exists(data + Backups.DatabaseFile + Backups.RestoreSuffix));
			}
		}

		[Test]
		public void ADownloadAsksForTheWebPasswordAlsoWhereTheLoginIsSkipped()
		{
			string data = Path.Combine(_folder, "data") + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(data);
			System.IO.File.WriteAllText(data + Backups.ConfigFile, "<configuration><userSettings><XG.Config.Properties.Settings /></userSettings></configuration>");
			using (var store = new XG.DB.SqliteStore(data + Backups.DatabaseFile, "4.0.0.0", TimeSpan.FromHours(1)))
			{
				var state = State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses));
				state.Backups = new Backups(data, () => "Backups", "4.0.0.0", store, () => {});
				string url = Start(state);
				var backup = state.Backups.Create(BackupType.Manual);
				string path = url + "/api/v1/system/backup/" + XG.Plugin.Webserver.V1.BackupHandler.IdOf(backup) + "/file";

				Func<string, string, HttpResponseMessage> download = (aQuery, aPassword) =>
				{
					var request = new HttpRequestMessage(HttpMethod.Get, path + aQuery);
					request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
					if (aPassword != null)
					{
						request.Headers.TryAddWithoutValidation("X-XG-Password", Uri.EscapeDataString(aPassword));
					}
					return _client.SendAsync(request).GetAwaiter().GetResult();
				};

				// no login asked of this address, but the password is, and not in the query
				foreach (var refused in new[] { download("", null), download("", "wrong"), download("?password=xgisgreat", null) })
				{
					Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
					StringAssert.Contains("\"passwordRequired\":true", Text(refused));
					Assert.AreNotEqual("application/zip", refused.Content.Headers.ContentType?.MediaType);
				}

				var served = download("", "xgisgreat");
				Assert.AreEqual(HttpStatusCode.OK, served.StatusCode);
				Assert.AreEqual("application/zip", served.Content.Headers.ContentType.MediaType);
				CollectionAssert.AreEqual(System.IO.File.ReadAllBytes(backup.Path), served.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult());
			}
		}

		[Test]
		public void ARefusedUploadIsNotRead()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses)));
			var port = new Uri(url).Port;
			foreach (string path in new[] { "/api/v1/system/backup/restore/upload", "/api/v1/system/backup/restore/upload/" })
			{
				// a client that waits for 100 Continue before it sends the zip: XG answers before it
				// reads a byte, so it never asks for the body
				using (var tcp = new System.Net.Sockets.TcpClient("127.0.0.1", port))
				using (var stream = tcp.GetStream())
				{
					string head = "POST " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\nX-Requested-With: test\r\n" +
						"Content-Type: application/zip\r\nContent-Length: 104857600\r\nExpect: 100-continue\r\n\r\n";
					var bytes = Encoding.ASCII.GetBytes(head);
					stream.Write(bytes, 0, bytes.Length);
					stream.ReadTimeout = 10000;
					var buffer = new byte[4096];
					int read = stream.Read(buffer, 0, buffer.Length);
					string answer = Encoding.ASCII.GetString(buffer, 0, read);
					StringAssert.StartsWith("HTTP/1.1 401", answer, path);
					StringAssert.DoesNotContain("100 Continue", answer, path);
				}
			}
		}

		[Test]
		public void LocalAddressesNeedNoLoginButTheApiKeyAndTheHeaderStay()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses)));
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			Assert.AreEqual(HttpStatusCode.Forbidden, Get(url + "/api/v1/system/status").StatusCode);
			StringAssert.Contains("\"loginRequired\":false", Text(Get(url + "/api/v1/auth")));
			// the hub too
			Assert.AreEqual(HttpStatusCode.OK, Send(HttpMethod.Post, url + "/signalr/messages/negotiate?negotiateVersion=1", "").StatusCode);
			// the API of Prowlarr, Sonarr and Radarr: its key, local or not
			StringAssert.Contains("code=\"100\"", Text(Get(url + "/newznab/api?t=search&q=x")));

			// behind the proxy on this host (always a known one): the client it names decides
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "192.168.1.5").StatusCode);
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "203.0.113.5").StatusCode);
			// what the client wrote itself, left of what no known proxy vouches for, does not count
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "127.0.0.1, 203.0.113.5").StatusCode);
			// a second header of the proxy counts too
			var request = new HttpRequestMessage(HttpMethod.Get, url + "/api/v1/system/status");
			request.Headers.TryAddWithoutValidation("X-Requested-With", "test");
			request.Headers.TryAddWithoutValidation("X-Forwarded-For", new[] { "127.0.0.1", "203.0.113.5" });
			Assert.AreEqual(HttpStatusCode.Unauthorized, _client.SendAsync(request).GetAwaiter().GetResult().StatusCode);
		}

		[Test]
		public void FileHandlersAskTheWebPasswordEvenOfALocalAddress()
		{
			var state = State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses));
			string url = Start(state);
			const string handler = "{\"fileHandlers\":[{\"regex\":\".*\",\"process\":{\"command\":\"/bin/true\",\"arguments\":\"%PATH%\",\"next\":null}}]";

			// no login needed for a local address, but no file handler without the password
			var refused = Send(HttpMethod.Put, url + "/api/v1/config/filehandlers", handler + "}", "X-Requested-With", "test");
			Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
			StringAssert.Contains("\"passwordRequired\":true", Text(refused));
			StringAssert.Contains("The web password is needed to change the file handlers", Text(refused));
			Assert.IsFalse(refused.Headers.Contains("WWW-Authenticate"), "no password prompt of the browser");
			Assert.IsFalse(state.Settings.GetFileHandlers().Any(h => h.Process.Command == "/bin/true"), "unchanged");

			var wrong = Send(HttpMethod.Put, url + "/api/v1/config/filehandlers", handler + ",\"password\":\"guess\"}", "X-Requested-With", "test");
			Assert.AreEqual(HttpStatusCode.Unauthorized, wrong.StatusCode);
			StringAssert.Contains("The password is wrong", Text(wrong));
			Assert.IsFalse(state.Settings.GetFileHandlers().Any(h => h.Process.Command == "/bin/true"), "unchanged");

			var saved = Send(HttpMethod.Put, url + "/api/v1/config/filehandlers", handler + ",\"password\":\"xgisgreat\"}", "X-Requested-With", "test");
			Assert.AreEqual(HttpStatusCode.OK, saved.StatusCode, Text(saved));
			Assert.AreEqual("/bin/true", state.Settings.GetFileHandlers().Single().Process.Command);
			StringAssert.DoesNotContain("xgisgreat", Text(saved));
		}

		[Test]
		public void DisabledForLocalhostIsTheHostItselfOnly()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalhost)));
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "192.168.1.5").StatusCode);
		}

		[Test]
		public void WithoutAllowedHostsAnyNameOfALocalAddressSkipsTheLogin()
		{
			// as in Sonarr: DNS rebinding (a page of evil.example pointing its own name at XG) is
			// stopped by the Allowed Hosts only, which its health check asks for
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses)));
			string port = new Uri(url).Port.ToString();
			Assert.AreEqual(HttpStatusCode.OK, Status(url + "/api/v1/system/status", "evil.example:" + port, "X-Requested-With", "test"));
			StringAssert.Contains("Allowed Hosts is not configured", Text(Get(url + "/api/v1/health", "X-Requested-With", "test")));

			url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, "", "xg,localhost,127.0.0.1")));
			port = new Uri(url).Port.ToString();
			Assert.AreEqual(HttpStatusCode.BadRequest, Status(url + "/api/v1/system/status", "evil.example:" + port, "X-Requested-With", "test"));
			Assert.AreEqual(HttpStatusCode.OK, Status(url + "/api/v1/system/status", "xg:" + port, "X-Requested-With", "test"));
			StringAssert.DoesNotContain("Allowed Hosts is not configured", Text(Get(url + "/api/v1/health", "X-Requested-With", "test")));
		}

		[Test]
		public void TheEnvironmentLetsLocalAddressesIn()
		{
			var variables = new Dictionary<string, string> { { "XG__AUTH__REQUIRED", "DisabledForLocalAddresses" } };
			var env = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			var state = State(NetworkPolicy.Default);
			state.SecurityEnvironment = env;
			// xg.config as it comes: login required everywhere
			state.Security = SecuritySettings.PolicyFrom(state.Settings, env);
			string url = Start(state);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "X-Forwarded-For", "203.0.113.5").StatusCode);
			Assert.AreEqual("Enabled", state.Settings.AuthenticationRequired);
		}

		[Test]
		public void AHostThatIsNotAllowedGets400Everywhere()
		{
			var policy = new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.Enabled, null, new[] { "xg", "localhost", "127.0.0.1", "*.example.org" });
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
				foreach (string host in new[] { "evil.example:" + port, "example.org:" + port })
				{
					var response = get(host, path);
					Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode, host + path);
					AssertFramed(response, path);
					StringAssert.Contains("not in the Allowed Hosts", Text(response), path);
				}
				Assert.AreNotEqual(HttpStatusCode.BadRequest, get("XG.:" + port, path).StatusCode, path);
				Assert.AreNotEqual(HttpStatusCode.BadRequest, get("xg.example.org:" + port, path).StatusCode, path);
			}
			Assert.AreEqual(HttpStatusCode.OK, get("localhost:" + port, "/api/v1/system/status").StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, get("127.0.0.1:" + port, "/api/v1/system/status").StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
		}

		[Test]
		public void TheAllowedHostsAreInEffectAtOnceAndEmptyIsAnyHost()
		{
			var state = State(new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.Enabled, null, new[] { "xg" }));
			string url = Start(state);
			Assert.AreEqual(HttpStatusCode.BadRequest, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			state.Security = new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.Enabled, null);
			Assert.AreEqual(HttpStatusCode.OK, Status(url + "/api/v1/system/status", "anything.example", "X-Requested-With", "test"));
		}

		[Test]
		public void TheEnvironmentSetsTheAllowedHosts()
		{
			var variables = new Dictionary<string, string> { { "XG__SERVER__ALLOWEDHOSTS", "xg,xg.example.com,localhost" } };
			var env = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			var state = State(NetworkPolicy.Default);
			state.Settings.AllowedHosts = "";
			state.SecurityEnvironment = env;
			state.Security = SecuritySettings.PolicyFrom(state.Settings, env);
			string url = Start(state);
			// 127.0.0.1 is not listed
			Assert.AreEqual(HttpStatusCode.BadRequest, Get(url + "/api/v1/system/status", "X-Requested-With", "test").StatusCode);
			// past the host, at the login
			Assert.AreEqual(HttpStatusCode.Unauthorized, Status(url + "/api/v1/system/status", "xg.example.com:" + new Uri(url).Port, "X-Requested-With", "test"));
		}

		[Test]
		public void TheConfigShowsTheClientAProxyNames()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled)));
			string config = Text(Get(url + "/api/v1/config", "X-Requested-With", "test", "Cookie", "xg.password=" + Hash, "X-Forwarded-For", "10.0.0.1"));
			StringAssert.Contains("\"clientAddress\":\"10.0.0.1\"", config);
			StringAssert.Contains("\"proxyAddress\":\"127.0.0.1\"", config);
		}

		[Test]
		public void BasicAsksForTheUsernameAndPasswordEverywhereButTheCompatApis()
		{
			var state = State(Policy(AuthenticationMethod.Basic, AuthenticationRequired.Enabled));
			string url = Start(state);
			foreach (string path in new[] { "/", "/networks", "/assets/app.js", "/api/v1/auth", "/api/v1/system/status", "/signalr/messages/negotiate?negotiateVersion=1" })
			{
				var response = Get(url + path);
				Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, path);
				Assert.AreEqual("Basic realm=\"XDCCGetarr\"", response.Headers.WwwAuthenticate.Single().ToString(), path);
				AssertFramed(response, path);
			}
			CollectionAssert.IsEmpty(_delays);

			// the username, in any case, and the web password
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/", "Authorization", Basic("xdccgetarr", "xgisgreat")).StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "Authorization", Basic("XdccGetarr", "xgisgreat"), "X-Requested-With", "test").StatusCode);
			// the CSRF guard stays
			Assert.AreEqual(HttpStatusCode.Forbidden, Get(url + "/api/v1/system/status", "Authorization", Basic("xdccgetarr", "xgisgreat")).StatusCode);
			CollectionAssert.IsEmpty(_delays);

			foreach (string header in new[] { Basic("xdccgetarr", "wrong"), Basic("admin", "xgisgreat"), Basic("", "xgisgreat"), Basic("xdccgetarr:xgisgreat", "") })
			{
				_delays.Clear();
				var wrong = Get(url + "/", "Authorization", header);
				Assert.AreEqual(HttpStatusCode.Unauthorized, wrong.StatusCode, header);
				Assert.AreEqual("Basic realm=\"XDCCGetarr\"", wrong.Headers.WwwAuthenticate.Single().ToString());
				CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, _delays, header);
			}

			// four wrong ones so far: the lockout is LockoutTest's
			state.Lockout.RecordSuccess("127.0.0.1");
			// a header verified before is not taken once the password or the username changed
			state.Credentials = TestCredentials.Of("xdccgetarr", "another one");
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/", "Authorization", Basic("xdccgetarr", "xgisgreat")).StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/", "Authorization", Basic("xdccgetarr", "another one")).StatusCode);
			state.Credentials = state.Credentials.WithUsername("someone");
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/", "Authorization", Basic("xdccgetarr", "another one")).StatusCode);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/", "Authorization", Basic("someone", "another one")).StatusCode);

			// no WWW-Authenticate for the compat APIs: they answer with their own error
			var compat = Get(url + "/newznab/api?t=search&q=x");
			Assert.AreEqual(HttpStatusCode.OK, compat.StatusCode);
			Assert.IsFalse(compat.Headers.WwwAuthenticate.Any());
			StringAssert.Contains("code=\"100\"", Text(compat));
		}

		[Test]
		public void WrongBasicLoginsLockTheAddressOut()
		{
			var state = State(Policy(AuthenticationMethod.Basic, AuthenticationRequired.Enabled));
			string url = Start(state);
			for (int i = 0; i < 5; i++)
			{
				Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/", "Authorization", Basic("xdccgetarr", "wrong " + i)).StatusCode);
			}
			Assert.IsNotNull(state.Lockout.LockedUntil("127.0.0.1"));
			// the right one too, refused without a check, and as slowly
			_delays.Clear();
			var refused = Get(url + "/", "Authorization", Basic("xdccgetarr", "xgisgreat"));
			Assert.AreEqual(HttpStatusCode.Unauthorized, refused.StatusCode);
			Assert.AreEqual("Basic realm=\"XDCCGetarr\"", refused.Headers.WwwAuthenticate.Single().ToString());
			CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, _delays);
			// over once the lockout ends
			state.Clock = () => DateTime.UtcNow.AddMinutes(5);
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/", "Authorization", Basic("xdccgetarr", "xgisgreat")).StatusCode);
			Assert.IsNull(state.Lockout.LockedUntil("127.0.0.1"), "a success clears it");
		}

		[Test]
		public void ARememberedBasicHeaderClearsNoFailures()
		{
			var state = State(Policy(AuthenticationMethod.Basic, AuthenticationRequired.Enabled));
			string url = Start(state);
			// a browser of the address logged in before: its header is remembered
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/", "Authorization", Basic("xdccgetarr", "xgisgreat")).StatusCode);
			// another client of it guesses, while the browser goes on with its header
			for (int i = 0; i < 4; i++)
			{
				Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/", "Authorization", Basic("xdccgetarr", "wrong " + i)).StatusCode);
				Assert.AreEqual(HttpStatusCode.OK, Get(url + "/", "Authorization", Basic("xdccgetarr", "xgisgreat")).StatusCode);
			}
			Assert.AreEqual(HttpStatusCode.Unauthorized, Get(url + "/", "Authorization", Basic("xdccgetarr", "wrong 4")).StatusCode);
			Assert.IsNotNull(state.Lockout.LockedUntil("127.0.0.1"), "the guesses add up: the remembered header cleared none of them");
		}

		[Test]
		public void OnlyBasicSendsWwwAuthenticate()
		{
			string url = Start(State(Policy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled)));
			var response = Get(url + "/api/v1/system/status", "X-Requested-With", "test");
			Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
			Assert.IsFalse(response.Headers.WwwAuthenticate.Any());
			// the UI's files need no login
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/assets/app.js").StatusCode);
			// but never a backup there, by whatever path its folder was set: no zip, no copy of the
			// store, nothing whose name or folder starts with a dot, nothing but web files
			Directory.CreateDirectory(Path.Combine(_folder, "manual"));
			Directory.CreateDirectory(Path.Combine(_folder, ".hidden"));
			foreach (string file in new[] { "manual/xg_2026.12.21_1200.zip", "manual/xg_backup_v4.0.0.0_2026.12.21_12.00.00.zip", ".xg.sqlite", "xg.sqlite", "xg.config", ".hidden/app.js", "assets/.app.js", "notes.txt" })
			{
				System.IO.File.WriteAllText(Path.Combine(_folder, file), "secrets");
				Assert.AreEqual(HttpStatusCode.NotFound, Get(url + "/" + file).StatusCode, file);
			}
			// a web file written after the start is served as before
			System.IO.File.WriteAllText(Path.Combine(_folder, "assets", "late.js"), "console.log(2)");
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/assets/late.js").StatusCode);
			// the cookie still works
			Assert.AreEqual(HttpStatusCode.OK, Get(url + "/api/v1/system/status", "X-Requested-With", "test", "Cookie", "xg.password=" + Hash).StatusCode);
		}

		[Test]
		public void ExternalAsksForNoLoginButTheHeaderAndTheApiKeyStay()
		{
			string url = Start(State(Policy(AuthenticationMethod.External, AuthenticationRequired.Enabled)));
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
