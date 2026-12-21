//
//  SecurityChangeTest.cs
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
using System.Linq;
using System.Net;
using System.Text;
using NUnit.Framework;
using XG.Plugin.Webserver.Security;

namespace XG.Test.Plugin.Webserver.Security
{
	/// <summary>
	/// Which changes of the security settings must be confirmed: what locks the one who makes it out, or opens XG wider.
	/// </summary>
	[TestFixture]
	public class SecurityChangeTest
	{
		// Forms, Enabled, the page's host xg allowed
		static readonly NetworkPolicy Current = new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, null, new[] { "xg" });

		static NetworkPolicy With(AuthenticationMethod? aMethod = null, AuthenticationRequired? aRequired = null, string aTrusted = null, string aHosts = null,
			NetworkPolicy aFrom = null, bool? aCgnat = null)
		{
			var from = aFrom ?? Current;
			var invalid = new System.Collections.Generic.List<string>();
			return new NetworkPolicy(aMethod ?? from.Method, aRequired ?? from.Required,
				aTrusted != null ? IpNetwork.ParseList(aTrusted, invalid) : from.TrustedNetworks,
				aHosts != null ? AllowedHosts.ParseList(IpNetwork.Split(aHosts), invalid) : from.AllowedHosts,
				aCgnat ?? from.TrustCgnatIpAddresses);
		}

		static string[] Warnings(NetworkPolicy aNext, string aPeer = "192.168.1.5", string aForwardedFor = null, NetworkPolicy aCurrent = null, string aHost = "xg:5556")
		{
			return SecurityChange.Warnings(aCurrent ?? Current, aNext, IPAddress.Parse(aPeer), aForwardedFor, aHost).ToArray();
		}

		[Test]
		public void NoChangeAndHarmlessChangesNeedNoConfirmation()
		{
			CollectionAssert.IsEmpty(Warnings(Current));
			// the page's host stays allowed
			CollectionAssert.IsEmpty(Warnings(With(aHosts: "xg,localhost")));
			// proxies while the login is required everywhere
			CollectionAssert.IsEmpty(Warnings(With(aTrusted: "172.18.0.0/16")));
			// back to the login page
			CollectionAssert.IsEmpty(Warnings(With(AuthenticationMethod.Forms), aCurrent: With(AuthenticationMethod.Basic)));
			// from local addresses to the host itself only: narrower
			var local = With(aRequired: AuthenticationRequired.DisabledForLocalAddresses);
			CollectionAssert.IsEmpty(Warnings(With(aRequired: AuthenticationRequired.DisabledForLocalhost), "127.0.0.1", aCurrent: local));
		}

		[Test]
		public void AllowedHostsWithoutThePagesHostLockItOut()
		{
			var warning = Warnings(With(aHosts: "xg.example.com"), aHost: "xg:5556").Single();
			StringAssert.Contains("(xg) is not in the new Allowed Hosts", warning);
			// unchanged lists are not said again
			var hosts = With(aHosts: "xg.example.com");
			CollectionAssert.IsEmpty(Warnings(hosts, aCurrent: hosts, aHost: "xg:5556"));
			// a wildcard and * count
			CollectionAssert.IsEmpty(Warnings(With(aHosts: "*.example.com"), aHost: "xg.example.com"));
			CollectionAssert.IsEmpty(Warnings(With(aHosts: "*"), aHost: "anything"));
		}

		[Test]
		public void BasicAndExternalAreConfirmed()
		{
			StringAssert.Contains("becomes Basic", Warnings(With(AuthenticationMethod.Basic)).Single());
			StringAssert.Contains("becomes External", Warnings(With(AuthenticationMethod.External)).Single());
		}

		[Test]
		public void NoLoginForLocalAddressesIsConfirmed()
		{
			var local = With(aRequired: AuthenticationRequired.DisabledForLocalAddresses);
			StringAssert.Contains("no longer required from local addresses", Warnings(local).Single());
			StringAssert.Contains("100.64.0.0/10", Warnings(With(aRequired: AuthenticationRequired.DisabledForLocalAddresses, aCgnat: true)).Single());
			StringAssert.Contains("no longer required from this host itself", Warnings(With(aRequired: AuthenticationRequired.DisabledForLocalhost), "127.0.0.1").Single());
			// from the host itself to every local address: wider
			var localhost = With(aRequired: AuthenticationRequired.DisabledForLocalhost);
			StringAssert.Contains("no longer required from local addresses", Warnings(local, "127.0.0.1", aCurrent: localhost).Single());
		}

