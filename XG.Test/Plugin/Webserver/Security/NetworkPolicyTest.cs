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
using System.Linq;
using System.Net;
using NUnit.Framework;
using XG.Config.Properties;
using XG.Plugin.Webserver.Security;

namespace XG.Test.Plugin.Webserver.Security
{
	/// <summary>
	/// Who gets in, by the networks a request comes from and the authentication settings.
	/// </summary>
	[TestFixture]
	public class NetworkPolicyTest
	{
		static IpNetwork[] Networks(params string[] aNetworks)
		{
			return aNetworks.Select(IpNetwork.Parse).ToArray();
		}

		static NetworkPolicy Policy(AuthenticationMethod aMethod = AuthenticationMethod.Forms, AuthenticationRequired aRequired = AuthenticationRequired.Enabled, string[] aAllowed = null)
		{
			return new NetworkPolicy(aMethod, aRequired, Networks(NetworkPolicy.DefaultTrustedNetworks), Networks(aAllowed ?? new string[0]));
		}

		static IPAddress Ip(string aAddress)
		{
			return IPAddress.Parse(aAddress);
		}

		static string Client(NetworkPolicy aPolicy, string aPeer, string aForwardedFor)
		{
			var caller = aPolicy.Resolve(Ip(aPeer), aForwardedFor);
			return (caller.Forwarded ? "forwarded " : "direct ") + (caller.Client != null ? caller.Client.ToString() : "unknown");
		}

		[Test]
		public void TheDefaultsTrustThePrivateNetworksAndAllowEveryNetwork()
		{
			var policy = NetworkPolicy.Default;
			Assert.AreEqual(AuthenticationMethod.Forms, policy.Method);
			Assert.AreEqual(AuthenticationRequired.Enabled, policy.Required);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8", "::1/128", "fc00::/7", "fe80::/10" },
				policy.TrustedNetworks.Select(n => n.ToString()));
			Assert.AreEqual(0, policy.AllowedNetworks.Count);
			foreach (string address in new[] { "10.1.2.3", "172.20.0.1", "192.168.1.5", "127.0.0.1", "::1", "fd00::5", "fe80::1", "::ffff:192.168.1.5" })
			{
				Assert.IsTrue(policy.IsTrusted(Ip(address)), address);
			}
			foreach (string address in new[] { "203.0.113.5", "172.32.0.1", "2001:db8::1", "::ffff:8.8.8.8" })
			{
				Assert.IsFalse(policy.IsTrusted(Ip(address)), address);
				Assert.IsTrue(policy.IsAllowed(Caller.Direct(Ip(address))), address);
			}
			Assert.IsFalse(policy.IsTrusted(null));
		}

		[Test]
		public void TheSettingsDefaultsAreThePolicyDefaults()
		{
			var policy = SecuritySettings.PolicyFrom(new Settings());
			Assert.AreEqual(NetworkPolicy.Default.Method, policy.Method);
			Assert.AreEqual(NetworkPolicy.Default.Required, policy.Required);
			CollectionAssert.AreEqual(NetworkPolicy.Default.TrustedNetworks, policy.TrustedNetworks);
			Assert.AreEqual(0, policy.AllowedNetworks.Count);
		}

		[Test]
		public void AMistakeInXgConfigNeverOpensMore()
		{
			var settings = new Settings
			{
				AuthenticationMethod = "none",
				AuthenticationRequired = "never",
				TrustedNetworks = "10.0.0.0/8, nonsense",
				AllowedNetworks = "10.0.0.0/33"
			};
			var policy = SecuritySettings.PolicyFrom(settings);
			Assert.AreEqual(AuthenticationMethod.Forms, policy.Method);
			Assert.AreEqual(AuthenticationRequired.Enabled, policy.Required);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, policy.TrustedNetworks.Select(n => n.ToString()));
			// allowed networks that are all wrong: the host itself only
			CollectionAssert.AreEqual(new[] { "127.0.0.0/8", "::1/128" }, policy.AllowedNetworks.Select(n => n.ToString()));

