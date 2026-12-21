//
//  NetworkPolicyTest.cs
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
using System.Net;
using NUnit.Framework;
using XG.Config.Properties;
using XG.Plugin.Webserver.Security;

namespace XG.Test.Plugin.Webserver.Security
{
	/// <summary>
	/// Who skips the login, as Sonarr decides it: the client found from X-Forwarded-For as
	/// ASP.NET's ForwardedHeaders middleware finds it, and whether it is a local address.
	/// </summary>
	[TestFixture]
	public class NetworkPolicyTest
	{
		static IpNetwork[] Networks(params string[] aNetworks)
		{
			return aNetworks.Select(IpNetwork.Parse).ToArray();
		}

		static NetworkPolicy Policy(AuthenticationMethod aMethod = AuthenticationMethod.Forms, AuthenticationRequired aRequired = AuthenticationRequired.Enabled,
			string[] aTrusted = null, bool aCgnat = false)
		{
			return new NetworkPolicy(aMethod, aRequired, Networks(aTrusted ?? new string[0]), null, aCgnat);
		}

		static IPAddress Ip(string aAddress)
		{
			return IPAddress.Parse(aAddress);
		}

		static string Client(NetworkPolicy aPolicy, string aPeer, string aForwardedFor)
		{
			var caller = aPolicy.Resolve(Ip(aPeer), aForwardedFor);
			return (caller.Known ? "known " : "unknown ") + (caller.Forwarded ? "forwarded " : "direct ") + caller.Client;
		}

		[Test]
		public void TheDefaultsAreSonarrs()
		{
			var policy = NetworkPolicy.Default;
			Assert.AreEqual(AuthenticationMethod.Forms, policy.Method);
			Assert.AreEqual(AuthenticationRequired.Enabled, policy.Required);
			Assert.AreEqual(0, policy.TrustedNetworks.Count);
			Assert.AreEqual(0, policy.AllowedHosts.Count);
			Assert.IsFalse(policy.TrustCgnatIpAddresses);
			// ASP.NET's own known proxies: the host itself
			Assert.IsTrue(policy.IsKnownProxy(Ip("127.0.0.1")));
			Assert.IsTrue(policy.IsKnownProxy(Ip("::1")));
			Assert.IsTrue(policy.IsKnownProxy(Ip("::ffff:127.0.0.5")));
			Assert.IsFalse(policy.IsKnownProxy(Ip("192.168.1.5")));
			Assert.IsFalse(policy.IsKnownProxy(null));
		}

		[Test]
		public void TheSettingsDefaultsAreThePolicyDefaults()
		{
			var policy = SecuritySettings.PolicyFrom(new Settings());
			Assert.AreEqual(NetworkPolicy.Default.Method, policy.Method);
			Assert.AreEqual(NetworkPolicy.Default.Required, policy.Required);
			Assert.AreEqual(0, policy.TrustedNetworks.Count);
			Assert.AreEqual(0, policy.AllowedHosts.Count);
			Assert.IsFalse(policy.TrustCgnatIpAddresses);
		}

		[Test]
		public void AMistakeInXgConfigNeverOpensMore()
		{
			var settings = new Settings
			{
				AuthenticationMethod = "none",
				AuthenticationRequired = "never",
				TrustedNetworks = "10.0.0.0/8, nonsense, 0.0.0.0/0, ::ffff:0.0.0.0/96",
				AllowedHosts = "http://xg:5556"
			};
			var policy = SecuritySettings.PolicyFrom(settings);
			Assert.AreEqual(AuthenticationMethod.Forms, policy.Method);
			Assert.AreEqual(AuthenticationRequired.Enabled, policy.Required);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, policy.TrustedNetworks.Select(n => n.ToString()));
			// allowed hosts that are all wrong: the host itself only
			CollectionAssert.AreEqual(new[] { "localhost", "127.0.0.1", "::1" }, policy.AllowedHosts);

			settings.AuthenticationMethod = "basic";
			settings.AuthenticationRequired = "disabledforlocaladdresses";
			settings.TrustCgnatIpAddresses = true;
			policy = SecuritySettings.PolicyFrom(settings);
			Assert.AreEqual(AuthenticationMethod.Basic, policy.Method);
			Assert.AreEqual(AuthenticationRequired.DisabledForLocalAddresses, policy.Required);
			Assert.IsTrue(policy.TrustCgnatIpAddresses);
			// the name of XG 4.0 and before is unknown once migrated: Enabled
			settings.AuthenticationRequired = "DisabledForTrustedNetworks";
			Assert.AreEqual(AuthenticationRequired.Enabled, SecuritySettings.PolicyFrom(settings).Required);
			// a number is no name
			settings.AuthenticationMethod = "2";
			Assert.AreEqual(AuthenticationMethod.Forms, SecuritySettings.PolicyFrom(settings).Method);
		}

