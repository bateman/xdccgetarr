//
//  SecurityApiTest.cs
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

using System.Linq;
using System.Net;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// The host and security settings through the web API v1: what GET /config shows, what PUT
	/// /config takes, and the confirmation a change that could lock the caller out needs.
	/// </summary>
	[TestFixture]
	public class SecurityApiTest : V1RouterFixture
	{
		// the settings are saved to xg.config, which the next test reads again
		[SetUp]
		[TearDown]
		public void ResetSettings()
		{
			var settings = new XG.Config.Properties.Settings();
			foreach (string name in new[] { "BindAddress", "UrlBase", "InstanceName", "AuthenticationMethod", "AuthenticationRequired", "TrustedNetworks", "TrustedHostNames", "AllowedNetworks", "AllowedHosts", "MaxDownloads", "WebserverPort" })
			{
				var property = settings.Properties[name];
				settings[name] = System.ComponentModel.TypeDescriptor.GetConverter(property.PropertyType).ConvertFromInvariantString((string)property.DefaultValue);
			}
			settings.Save();
			if (State != null)
			{
				State.Settings = new XG.Config.Properties.Settings();
			}
		}

		HttpRequestData From(string aMethod, string aPath, string aBody, string aPeer, string aForwardedFor = null)
		{
			var request = Request(aMethod, aPath, aBody);
			request.RemoteIp = IPAddress.Parse(aPeer);
			request.ForwardedFor = aForwardedFor;
			return request;
		}

		[Test]
		public void TheConfigHasTheHostAndSecuritySettingsAndTheCallersAddress()
		{
			var config = Body(Send(From("GET", "/api/v1/config", null, "127.0.0.1", "203.0.113.5")));
			Assert.AreEqual("*", (string)config["bindAddress"]);
			Assert.AreEqual("", (string)config["urlBase"]);
			Assert.AreEqual("XDCCGetarr", (string)config["instanceName"]);
			Assert.AreEqual("forms", (string)config["authenticationMethod"]);
			Assert.AreEqual("enabled", (string)config["authenticationRequired"]);
			CollectionAssert.AreEqual(NetworkPolicy.DefaultTrustedNetworks, config["trustedNetworks"].Select(t => (string)t));
			CollectionAssert.IsEmpty(config["allowedNetworks"]);
			CollectionAssert.IsEmpty(config["trustedHostNames"]);
			// behind the proxy on the host: the client it names
			Assert.AreEqual("203.0.113.5", (string)config["clientAddress"]);
			Assert.AreEqual("127.0.0.1", (string)config["proxyAddress"]);

			config = Body(Send(From("GET", "/api/v1/config", null, "203.0.113.9", "10.0.0.1")));
			Assert.AreEqual("203.0.113.9", (string)config["clientAddress"]);
			Assert.AreEqual(JTokenType.Null, config["proxyAddress"].Type);
		}

		[Test]
		public void AWrongNetworkIsNamed()
		{
			AssertError(Send(From("PUT", "/api/v1/config", "{\"allowedNetworks\":[\"10.0.0.0/8\",\"10.0.0/33\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "allowedNetworks: '10.0.0/33' is not a network like 192.168.0.0/16, fd00::/8 or a single address");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedNetworks\":\"10.0.0.0/8\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedNetworks must be a list of at most 100 strings");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"authenticationMethod\":\"none\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "authenticationMethod must be one of forms, basic, external");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"authenticationRequired\":\"never\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "authenticationRequired must be one of enabled, disabledForTrustedNetworks");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"urlBase\":\"/x y\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "urlBase: '/x y' is not a path like /xg: letters, digits and - . _ ~ between its slashes");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"bindAddress\":\"example.org\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "bindAddress: 'example.org' is not an IP address, localhost or *");
			// nothing of a refused change is applied
			Assert.AreEqual("", State.Settings.AllowedNetworks);
			Assert.AreSame(NetworkPolicy.Default, State.Security);
		}

		[Test]
		public void AChangeThatLocksTheCallerOutNeedsAConfirmation()
		{
			var response = Send(From("PUT", "/api/v1/config", "{\"allowedNetworks\":[\"10.0.0.0/8\"],\"maxDownloads\":7}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			var body = Body(response);
			Assert.IsTrue((bool)body["confirmationRequired"]);
			StringAssert.Contains("127.0.0.1 is not in the new Allowed Networks", (string)body["changes"][0]);
			StringAssert.StartsWith("Confirm these changes with confirm: true: ", (string)body["message"]);
			// none of it saved, the other fields neither
			Assert.AreEqual("", State.Settings.AllowedNetworks);
			Assert.AreNotEqual(7, State.Settings.MaxDownloads);
			Assert.AreSame(NetworkPolicy.Default, State.Security);

			response = Send(From("PUT", "/api/v1/config", "{\"allowedNetworks\":[\"10.1.2.3/8\"],\"maxDownloads\":7,\"confirm\":true}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			// in effect at once, saved as xg.config keeps it
			Assert.AreEqual("10.0.0.0/8", State.Settings.AllowedNetworks);
			Assert.AreEqual(7, State.Settings.MaxDownloads);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, State.Security.AllowedNetworks.Select(n => n.ToString()));
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, Body(response)["allowedNetworks"].Select(t => (string)t));
		}

		[Test]
		public void TheCallerAllowedNeedsNoConfirmation()
		{
			var response = Send(From("PUT", "/api/v1/config", "{\"allowedNetworks\":[\"10.0.0.0/8\",\"127.0.0.0/8\"]}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("10.0.0.0/8,127.0.0.0/8", State.Settings.AllowedNetworks);
			// every network again
			Assert.AreEqual(HttpStatus.OK, Send(From("PUT", "/api/v1/config", "{\"allowedNetworks\":[]}", "127.0.0.1")).StatusCode);
			Assert.AreEqual(0, State.Security.AllowedNetworks.Count);
		}

		[TestCase("{\"authenticationMethod\":\"basic\"}", "becomes Basic")]
		[TestCase("{\"authenticationMethod\":\"external\"}", "becomes External")]
		[TestCase("{\"authenticationRequired\":\"disabledForTrustedNetworks\"}", "no longer required from the Trusted Networks")]
		public void LoginChangesNeedAConfirmation(string aBody, string aWarning)
		{
			var response = Send(From("PUT", "/api/v1/config", aBody, "192.168.1.5"));
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			StringAssert.Contains(aWarning, (string)Body(response)["changes"].Single());
			Assert.AreSame(NetworkPolicy.Default, State.Security);

			response = Send(From("PUT", "/api/v1/config", aBody.TrimEnd('}') + ",\"confirm\":true}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreNotSame(NetworkPolicy.Default, State.Security);
		}

		[Test]
		public void AWrongHostNameIsNamed()
		{
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[\"xg.home.lan\",\"*.home.lan\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedHostNames: '*.home.lan' is not a host name like xg.home.lan (letters, digits, hyphens and dots, without a port or a scheme, at most 253 characters)");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[\"192.168.1.10\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedHostNames: '192.168.1.10' is an address, which skips the login already");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[\"xg.home.lan:8080\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedHostNames: 'xg.home.lan:8080' is not a host name like xg.home.lan (letters, digits, hyphens and dots, without a port or a scheme, at most 253 characters)");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[\"nas\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedHostNames: 'nas' has no dot or is localhost, which skips the login already");
			string many = string.Join(",", Enumerable.Range(1, 21).Select(i => "\"h" + i + ".lan\""));
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[" + many + "]}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedHostNames must be a list of at most 20 strings");
			Assert.AreEqual("", State.Settings.TrustedHostNames);
			Assert.AreSame(NetworkPolicy.Default, State.Security);
		}

		[Test]
		public void TrustedHostNamesAreSavedAndConfirmedWithoutTheLogin()
		{
			// while the trusted networks need the login: nothing to confirm
			var response = Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[\"XG.Home.Lan.\",\"nas.local\"]}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			CollectionAssert.AreEqual(new[] { "xg.home.lan", "nas.local" }, Body(response)["trustedHostNames"].Select(t => (string)t));
			Assert.AreEqual("xg.home.lan,nas.local", State.Settings.TrustedHostNames);
			CollectionAssert.AreEqual(new[] { "xg.home.lan", "nas.local" }, State.Security.TrustedHostNames);

			response = Send(From("PUT", "/api/v1/config", "{\"authenticationRequired\":\"disabledForTrustedNetworks\",\"confirm\":true}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());

			// one more name once the login is off
			response = Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[\"xg.home.lan\",\"nas.local\",\"media.home.lan\"]}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			StringAssert.Contains("no longer asked from the Trusted Networks under media.home.lan", (string)Body(response)["changes"].Single());
			Assert.AreEqual("xg.home.lan,nas.local", State.Settings.TrustedHostNames);
			response = Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[\"xg.home.lan\",\"nas.local\",\"media.home.lan\"],\"confirm\":true}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("xg.home.lan,nas.local,media.home.lan", State.Settings.TrustedHostNames);

			// none again
			response = Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[]}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("", State.Settings.TrustedHostNames);
			Assert.AreEqual(0, State.Security.TrustedHostNames.Count);
		}

		[Test]
		public void HostChangesAreSavedForTheNextStart()
		{
			var response = Send(From("PUT", "/api/v1/config", "{\"bindAddress\":\"127.0.0.1\",\"urlBase\":\"xg/\",\"instanceName\":\" Den \",\"webserverPort\":5557}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			var config = Body(response);
			Assert.AreEqual("127.0.0.1", (string)config["bindAddress"]);
			Assert.AreEqual("/xg", (string)config["urlBase"]);
			Assert.AreEqual("Den", (string)config["instanceName"]);
			Assert.AreEqual("/xg", State.Settings.UrlBase);
			// the running web server keeps what it started with
			Assert.AreEqual("", State.Host.UrlBase);
			Assert.AreEqual("XDCCGetarr", State.Host.InstanceName);
		}

		[Test]
		public void LetInByTheSecuritySettingsNoCookieIsNeededButTheHeaderIs()
		{
			var request = Request("GET", "/api/v1/system/status", null, false, true);
			AssertError(Send(request), HttpStatus.Unauthorized, "Not logged in");
			request.Authenticated = true;
			Assert.AreEqual(HttpStatus.OK, Send(request).StatusCode);

			// the CSRF guard stays: a page of another site could make a trusted browser change XG
			request = Request("POST", "/api/v1/servers", "{\"name\":\"irc.test\"}", false, false);
			request.Authenticated = true;
			AssertError(Send(request), HttpStatus.Forbidden, "Writes need the X-Requested-With header");
			CollectionAssert.IsEmpty(State.Servers.All);
		}

		// XG__AUTH__REQUIRED and XG__AUTH__TRUSTEDHOSTNAMES set, over the defaults of xg.config
		void FromEnvironment()
		{
			var variables = new System.Collections.Generic.Dictionary<string, string>
			{
				{ "XG__AUTH__REQUIRED", "DisabledForTrustedNetworks" },
				{ "XG__AUTH__TRUSTEDHOSTNAMES", "xg.home.lan" }
			};
			State.SecurityEnvironment = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			State.Security = SecuritySettings.PolicyFrom(State.Settings, State.SecurityEnvironment);
		}

		[Test]
		public void TheConfigNamesWhatTheEnvironmentSets()
		{
			CollectionAssert.IsEmpty(Body(Send(From("GET", "/api/v1/config", null, "10.0.0.1")))["fromEnvironment"]);
			FromEnvironment();
			var config = Body(Send(From("GET", "/api/v1/config", null, "10.0.0.1")));
			CollectionAssert.AreEqual(new[] { "authenticationRequired", "trustedHostNames" }, config["fromEnvironment"].Select(t => (string)t));
			Assert.AreEqual("disabledForTrustedNetworks", (string)config["authenticationRequired"]);
			CollectionAssert.AreEqual(new[] { "xg.home.lan" }, config["trustedHostNames"].Select(t => (string)t));
		}

		[Test]
		public void AChangeOfWhatTheEnvironmentSetsIsRefused()
		{
			FromEnvironment();
			var policy = State.Security;
			AssertError(Send(From("PUT", "/api/v1/config", "{\"authenticationRequired\":\"enabled\",\"maxDownloads\":7,\"confirm\":true}", "10.0.0.1")),
				HttpStatus.BadRequest, "authenticationRequired is set from the environment (XG__AUTH__REQUIRED): change it there");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedHostNames\":[]}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedHostNames is set from the environment (XG__AUTH__TRUSTEDHOSTNAMES): change it there");
			Assert.AreSame(policy, State.Security);
			Assert.AreNotEqual(7, State.Settings.MaxDownloads);

			// what GET gave sent back, with other changes: saved, and xg.config keeps its own values
			var response = Send(From("PUT", "/api/v1/config", "{\"authenticationRequired\":\"disabledForTrustedNetworks\",\"trustedHostNames\":[\"XG.home.lan\"]," +
				"\"trustedNetworks\":[\"10.0.0.0/8\"],\"maxDownloads\":7}", "10.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual(7, State.Settings.MaxDownloads);
			Assert.AreEqual("10.0.0.0/8", State.Settings.TrustedNetworks);
			Assert.AreEqual("Enabled", State.Settings.AuthenticationRequired);
			Assert.AreEqual("", State.Settings.TrustedHostNames);
			Assert.AreEqual(AuthenticationRequired.DisabledForTrustedNetworks, State.Security.Required);
			CollectionAssert.AreEqual(new[] { "xg.home.lan" }, State.Security.TrustedHostNames);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, State.Security.TrustedNetworks.Select(n => n.ToString()));
		}

		[Test]
		public void TheConfirmationSeesWhatTheEnvironmentSets()
		{
			FromEnvironment();
			// the login is skipped from the trusted networks already: a network more is confirmed
			var response = Send(From("PUT", "/api/v1/config", "{\"trustedNetworks\":[\"10.0.0.0/8\",\"203.0.113.0/24\"]}", "10.0.0.1"));
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			StringAssert.Contains("These networks get in without a password too: 203.0.113.0/24", (string)Body(response)["changes"].Single());
		}

		[Test]
		public void AllowedHostsWithoutTheCallersHostNeedAConfirmation()
		{
			var request = From("PUT", "/api/v1/config", "{\"allowedHosts\":[\"xg\",\"localhost\"]}", "10.0.0.1");
			request.Headers["Host"] = "xg.home.lan:5556";
			var response = Send(request);
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			StringAssert.Contains("The host this page was opened under (xg.home.lan) is not in the new Allowed Hosts", (string)Body(response)["changes"].Single());
			Assert.AreEqual("", State.Settings.AllowedHosts);

			// the caller's host listed: saved without one, and shown
			request = From("PUT", "/api/v1/config", "{\"allowedHosts\":[\"xg\",\"XG.Home.Lan.\"]}", "10.0.0.1");
			request.Headers["Host"] = "xg.home.lan:5556";
			response = Send(request);
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("xg,xg.home.lan", State.Settings.AllowedHosts);
			CollectionAssert.AreEqual(new[] { "xg", "xg.home.lan" }, Body(response)["allowedHosts"].Select(t => (string)t));

			AssertError(Send(From("PUT", "/api/v1/config", "{\"allowedHosts\":[\"xg:80\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "allowedHosts: 'xg:80' is not a host name like xg or xg.home.lan, or an IP address (without a port or a scheme)");
		}

		[Test]
		public void AuthTellsHowTheBrowserLogsIn()
		{
			var auth = Body(Send(Request("GET", "/api/v1/auth", null, false, false)));
			Assert.IsFalse((bool)auth["loggedIn"]);
			Assert.AreEqual("forms", (string)auth["authenticationMethod"]);
			Assert.IsTrue((bool)auth["loginRequired"]);

			State.Security = new NetworkPolicy(AuthenticationMethod.Basic, AuthenticationRequired.Enabled, null, null);
			var request = Request("GET", "/api/v1/auth", null, false, false);
			request.Authenticated = true;
			auth = Body(Send(request));
			Assert.IsTrue((bool)auth["loggedIn"]);
			Assert.AreEqual("basic", (string)auth["authenticationMethod"]);
			// no login page, no logout
			Assert.IsFalse((bool)auth["loginRequired"]);
		}
	}
}
