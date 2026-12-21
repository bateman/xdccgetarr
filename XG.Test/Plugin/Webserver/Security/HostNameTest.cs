//
//  HostNameTest.cs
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

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using XG.Config.Properties;
using XG.Plugin.Webserver.Security;

namespace XG.Test.Plugin.Webserver.Security
{
	/// <summary>
	/// The Trusted Host Names: which entries are names, and which Host headers they match.
	/// </summary>
	[TestFixture]
	public class HostNameTest
	{
		static NetworkPolicy Policy(params string[] aNames)
		{
			var invalid = new List<string>();
			var names = HostName.ParseList(aNames, invalid);
			CollectionAssert.IsEmpty(invalid);
			return new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForTrustedNetworks,
				NetworkPolicy.DefaultTrustedNetworks.Select(IpNetwork.Parse), new IpNetwork[0], names);
		}

		static string Error(string aEntry)
		{
			string error;
			Assert.IsNull(HostName.Normalize(aEntry, out error), aEntry);
			Assert.IsNotNull(error, aEntry);
			return error;
		}

		[Test]
		public void NamesAreKeptInLowerCaseWithoutTheTrailingDot()
		{
			string error;
			Assert.AreEqual("xg.home.lan", HostName.Normalize(" XG.Home.Lan. ", out error));
			Assert.IsNull(error);
			Assert.AreEqual("nas-1.local", HostName.Normalize("nas-1.local", out error));
			Assert.AreEqual("a.b", HostName.Normalize("a.b", out error));
			Assert.AreEqual(new string('a', 63) + ".lan", HostName.Normalize(new string('a', 63) + ".lan", out error));

			var invalid = new List<string>();
			CollectionAssert.AreEqual(new[] { "xg.home.lan", "nas.local" }, HostName.ParseList(new[] { "xg.home.lan", "", "XG.HOME.LAN", "nas.local" }, invalid));
			CollectionAssert.IsEmpty(invalid);
		}

		[Test]
		public void WhatIsNoNameIsRefused()
		{
			foreach (string entry in new[] { "", "*", "*.home.lan", "*.com", "xg.home.lan:8080", "http://xg.home.lan", "xg.home.lan/x",
				"xg..lan", ".xg.lan", "-xg.lan", "xg-.lan", "xg_1.lan", "xg home.lan", "xg.hôme.lan", new string('a', 64) + ".lan",
				string.Join(".", Enumerable.Repeat("abcdefghi", 26)) })
			{
				StringAssert.Contains("is not a host name", Error(entry), entry);
			}
			// they pass anyway
			foreach (string entry in new[] { "192.168.1.10", "10.0.0.1.", "1.2.3", "::1", "[::1]" })
			{
				Assert.IsNotEmpty(Error(entry), entry);
			}
			StringAssert.Contains("address", Error("192.168.1.10"));
			StringAssert.Contains("no dot", Error("nas"));
			StringAssert.Contains("localhost", Error("xg.localhost"));
			StringAssert.Contains("localhost", Error("LOCALHOST"));

			var invalid = new List<string>();
			CollectionAssert.AreEqual(new[] { "nas.local" }, HostName.ParseList(new[] { "*.lan", "nas.local" }, invalid));
			StringAssert.StartsWith("'*.lan' is not a host name", invalid.Single());
		}

		[Test]
		public void AHostMatchesInAnyCaseWithoutThePortAndTheTrailingDot()
		{
			var policy = Policy("xg.home.lan");
			foreach (string host in new[] { "xg.home.lan", "XG.Home.LAN", "xg.home.lan:8080", "xg.home.lan.", "xg.home.lan.:8080", " xg.home.lan " })
			{
				Assert.IsTrue(policy.IsTrustedHostName(host), host);
				Assert.IsTrue(policy.IsLocalHostName(host), host);
			}
			// exact names: neither a subdomain nor the parent nor a look-alike
			foreach (string host in new[] { "a.xg.home.lan", "home.lan", "xg.home.lan.evil.example", "xg.home.lanx", "evil-xg.home.lan", "", null, "[::1]:8080", ":8080" })
			{
				Assert.IsFalse(policy.IsTrustedHostName(host), host);
			}
			// an IPv6 literal is left to the rules for addresses, which take it
			Assert.IsTrue(policy.IsLocalHostName("[::1]:8080"));
			Assert.IsTrue(policy.IsLocalHostName("nas:8080"));
			Assert.IsFalse(policy.IsLocalHostName("evil.example:8080"));
			// none listed: only the usual names
			Assert.IsFalse(NetworkPolicy.Default.IsLocalHostName("xg.home.lan"));
			CollectionAssert.IsEmpty(NetworkPolicy.Default.TrustedHostNames);
		}

		[Test]
		public void XgConfigKeepsTheNamesAndLeavesOutWhatIsNone()
		{
			var settings = new Settings { TrustedHostNames = "xg.home.lan, NAS.local.;*.lan, xg.home.lan:80" };
			var policy = SecuritySettings.PolicyFrom(settings);
			CollectionAssert.AreEqual(new[] { "xg.home.lan", "nas.local" }, policy.TrustedHostNames);

			var empty = new Settings();
			Assert.AreEqual("", empty.TrustedHostNames);
			SecuritySettings.ApplyTo(policy, empty);
			Assert.AreEqual("xg.home.lan,nas.local", empty.TrustedHostNames);
			CollectionAssert.AreEqual(policy.TrustedHostNames, SecuritySettings.PolicyFrom(empty).TrustedHostNames);
		}
	}
}