			settings.AuthenticationMethod = "basic";
			settings.AuthenticationRequired = "disabledfortrustednetworks";
			settings.AllowedNetworks = "10.0.0.0/8,oops";
			policy = SecuritySettings.PolicyFrom(settings);
			Assert.AreEqual(AuthenticationMethod.Basic, policy.Method);
			Assert.AreEqual(AuthenticationRequired.DisabledForTrustedNetworks, policy.Required);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, policy.AllowedNetworks.Select(n => n.ToString()));
			// a number is no name
			settings.AuthenticationMethod = "2";
			Assert.AreEqual(AuthenticationMethod.Forms, SecuritySettings.PolicyFrom(settings).Method);
		}

		[Test]
		public void ThePolicyIsWrittenToTheSettingsAsXgConfigKeepsIt()
		{
			var settings = new Settings();
			SecuritySettings.ApplyTo(new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.DisabledForTrustedNetworks,
				Networks("10.0.0.0/8", "::1"), Networks("192.168.1.0/24")), settings);
			Assert.AreEqual("External", settings.AuthenticationMethod);
			Assert.AreEqual("DisabledForTrustedNetworks", settings.AuthenticationRequired);
			Assert.AreEqual("10.0.0.0/8,::1/128", settings.TrustedNetworks);
			Assert.AreEqual("192.168.1.0/24", settings.AllowedNetworks);
		}

		[Test]
		public void XForwardedForIsIgnoredFromAPeerThatIsNotTrusted()
		{
			var policy = Policy();
			Assert.AreEqual("direct 203.0.113.5", Client(policy, "203.0.113.5", "127.0.0.1"));
			Assert.AreEqual("direct 203.0.113.5", Client(policy, "203.0.113.5", "10.0.0.1, 127.0.0.1"));
			Assert.AreEqual("direct 2001:db8::1", Client(policy, "2001:db8::1", "::1"));
		}

		[Test]
		public void BehindATrustedProxyTheClientIsTheRightMostAddressThatIsNotTrusted()
		{
			var policy = Policy();
			Assert.AreEqual("direct 127.0.0.1", Client(policy, "127.0.0.1", null));
			Assert.AreEqual("direct 127.0.0.1", Client(policy, "127.0.0.1", " , "));
			Assert.AreEqual("forwarded 203.0.113.5", Client(policy, "127.0.0.1", "203.0.113.5"));
			// what the client wrote itself is left of what the proxies wrote
			Assert.AreEqual("forwarded 203.0.113.5", Client(policy, "172.17.0.1", "192.168.1.9, 203.0.113.5, 10.0.0.2"));
			Assert.AreEqual("forwarded 203.0.113.5", Client(policy, "172.17.0.1", "1.1.1.1,203.0.113.5"));
			// all of them trusted: the left-most
			Assert.AreEqual("forwarded 192.168.1.9", Client(policy, "172.17.0.1", "192.168.1.9, 10.0.0.2"));
			// ports, brackets, mapped addresses
			Assert.AreEqual("forwarded 203.0.113.5", Client(policy, "127.0.0.1", "203.0.113.5:51234"));
			Assert.AreEqual("forwarded 2001:db8::1", Client(policy, "::1", "[2001:db8::1]:443"));
			Assert.AreEqual("forwarded 2001:db8::1", Client(policy, "::1", "[2001:db8::1]"));
			Assert.AreEqual("forwarded 2001:db8::1", Client(policy, "::1", "2001:db8::1"));
			Assert.AreEqual("forwarded 203.0.113.5", Client(policy, "::ffff:127.0.0.1", "::ffff:203.0.113.5"));
		}

		[Test]
		public void AnEntryThatIsNoAddressIsAClientNobodyKnows()
		{
			var policy = Policy(aAllowed: new[] { "0.0.0.0/0", "::/0" });
			foreach (string forwarded in new[] { "garbage", "203.0.113.5, unknown", "garbage, 192.168.1.2", "10", "[::1", "1.2.3.4:http", "fe80::1%eth0" })
			{
				var caller = policy.Resolve(Ip("127.0.0.1"), forwarded);
				Assert.IsNull(caller.Client, forwarded);
				Assert.IsTrue(caller.Forwarded, forwarded);
				Assert.IsFalse(policy.IsAllowed(caller), forwarded);
				Assert.IsFalse(Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks).LoginBypassed(caller), forwarded);
				StringAssert.StartsWith("unknown (", caller.ClientText);
			}
			// what it shows has no line break of a forged header
			StringAssert.DoesNotContain("\n", policy.Resolve(Ip("127.0.0.1"), "a\nb").ClientText);
		}

		[Test]
		public void OutsideTheAllowedNetworksEverythingIsForbidden()
		{
			var policy = Policy(aAllowed: new[] { "10.0.0.0/8" });
			foreach (RouteKind kind in Enum.GetValues(typeof(RouteKind)))
			{
				Assert.AreEqual(Verdict.Forbidden, policy.Decide(kind, Caller.Direct(Ip("127.0.0.1")), true), kind.ToString());
				Assert.AreEqual(Verdict.Forbidden, policy.Decide(kind, Caller.Direct(Ip("::ffff:127.0.0.1")), null), kind.ToString());
				Assert.AreEqual(Verdict.Forbidden, policy.Decide(kind, Caller.Direct(null), null), kind.ToString());
				Assert.AreNotEqual(Verdict.Forbidden, policy.Decide(kind, Caller.Direct(Ip("10.1.2.3")), null), kind.ToString());
				Assert.AreNotEqual(Verdict.Forbidden, policy.Decide(kind, Caller.Direct(Ip("::ffff:10.1.2.3")), null), kind.ToString());
			}
		}

		[Test]
		public void BehindAProxyThePeerAndTheClientMustBothBeAllowed()
		{
			// a trusted host that is not allowed can not get in by naming an allowed client
			var policy = Policy(aAllowed: new[] { "10.0.0.0/8" });
			Assert.IsFalse(policy.IsAllowed(policy.Resolve(Ip("192.168.1.5"), "10.0.0.7")));
			// the proxy allowed, the client it names not
			policy = Policy(aAllowed: new[] { "10.0.0.0/8", "127.0.0.0/8" });
			Assert.IsFalse(policy.IsAllowed(policy.Resolve(Ip("127.0.0.1"), "203.0.113.5")));
			Assert.IsTrue(policy.IsAllowed(policy.Resolve(Ip("127.0.0.1"), "10.0.0.7")));
		}

		// for the UI, the v1 API and the hub: what each setting and network gives.
		// L: the route's own login, A: no login needed, B: by the Basic password
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, true, "L")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, false, "L")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks, true, "A")]
		[TestCase(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks, false, "L")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.Enabled, true, "B")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.Enabled, false, "B")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.DisabledForTrustedNetworks, true, "A")]
		[TestCase(AuthenticationMethod.Basic, AuthenticationRequired.DisabledForTrustedNetworks, false, "B")]
		[TestCase(AuthenticationMethod.External, AuthenticationRequired.Enabled, true, "A")]
		[TestCase(AuthenticationMethod.External, AuthenticationRequired.Enabled, false, "A")]
		[TestCase(AuthenticationMethod.External, AuthenticationRequired.DisabledForTrustedNetworks, true, "A")]
		[TestCase(AuthenticationMethod.External, AuthenticationRequired.DisabledForTrustedNetworks, false, "A")]
		public void EveryModeForTrustedAndOtherClientsAndEveryRoute(AuthenticationMethod aMethod, AuthenticationRequired aRequired, bool aTrusted, string aExpected)
		{
			var policy = Policy(aMethod, aRequired);
			// direct, and behind a trusted proxy that names the client
			foreach (var caller in new[]
			{
				Caller.Direct(Ip(aTrusted ? "192.168.1.5" : "203.0.113.5")),
				policy.Resolve(Ip("127.0.0.1"), aTrusted ? "192.168.1.5" : "203.0.113.5")
			})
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
				// the API of Prowlarr, Sonarr and Radarr always takes its key, never the login or the network
				foreach (bool? password in new bool?[] { null, false, true })
				{
					Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.Compat, caller, password), aMethod + " " + aRequired + " " + caller + " compat");
				}
			}
		}

		[Test]
		public void ATrustedPeerNamingAClientThatIsNotTrustedNeedsTheLogin()
		{
			var policy = Policy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks);
			// the proxy is on the host, the client on the internet
			Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.V1, policy.Resolve(Ip("127.0.0.1"), "203.0.113.5"), null));
			// and the client can not make itself trusted with a header of its own
			Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.V1, policy.Resolve(Ip("127.0.0.1"), "192.168.1.5, 203.0.113.5"), null));
			Assert.AreEqual(Verdict.Login, policy.Decide(RouteKind.V1, policy.Resolve(Ip("203.0.113.5"), "127.0.0.1"), null));
		}
	}
}
