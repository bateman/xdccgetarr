//
//  AllowedHostsTest.cs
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
using NUnit.Framework;
using XG.Plugin.Webserver.Security;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.Security
{
	[TestFixture]
	public class AllowedHostsTest
	{
		static List<string> Parse(string aText, List<string> aInvalid = null)
		{
			return AllowedHosts.ParseList(IpNetwork.Split(aText), aInvalid ?? new List<string>());
		}

		[Test]
		public void EntriesAreNamesAndAddresses()
		{
			var invalid = new List<string>();
			CollectionAssert.AreEqual(new[] { "xg", "xg.example.com", "localhost", "vpn", "192.168.1.10", "::1", "fd00::1", "*.example.org", "*" },
				Parse("xg, XG.Example.Com., localhost,vpn 192.168.1.10 [::1] FD00:0::1 xg *.Example.Org *", invalid));
			CollectionAssert.IsEmpty(invalid);

			foreach (string wrong in new[] { "xg.example.com:8080", "http://xg", "10.0.0", "[xg]", "-xg", "a..b", "::1]", "*.10.0.0.1", "*.*", "**", "a.*.b" })
			{
				invalid.Clear();
				CollectionAssert.IsEmpty(Parse(wrong, invalid), wrong);
				Assert.AreEqual(1, invalid.Count, wrong);
				StringAssert.Contains("is not a", invalid[0]);
			}
		}

		[TestCase("xg:5556", true)]
		[TestCase("XG", true)]
		[TestCase("xg.:5556", true)]
		[TestCase("Xg.Example.Com.", true)]
		[TestCase("[::1]:5556", true)]
		[TestCase("[0:0::1]", true)]
		[TestCase("192.168.1.10:5556", true)]
		[TestCase("xgx:5556", false)]
		[TestCase("evil.example", false)]
		[TestCase("a.xg.example.com", false)]
		[TestCase("[::2]:5556", false)]
		// after the brackets a port only
		[TestCase("[::1]x", false)]
		[TestCase("[::1]:", false)]
		[TestCase("[::1]:55a", false)]
		[TestCase("[::1]", true)]
		// *.example.org: the names below it, not itself, as ASP.NET's host filtering
		[TestCase("a.example.org", true)]
		[TestCase("A.B.Example.Org:443", true)]
		[TestCase("example.org", false)]
		[TestCase("badexample.org", false)]
		// no Host header (HTTP/1.0): answered, as ASP.NET's host filtering does
		[TestCase("", true)]
		[TestCase(null, true)]
		public void TheHostIsMatchedWithoutPortCaseAndTrailingDot(string aHost, bool aAllowed)
		{
			var allowed = Parse("xg,xg.example.com,::1,192.168.1.10,*.example.org");
			Assert.AreEqual(aAllowed, AllowedHosts.Allows(allowed, aHost));
		}

		[Test]
		public void EmptyOrAStarIsAnyHost()
		{
			Assert.IsTrue(AllowedHosts.Allows(new List<string>(), "anything.example"));
			Assert.IsTrue(AllowedHosts.Allows(Parse("xg, *"), "anything.example"));
			Assert.IsTrue(NetworkPolicy.Default.IsAllowedHost("anything.example"));
			Assert.IsTrue(NetworkPolicy.Default.IsAllowedHost(null));
		}

		[Test]
		public void XgConfigLeavesOutWhatIsWrongAndNeverOpens()
		{
			var settings = new Settings { AllowedHosts = "xg,xg.example.com:80" };
			CollectionAssert.AreEqual(new[] { "xg" }, SecuritySettings.PolicyFrom(settings).AllowedHosts);
			// all wrong is not empty, which would be any host: this host only
			settings.AllowedHosts = "xg.example.com:80";
			CollectionAssert.AreEqual(new[] { "localhost", "127.0.0.1", "::1" }, SecuritySettings.PolicyFrom(settings).AllowedHosts);
		}

		[Test]
		public void TheEnvironmentTakesPrecedence()
		{
			var settings = new Settings { AllowedHosts = "xg" };
			var variables = new Dictionary<string, string> { { "XG__SERVER__ALLOWEDHOSTS", "XG.example.com,localhost" } };
			var env = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			CollectionAssert.AreEqual(new[] { "allowedHosts" }, env.Fields);
			CollectionAssert.AreEqual(new[] { "xg.example.com", "localhost" }, SecuritySettings.PolicyFrom(settings, env).AllowedHosts);
			// not written to xg.config
			SecuritySettings.ApplyTo(SecuritySettings.PolicyFrom(settings, env), settings, env);
			Assert.AreEqual("xg", settings.AllowedHosts);

			// * is any host; an empty one (an unset ${VARIABLE} of a compose file) and a wrong one keep xg.config's
			variables["XG__SERVER__ALLOWEDHOSTS"] = " * ";
			var any = SecuritySettings.PolicyFrom(settings, SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null));
			CollectionAssert.AreEqual(new[] { "*" }, any.AllowedHosts);
			Assert.IsTrue(any.IsAllowedHost("anything.example"));
			foreach (string empty in new[] { "", "  ", ",", " , " })
			{
				variables["XG__SERVER__ALLOWEDHOSTS"] = empty;
				env = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
				CollectionAssert.IsEmpty(env.Fields, "'" + empty + "'");
				CollectionAssert.AreEqual(new[] { "xg" }, SecuritySettings.PolicyFrom(settings, env).AllowedHosts);
			}
			variables["XG__SERVER__ALLOWEDHOSTS"] = "localhost,xg:5556";
			env = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			CollectionAssert.IsEmpty(env.Fields);
			CollectionAssert.AreEqual(new[] { "xg" }, SecuritySettings.PolicyFrom(settings, env).AllowedHosts);
		}
	}
}