		[Test]
		public void ThePolicyIsWrittenToTheSettingsAsXgConfigKeepsIt()
		{
			var settings = new Settings();
			SecuritySettings.ApplyTo(new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.DisabledForLocalhost,
				Networks("172.18.0.0/16", "::1"), new[] { "xg", "*.example.com" }, true), settings);
			Assert.AreEqual("External", settings.AuthenticationMethod);
			Assert.AreEqual("DisabledForLocalhost", settings.AuthenticationRequired);
			Assert.AreEqual("172.18.0.0/16,::1/128", settings.TrustedNetworks);
			Assert.AreEqual("xg,*.example.com", settings.AllowedHosts);
			// Trust CGNAT IP Addresses is set in xg.config only, as in Sonarr
			Assert.IsFalse(settings.TrustCgnatIpAddresses);
		}

		[Test]
		public void TheSettingsOfXg40BecomeSonarrsOnce()
		{
			var settings = new Settings
			{
				AuthenticationRequired = "DisabledForTrustedNetworks",
				TrustedNetworks = "10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,127.0.0.0/8,::1/128,fc00::/7,fe80::/10",
				TrustedHostNames = "xg.example.com",
				AllowedNetworks = "192.168.0.0/16",
				AllowedHosts = "xg,localhost"
			};
			Assert.IsTrue(SecuritySettings.Migrate(settings));
			Assert.AreEqual("DisabledForLocalAddresses", settings.AuthenticationRequired);
			Assert.AreEqual("", settings.TrustedNetworks);
			Assert.AreEqual("", settings.TrustedHostNames);
			Assert.AreEqual("", settings.AllowedNetworks);
			Assert.AreEqual("xg,localhost", settings.AllowedHosts);
			Assert.AreEqual(SecuritySettings.CurrentVersion, settings.SecuritySettingsVersion);

			// once: Trusted Networks set later are the reverse proxies and stay
			settings.TrustedNetworks = "172.18.0.0/16";
			Assert.IsFalse(SecuritySettings.Migrate(settings));
			Assert.AreEqual("172.18.0.0/16", settings.TrustedNetworks);

			// without Allowed Hosts nothing stops DNS rebinding any more: the login is required
			foreach (string hosts in new[] { "", "*", "xg,*", "xg:80" })
			{
				var open = new Settings { AuthenticationRequired = "DisabledForTrustedNetworks", AllowedHosts = hosts };
				Assert.IsTrue(SecuritySettings.Migrate(open), hosts);
				Assert.AreEqual("Enabled", open.AuthenticationRequired, hosts);
			}

			// the environment's Allowed Hosts take precedence: * there opens what xg.config's list closed
			var overridden = new Settings { AuthenticationRequired = "DisabledForTrustedNetworks", AllowedHosts = "xg" };
			Assert.IsTrue(SecuritySettings.Migrate(overridden, new List<string>()));
			Assert.AreEqual("Enabled", overridden.AuthenticationRequired);
			var listed = new Settings { AuthenticationRequired = "DisabledForTrustedNetworks", AllowedHosts = "" };
			Assert.IsTrue(SecuritySettings.Migrate(listed, new List<string> { "xg" }));
			Assert.AreEqual("DisabledForLocalAddresses", listed.AuthenticationRequired);

			// a new install has nothing to drop
			var fresh = new Settings();
			Assert.IsTrue(SecuritySettings.Migrate(fresh));
			Assert.AreEqual("Enabled", fresh.AuthenticationRequired);
			Assert.AreEqual("", fresh.TrustedNetworks);
		}

		[Test]
		public void WithoutXForwardedForTheClientIsThePeer()
		{
			var policy = Policy();
			Assert.AreEqual("known direct 192.168.1.5", Client(policy, "192.168.1.5", null));
			Assert.AreEqual("known direct 192.168.1.5", Client(policy, "192.168.1.5", " , "));
			Assert.AreEqual("known direct 192.168.1.5", Client(policy, "::ffff:192.168.1.5", null));
			Assert.IsFalse(Caller.Direct(null).Known);
		}

		[Test]
		public void XForwardedForFromAPeerThatIsNoKnownProxyLeavesTheClientUnknown()
		{
			var policy = Policy();
			// a local peer too: the header says someone else sent the request
			Assert.AreEqual("unknown direct 192.168.1.5", Client(policy, "192.168.1.5", "192.168.1.9"));
			Assert.AreEqual("unknown direct 203.0.113.5", Client(policy, "203.0.113.5", "127.0.0.1"));
			Assert.AreEqual("unknown direct 2001:db8::1", Client(policy, "2001:db8::1", "::1"));
		}

		[Test]
		public void TheEntriesAreTakenFromTheRightWhileTheirSenderIsAKnownProxy()
		{
			var policy = Policy(aTrusted: new[] { "172.18.0.0/16" });
			// the host itself is a known proxy without being listed
			Assert.AreEqual("known forwarded 203.0.113.5", Client(policy, "127.0.0.1", "203.0.113.5"));
			Assert.AreEqual("known forwarded 192.168.1.9", Client(policy, "172.18.0.2", "192.168.1.9"));
			// a second hop that is no known proxy: what it wrote is unknown, the client is the hop
			Assert.AreEqual("unknown forwarded 10.0.0.2", Client(policy, "172.18.0.2", "192.168.1.9, 10.0.0.2"));
			// both hops known: the left-most
			Assert.AreEqual("known forwarded 192.168.1.9", Client(Policy(aTrusted: new[] { "172.18.0.0/16", "10.0.0.0/8" }), "172.18.0.2", "192.168.1.9, 10.0.0.2"));
			// ports, brackets, mapped addresses
			Assert.AreEqual("known forwarded 203.0.113.5", Client(policy, "127.0.0.1", "203.0.113.5:51234"));
			Assert.AreEqual("known forwarded 2001:db8::1", Client(policy, "::1", "[2001:db8::1]:443"));
			Assert.AreEqual("known forwarded 2001:db8::1", Client(policy, "::1", "[2001:db8::1]"));
			Assert.AreEqual("known forwarded 2001:db8::1", Client(policy, "::1", "2001:db8::1"));
			Assert.AreEqual("known forwarded 203.0.113.5", Client(policy, "::ffff:127.0.0.1", "::ffff:203.0.113.5"));
		}

		[Test]
		public void AnEntryThatIsNoAddressStopsAndLeavesTheClientUnknown()
		{
			var policy = Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses);
			foreach (string forwarded in new[] { "garbage", "192.168.1.2, garbage", "10", "[::1", "1.2.3.4:http", "fe80::1%eth0" })
			{
				var caller = policy.Resolve(Ip("127.0.0.1"), forwarded);
				Assert.IsFalse(caller.Known, forwarded);
				Assert.IsFalse(policy.LoginBypassed(caller), forwarded);
				StringAssert.StartsWith("unknown (", caller.ClientText);
			}
			// the entries right of it are taken
			Assert.AreEqual("unknown forwarded 10.0.0.2", Client(Policy(aTrusted: new[] { "10.0.0.0/8" }), "127.0.0.1", "garbage, 10.0.0.2"));
			// what it shows has no line break of a forged header
			StringAssert.DoesNotContain("\n", policy.Resolve(Ip("127.0.0.1"), "a\nb").ClientText);
		}

		[Test]
		public void LocalAddressesAreServarrs()
		{
			foreach (string address in new[] { "127.0.0.1", "127.8.9.1", "::1", "10.1.2.3", "172.16.0.1", "172.31.255.255", "192.168.1.5", "169.254.1.1",
				"::ffff:192.168.1.5", "fe80::1", "fd00::5", "fc00::1", "fec0::1" })
			{
				Assert.IsTrue(NetworkPolicy.IsLocalAddress(Ip(address)), address);
			}
			foreach (string address in new[] { "203.0.113.5", "172.15.0.1", "172.32.0.1", "100.64.0.1", "2001:db8::1", "::ffff:8.8.8.8", "0.0.0.0" })
			{
				Assert.IsFalse(NetworkPolicy.IsLocalAddress(Ip(address)), address);
			}
			Assert.IsFalse(NetworkPolicy.IsLocalAddress(null));
			Assert.IsTrue(NetworkPolicy.IsCgnatAddress(Ip("100.64.0.1")));
			Assert.IsTrue(NetworkPolicy.IsCgnatAddress(Ip("100.127.255.255")));
			Assert.IsFalse(NetworkPolicy.IsCgnatAddress(Ip("100.128.0.1")));
		}

		// for the UI, the v1 API and the hub: what each setting and client gives.
		// L: the route's own login, A: no login needed, B: by the Basic password
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, "192.168.1.5", "L")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, "127.0.0.1", "L")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, "192.168.1.5", "A")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, "127.0.0.1", "A")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, "100.64.0.1", "L")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, "203.0.113.5", "L")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalhost, "127.0.0.1", "A")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalhost, "::1", "A")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalhost, "192.168.1.5", "L")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.Enabled, "192.168.1.5", "B")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.DisabledForLocalAddresses, "192.168.1.5", "A")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.DisabledForLocalAddresses, "203.0.113.5", "B")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.DisabledForLocalhost, "192.168.1.5", "B")]
		[TestCase(AuthenticationMethod.External, AuthenticationRequired.Enabled, "203.0.113.5", "A")]
		[TestCase(AuthenticationMethod.External, AuthenticationRequired.DisabledForLocalAddresses, "203.0.113.5", "A")]
		public void EveryModeForEveryClientAndRoute(AuthenticationMethod aMethod, AuthenticationRequired aRequired, string aClient, string aExpected)
		{
			var policy = Policy(aMethod, aRequired, new[] { "172.18.0.0/16" });
			// direct, and behind a trusted proxy that names the client
			foreach (var caller in new[] { Caller.Direct(Ip(aClient)), policy.Resolve(Ip("172.18.0.2"), aClient) })
			{
				foreach (var kind in new[] { RouteKind.Ui, RouteKind.V1, RouteKind.Hub })
				{
					string name = aMethod + " " + aRequired + " " + caller + " " + kind;
					foreach (bool? password in new bool?[] { null, false, true })
					{
						var expected = aExpected == "L" ? Verdict.Login
							: aExpected == "A" ? Verdict.Authenticated
							: password == null ? Verdict.Challenge : password.Value ? Verdict.Authenticated : Verdict.WrongPassword;
						Assert.AreEqual(expected, policy.Decide(kind, caller, password), name + " password " + password);
					}
				}
				// the API of Prowlarr, Sonarr and Radarr always takes its key, never the login
				foreach (bool? password in new bool?[] { null, false, true })
				{
					Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.Compat, caller, password), aMethod + " " + aRequired + " " + caller + " compat");
				}
			}
		}

		[Test]
		public void CgnatAddressesAreLocalWhenTrusted()
		{
			var caller = Caller.Direct(Ip("100.100.1.2"));
			Assert.IsFalse(Policy(aRequired: AuthenticationRequired.DisabledForLocalAddresses).LoginBypassed(caller));
			Assert.IsTrue(Policy(aRequired: AuthenticationRequired.DisabledForLocalAddresses, aCgnat: true).LoginBypassed(caller));
			Assert.IsFalse(Policy(aRequired: AuthenticationRequired.Enabled, aCgnat: true).LoginBypassed(caller));
			Assert.IsFalse(Policy(aRequired: AuthenticationRequired.DisabledForLocalhost, aCgnat: true).LoginBypassed(caller));
		}

		[Test]
		public void AClientThatIsNotKnownNeedsTheLogin()
		{
			var policy = Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses);
			// a proxy that is not in the Trusted Networks: its requests carry X-Forwarded-For
			Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.V1, policy.Resolve(Ip("172.18.0.2"), "192.168.1.9"), null));
			// a client on the internet can not make itself local with a header of its own
			Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.V1, policy.Resolve(Ip("203.0.113.5"), "127.0.0.1"), null));
			Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.V1, policy.Resolve(Ip("127.0.0.1"), "192.168.1.5, 203.0.113.5"), null));
			// nor through a trusted proxy that passes on what it got
			var behind = Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, new[] { "172.18.0.0/16" });
			Assert.AreEqual(Verdict.Login, behind.Decide(RouteKind.V1, behind.Resolve(Ip("172.18.0.2"), "192.168.1.5, 203.0.113.5"), null));
			Assert.AreEqual(Verdict.Authenticated, behind.Decide(RouteKind.V1, behind.Resolve(Ip("172.18.0.2"), "192.168.1.5"), null));
		}
	}
}