		[Test]
		public void SkippingTheLoginUnderAnyHostIsConfirmed()
		{
			const string Rebinding = "DNS rebinding";
			// the login skipped while any host is allowed
			var any = With(aHosts: "");
			var warnings = Warnings(With(aRequired: AuthenticationRequired.DisabledForLocalAddresses, aFrom: any), aCurrent: any);
			Assert.AreEqual(2, warnings.Length);
			StringAssert.Contains("Any host is allowed while the login is skipped for local addresses", warnings[1]);
			StringAssert.Contains(Rebinding, warnings[1]);
			StringAssert.Contains("skipped for this host itself", Warnings(With(aRequired: AuthenticationRequired.DisabledForLocalhost, aFrom: any), "127.0.0.1", aCurrent: any)[1]);
			// any host while the login is skipped: empty or *
			var local = With(aRequired: AuthenticationRequired.DisabledForLocalAddresses);
			foreach (string hosts in new[] { "", "*", "xg,*" })
			{
				StringAssert.Contains(Rebinding, Warnings(With(aHosts: hosts, aFrom: local), aCurrent: local).Single(), hosts);
			}
			// already so, or with Allowed Hosts, or External: not asked
			var open = With(aHosts: "", aFrom: local);
			CollectionAssert.IsEmpty(Warnings(With(aTrusted: "", aFrom: open), aCurrent: open));
			CollectionAssert.IsEmpty(Warnings(With(aHosts: "xg,localhost", aFrom: local), aCurrent: local));
			StringAssert.DoesNotContain(Rebinding, string.Join(" ", Warnings(With(AuthenticationMethod.External, AuthenticationRequired.DisabledForLocalAddresses, aHosts: ""), aCurrent: any)));
		}

		[Test]
		public void NewProxiesAreConfirmedWhileTheLoginIsSkipped()
		{
			var local = With(aRequired: AuthenticationRequired.DisabledForLocalAddresses);
			var warning = Warnings(With(aTrusted: "172.18.0.0/16,203.0.113.0/24", aFrom: local), aCurrent: local).Single();
			StringAssert.Contains("X-Forwarded-For from 172.18.0.0/16, 203.0.113.0/24", warning);
			// fewer: nothing to confirm
			var proxied = With(aTrusted: "172.18.0.0/16,203.0.113.0/24", aFrom: local);
			CollectionAssert.IsEmpty(Warnings(With(aTrusted: "172.18.0.0/16", aFrom: local), aCurrent: proxied));
		}

		[Test]
		public void LosingTheBypassIsSaid()
		{
			var local = With(aRequired: AuthenticationRequired.DisabledForLocalAddresses);
			StringAssert.Contains("192.168.1.5 will need the web password", Warnings(With(aRequired: AuthenticationRequired.Enabled, aFrom: local), aCurrent: local).Single());
			// a proxy that is no longer trusted: its clients are unknown now
			var proxied = With(aTrusted: "172.18.0.0/16", aFrom: local);
			StringAssert.Contains("will need the web password", Warnings(local, "172.18.0.2", "192.168.1.9", aCurrent: proxied).Single());
		}

		[Test]
		public void TheBasicUsernameEndsAtTheFirstColon()
		{
			Func<string, string> header = aText => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(aText));
			Func<string, string> parsed = aHeader =>
			{
				string username, password;
				return BasicCredentials.TryParse(aHeader, out username, out password) ? username + "|" + password : null;
			};
			Assert.AreEqual("admin|xgisgreat", parsed(header("admin:xgisgreat")));
			Assert.AreEqual("|pa:ss", parsed(header(":pa:ss")));
			Assert.AreEqual("ü|pässwört", parsed(header("ü:pässwört")));
			Assert.AreEqual("a|xgisgreat", parsed("basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("a:xgisgreat"))));
			Assert.IsNull(parsed(header("nocolon")));
			Assert.IsNull(parsed("Basic !!!"));
			Assert.IsNull(parsed("Bearer abc"));
			Assert.IsNull(parsed(null));
			Assert.AreEqual("Basic realm=\"XDCCGetarr\"", BasicCredentials.Challenge);
		}
	}
}
