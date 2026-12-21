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
using XG.Business.Helper;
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
			foreach (string name in new[] { "BindAddress", "UrlBase", "InstanceName", "ApplicationUrl", "AuthenticationMethod", "AuthenticationRequired", "TrustedNetworks", "TrustedHostNames", "AllowedNetworks", "AllowedHosts", "CertificateValidation", "TrustCgnatIpAddresses", "MaxDownloads", "WebserverPort" })
			{
				var property = settings.Properties[name];
				settings[name] = System.ComponentModel.TypeDescriptor.GetConverter(property.PropertyType).ConvertFromInvariantString((string)property.DefaultValue);
			}
			settings.Save();
			CertificateValidation.Mode = CertificateValidationType.Enabled;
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
			Assert.AreEqual("", (string)config["applicationUrl"]);
			Assert.AreEqual("forms", (string)config["authenticationMethod"]);
			Assert.AreEqual("enabled", (string)config["authenticationRequired"]);
			CollectionAssert.IsEmpty(config["trustedNetworks"]);
			CollectionAssert.IsEmpty(config["allowedHosts"]);
			Assert.IsNull(config["allowedNetworks"]);
			Assert.IsNull(config["trustedHostNames"]);
			// behind the proxy on the host, always a known one: the client it names
			Assert.AreEqual("203.0.113.5", (string)config["clientAddress"]);
			Assert.AreEqual("127.0.0.1", (string)config["proxyAddress"]);

			// a header from a peer that is no known proxy: the peer
			config = Body(Send(From("GET", "/api/v1/config", null, "203.0.113.9", "10.0.0.1")));
			Assert.AreEqual("203.0.113.9", (string)config["clientAddress"]);
			Assert.AreEqual(JTokenType.Null, config["proxyAddress"].Type);
		}

		[Test]
		public void AWrongValueIsNamed()
		{
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedNetworks\":[\"10.0.0.0/8\",\"10.0.0/33\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedNetworks: '10.0.0/33' is not a network like 172.18.0.0/16, fd00::/8 or a single address");
			foreach (string every in new[] { "0.0.0.0/0", "::/0", "::ffff:0.0.0.0/96" })
			{
				AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedNetworks\":[\"" + every + "\"]}", "10.0.0.1")),
					HttpStatus.BadRequest, "trustedNetworks: '" + (every == "::/0" ? "::/0" : "0.0.0.0/0") + "' is every address, not a reverse proxy: name the network your proxy is on");
			}
			AssertError(Send(From("PUT", "/api/v1/config", "{\"trustedNetworks\":\"10.0.0.0/8\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "trustedNetworks must be a list of at most 100 strings");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"authenticationMethod\":\"none\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "authenticationMethod must be one of forms, basic, external");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"authenticationRequired\":\"disabledForTrustedNetworks\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "authenticationRequired must be one of enabled, disabledForLocalAddresses, disabledForLocalhost");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"urlBase\":\"/x y\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "urlBase: '/x y' is not a path like /xg: letters, digits and - . _ ~ between its slashes");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"bindAddress\":\"example.org\"}", "10.0.0.1")),
				HttpStatus.BadRequest, "bindAddress: 'example.org' is not an IP address, localhost or *");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"allowedHosts\":[\"xg:80\"]}", "10.0.0.1")),
				HttpStatus.BadRequest, "allowedHosts: 'xg:80' is not a host name like xg or xg.example.com, *.example.com, an IP address (without a port or a scheme) or *");
			// nothing of a refused change is applied
			Assert.AreEqual("", State.Settings.TrustedNetworks);
			Assert.AreSame(NetworkPolicy.Default, State.Security);
		}

		[Test]
		public void TheFieldsOfXg40AreIgnored()
		{
			var response = Send(From("PUT", "/api/v1/config", "{\"allowedNetworks\":[\"10.0.0.0/8\"],\"trustedHostNames\":[\"xg.example.com\"]}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("", State.Settings.AllowedNetworks);
			Assert.AreEqual("", State.Settings.TrustedHostNames);
		}

		[Test]
		public void ProxiesAreSavedAndInEffectAtOnce()
		{
			var response = Send(From("PUT", "/api/v1/config", "{\"trustedNetworks\":[\"172.18.1.2/16\"],\"maxDownloads\":7}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("172.18.0.0/16", State.Settings.TrustedNetworks);
			Assert.AreEqual(7, State.Settings.MaxDownloads);
			CollectionAssert.AreEqual(new[] { "172.18.0.0/16" }, State.Security.TrustedNetworks.Select(n => n.ToString()));
			CollectionAssert.AreEqual(new[] { "172.18.0.0/16" }, Body(response)["trustedNetworks"].Select(t => (string)t));
			// the proxy now names the client
			var config = Body(Send(From("GET", "/api/v1/config", null, "172.18.0.2", "192.168.1.9")));
			Assert.AreEqual("192.168.1.9", (string)config["clientAddress"]);
			Assert.AreEqual("172.18.0.2", (string)config["proxyAddress"]);
		}

		[TestCase("{\"authenticationMethod\":\"basic\"}", "becomes Basic")]
		[TestCase("{\"authenticationMethod\":\"external\"}", "becomes External")]
		[TestCase("{\"authenticationRequired\":\"disabledForLocalAddresses\"}", "no longer required from local addresses")]
		[TestCase("{\"authenticationRequired\":\"disabledForLocalhost\"}", "no longer required from this host itself")]
		public void LoginChangesNeedAConfirmation(string aBody, string aWarning)
		{
			var response = Send(From("PUT", "/api/v1/config", aBody, "192.168.1.5"));
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			var body = Body(response);
			Assert.IsTrue((bool)body["confirmationRequired"]);
			// the login skipped under any host asks about DNS rebinding too
			StringAssert.Contains(aWarning, (string)body["changes"][0]);
			StringAssert.StartsWith("Confirm these changes with confirm: true: ", (string)body["message"]);
			Assert.AreSame(NetworkPolicy.Default, State.Security);

			response = Send(From("PUT", "/api/v1/config", aBody.TrimEnd('}') + ",\"confirm\":true}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreNotSame(NetworkPolicy.Default, State.Security);
		}

		[Test]
		public void CertificateValidationIsShownAndChecked()
		{
			Assert.AreEqual("enabled", (string)Body(Send(From("GET", "/api/v1/config", null, "127.0.0.1")))["certificateValidation"]);
			AssertError(Send(From("PUT", "/api/v1/config", "{\"certificateValidation\":\"off\"}", "127.0.0.1")),
				HttpStatus.BadRequest, "certificateValidation must be one of enabled, disabledForLocalAddresses, disabled");
			Assert.AreEqual(CertificateValidationType.Enabled, CertificateValidation.Mode);
		}

		[TestCase("disabledForLocalAddresses", CertificateValidationType.DisabledForLocalAddresses, "or makes a server's name resolve to a local address")]
		[TestCase("disabled", CertificateValidationType.Disabled, "no certificate is checked")]
		public void LoweringCertificateValidationNeedsAConfirmation(string aValue, CertificateValidationType aMode, string aWarning)
		{
			string body = "{\"certificateValidation\":\"" + aValue + "\"}";
			var response = Send(From("PUT", "/api/v1/config", body, "127.0.0.1"));
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			var answer = Body(response);
			Assert.IsTrue((bool)answer["confirmationRequired"]);
			Assert.AreEqual(1, answer["changes"].Count());
			StringAssert.Contains(aWarning, (string)answer["changes"][0]);
			Assert.AreEqual(CertificateValidationType.Enabled, CertificateValidation.Mode);

			response = Send(From("PUT", "/api/v1/config", body.TrimEnd('}') + ",\"confirm\":true}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual(aValue, (string)Body(response)["certificateValidation"]);
			Assert.AreEqual(aMode, CertificateValidation.Mode);
			Assert.AreEqual(aMode.ToString(), State.Settings.CertificateValidation);

			// raising it needs none
			response = Send(From("PUT", "/api/v1/config", "{\"certificateValidation\":\"enabled\"}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual(CertificateValidationType.Enabled, CertificateValidation.Mode);
			Assert.AreEqual("Enabled", State.Settings.CertificateValidation);
		}

		[Test]
		public void CertificateAndLoginWarningsAreConfirmedTogether()
		{
			CertificateValidation.Mode = CertificateValidationType.DisabledForLocalAddresses;
			var response = Send(From("PUT", "/api/v1/config", "{\"certificateValidation\":\"disabled\",\"authenticationMethod\":\"basic\"}", "192.168.1.5"));
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			var changes = Body(response)["changes"].Select(c => (string)c).ToList();
			Assert.AreEqual(2, changes.Count, string.Join(" ", changes));
			StringAssert.Contains("becomes Basic", changes[0]);
			StringAssert.Contains("Certificate Validation becomes Disabled:", changes[1]);
			Assert.AreSame(NetworkPolicy.Default, State.Security);
			Assert.AreEqual(CertificateValidationType.DisabledForLocalAddresses, CertificateValidation.Mode);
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
		public void TheApplicationUrlIsCheckedAndSaved()
		{
			AssertError(Send(From("PUT", "/api/v1/config", "{\"applicationUrl\":\"xg.example.com\",\"instanceName\":\"Den\"}", "127.0.0.1")),
				HttpStatus.BadRequest, "applicationUrl: 'xg.example.com' is not a URL like https://xg.example.com:5556/xg: http(s)://, a host, an optional port and URL base, without a user name, password, query or fragment");
			// nothing of a refused change is applied
			Assert.AreEqual("", State.Settings.ApplicationUrl);
			Assert.AreEqual("XDCCGetarr", State.Settings.InstanceName);

			var response = Send(From("PUT", "/api/v1/config", "{\"applicationUrl\":\" https://xg.example.com/xg \"}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("https://xg.example.com/xg", (string)Body(response)["applicationUrl"]);
			Assert.AreEqual("https://xg.example.com/xg", State.Settings.ApplicationUrl);
			Assert.AreEqual("https://xg.example.com/xg", XG.Plugin.Webserver.Connect.ConnectContext.From(State.Settings).ApplicationUrl);

			response = Send(From("PUT", "/api/v1/config", "{\"applicationUrl\":\"\"}", "127.0.0.1"));
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("", State.Settings.ApplicationUrl);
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

		// XG__AUTH__REQUIRED and XG__SERVER__ALLOWEDHOSTS set, over the defaults of xg.config
		void FromEnvironment()
		{
			var variables = new System.Collections.Generic.Dictionary<string, string>
			{
				{ "XG__AUTH__REQUIRED", "DisabledForLocalAddresses" },
				{ "XG__SERVER__ALLOWEDHOSTS", "xg.example.com" }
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
			CollectionAssert.AreEqual(new[] { "authenticationRequired", "allowedHosts" }, config["fromEnvironment"].Select(t => (string)t));
			Assert.AreEqual("disabledForLocalAddresses", (string)config["authenticationRequired"]);
			CollectionAssert.AreEqual(new[] { "xg.example.com" }, config["allowedHosts"].Select(t => (string)t));
		}

		[Test]
		public void AChangeOfWhatTheEnvironmentSetsIsRefused()
		{
			FromEnvironment();
			var policy = State.Security;
			AssertError(Send(From("PUT", "/api/v1/config", "{\"authenticationRequired\":\"enabled\",\"maxDownloads\":7,\"confirm\":true}", "10.0.0.1")),
				HttpStatus.BadRequest, "authenticationRequired is set from the environment (XG__AUTH__REQUIRED): change it there");
			AssertError(Send(From("PUT", "/api/v1/config", "{\"allowedHosts\":[]}", "10.0.0.1")),
				HttpStatus.BadRequest, "allowedHosts is set from the environment (XG__SERVER__ALLOWEDHOSTS): change it there");
			Assert.AreSame(policy, State.Security);
			Assert.AreNotEqual(7, State.Settings.MaxDownloads);

			// what GET gave sent back, with other changes: saved, and xg.config keeps its own values
			var request = From("PUT", "/api/v1/config", "{\"authenticationRequired\":\"disabledForLocalAddresses\",\"allowedHosts\":[\"XG.example.com\"]," +
				"\"authenticationMethod\":\"forms\",\"maxDownloads\":7}", "10.0.0.1");
			request.Headers["Host"] = "xg.example.com";
			var response = Send(request);
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual(7, State.Settings.MaxDownloads);
			Assert.AreEqual("Enabled", State.Settings.AuthenticationRequired);
			Assert.AreEqual("", State.Settings.AllowedHosts);
			Assert.AreEqual(AuthenticationRequired.DisabledForLocalAddresses, State.Security.Required);
			CollectionAssert.AreEqual(new[] { "xg.example.com" }, State.Security.AllowedHosts);
		}

		[Test]
		public void TheConfirmationSeesWhatTheEnvironmentSets()
		{
			FromEnvironment();
			// the login is skipped for local addresses already: a proxy more is confirmed
			var request = From("PUT", "/api/v1/config", "{\"trustedNetworks\":[\"203.0.113.0/24\"]}", "10.0.0.1");
			request.Headers["Host"] = "xg.example.com";
			var response = Send(request);
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			StringAssert.Contains("XG believes X-Forwarded-For from 203.0.113.0/24 too", (string)Body(response)["changes"].Single());
		}

		[Test]
		public void AllowedHostsWithoutTheCallersHostNeedAConfirmation()
		{
			var request = From("PUT", "/api/v1/config", "{\"allowedHosts\":[\"xg\",\"localhost\"]}", "10.0.0.1");
			request.Headers["Host"] = "xg.example.com:5556";
			var response = Send(request);
			Assert.AreEqual(HttpStatus.BadRequest, response.StatusCode);
			StringAssert.Contains("The host this page was opened under (xg.example.com) is not in the new Allowed Hosts", (string)Body(response)["changes"].Single());
			Assert.AreEqual("", State.Settings.AllowedHosts);

			// the caller's host listed: saved without one, and shown
			request = From("PUT", "/api/v1/config", "{\"allowedHosts\":[\"xg\",\"XG.Example.Com.\",\"*.example.org\"]}", "10.0.0.1");
			request.Headers["Host"] = "xg.example.com:5556";
			response = Send(request);
			Assert.AreEqual(HttpStatus.OK, response.StatusCode, response.BodyText());
			Assert.AreEqual("xg,xg.example.com,*.example.org", State.Settings.AllowedHosts);
			CollectionAssert.AreEqual(new[] { "xg", "xg.example.com", "*.example.org" }, Body(response)["allowedHosts"].Select(t => (string)t));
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
	
		[Test]
		public void AuthTellsWhoIsInWhetherThePasswordIsStillTheDefault()
		{
			// the fixture's hash is of the default password
			var stranger = Body(Send(Request("GET", "/api/v1/auth", null, false, false)));
			Assert.IsNull(stranger["passwordIsDefault"], "nothing for whom is not in");

			var cookie = Body(Send(Request("GET", "/api/v1/auth", null, true, false)));
			Assert.IsTrue((bool)cookie["passwordIsDefault"]);
			StringAssert.DoesNotContain(Hash, cookie.ToString());

			// the login skipped (a local address): the case the first-start setup protects
			var request = Request("GET", "/api/v1/auth", null, false, false);
			request.Authenticated = true;
			Assert.IsTrue((bool)Body(Send(request))["passwordIsDefault"]);

			// the default is no new password
			var again = Send(Request("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"xgisgreat\"}"));
			Assert.AreEqual(HttpStatus.BadRequest, again.StatusCode);
			StringAssert.Contains(PasswordChange.DefaultRefused, again.BodyText());

			// an own password, as the first-start setup saves it: never again
			var saved = Send(Request("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"an own one\"}"));
			Assert.AreEqual(HttpStatus.NoContent, saved.StatusCode, saved.BodyText());
			Assert.IsTrue(State.Credentials.VerifyAsync("xdccgetarr", "an own one").Result);
			Assert.IsTrue(State.IsLoggedIn(TicketOf(saved)));
			Assert.IsFalse(State.IsLoggedIn(Hash), "every other browser logs in again");
			request = Request("GET", "/api/v1/auth", null, false, false);
			request.Authenticated = true;
			Assert.IsFalse((bool)Body(Send(request))["passwordIsDefault"]);
		}
	}
}
