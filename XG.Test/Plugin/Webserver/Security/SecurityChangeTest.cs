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
		static readonly NetworkPolicy Current = NetworkPolicy.Default;

		static NetworkPolicy With(AuthenticationMethod? aMethod = null, AuthenticationRequired? aRequired = null, string aTrusted = null, string aAllowed = null, NetworkPolicy aFrom = null,
			string aHostNames = null)
		{
			var from = aFrom ?? Current;
			var invalid = new System.Collections.Generic.List<string>();
			return new NetworkPolicy(aMethod ?? from.Method, aRequired ?? from.Required,
				aTrusted != null ? IpNetwork.ParseList(aTrusted, invalid) : from.TrustedNetworks,
				aAllowed != null ? IpNetwork.ParseList(aAllowed, invalid) : from.AllowedNetworks,
				aHostNames != null ? HostName.ParseList(IpNetwork.Split(aHostNames), invalid) : from.TrustedHostNames);
		}

		static string[] Warnings(NetworkPolicy aNext, string aPeer = "192.168.1.5", string aForwardedFor = null, NetworkPolicy aCurrent = null)
		{
			return SecurityChange.Warnings(aCurrent ?? Current, aNext, IPAddress.Parse(aPeer), aForwardedFor).ToArray();
		}

		[Test]
		public void NoChangeAndHarmlessChangesNeedNoConfirmation()
		{
			CollectionAssert.IsEmpty(Warnings(Current));
			// the caller stays allowed
			CollectionAssert.IsEmpty(Warnings(With(aAllowed: "192.168.0.0/16")));
			// fewer trusted networks while they need the login anyway
			CollectionAssert.IsEmpty(Warnings(With(aTrusted: "127.0.0.0/8")));
			// back to the login page
			CollectionAssert.IsEmpty(Warnings(With(AuthenticationMethod.Forms), aCurrent: With(AuthenticationMethod.Basic)));
		}

		[Test]
		public void AllowedNetworksWithoutTheCallerLockItOut()
		{
			var warnings = Warnings(With(aAllowed: "10.0.0.0/8"), "127.0.0.1");
			Assert.AreEqual(1, warnings.Length);
			StringAssert.Contains("127.0.0.1 is not in the new Allowed Networks", warnings[0]);
			// the caller as XG sees it: behind a trusted proxy, the client it names
			warnings = Warnings(With(aAllowed: "127.0.0.0/8"), "127.0.0.1", "203.0.113.5");
			StringAssert.Contains("203.0.113.5 via 127.0.0.1 is not in the new Allowed Networks", warnings.Single());
			// a mapped address is the IPv4 one
			CollectionAssert.IsEmpty(Warnings(With(aAllowed: "127.0.0.0/8"), "::ffff:127.0.0.1"));
		}

		[Test]
		public void BasicAndExternalAreConfirmed()
		{
			StringAssert.Contains("becomes Basic", Warnings(With(AuthenticationMethod.Basic)).Single());
			StringAssert.Contains("becomes External", Warnings(With(AuthenticationMethod.External)).Single());
		}

		[Test]
		public void NoLoginForTheTrustedNetworksIsConfirmed()
		{
			var next = With(aRequired: AuthenticationRequired.DisabledForTrustedNetworks);
			StringAssert.Contains("no longer required from the Trusted Networks", Warnings(next).Single());
			// more networks without the login, once it is off
			StringAssert.Contains("203.0.113.0/24", Warnings(With(aTrusted: "192.168.0.0/16,203.0.113.0/24", aFrom: next), aCurrent: next).Single());
			// fewer: nothing to confirm
			CollectionAssert.IsEmpty(Warnings(With(aTrusted: "192.168.0.0/16", aFrom: next), aCurrent: next));
		}

		[Test]
		public void TrustedHostNamesWithoutTheLoginAreConfirmed()
		{
			// while the trusted networks need the login, the names change nothing
			CollectionAssert.IsEmpty(Warnings(With(aHostNames: "xg.home.lan")));
			var bypass = With(aRequired: AuthenticationRequired.DisabledForTrustedNetworks);
			// names added once the login is off
			var warning = Warnings(With(aHostNames: "xg.home.lan,nas.local", aFrom: bypass), aCurrent: bypass).Single();
			StringAssert.Contains("no longer asked from the Trusted Networks under xg.home.lan, nas.local", warning);
			// only the new ones
			var named = With(aHostNames: "xg.home.lan", aFrom: bypass);
			StringAssert.Contains("under nas.local either", Warnings(With(aHostNames: "xg.home.lan,nas.local", aFrom: bypass), aCurrent: named).Single());
			// fewer: nothing to confirm
			CollectionAssert.IsEmpty(Warnings(With(aHostNames: "", aFrom: bypass), aCurrent: named));
			// the login turned off with names already listed: both are said
			var warnings = Warnings(named, aCurrent: With(aHostNames: "xg.home.lan"));
			Assert.AreEqual(2, warnings.Length);
			StringAssert.Contains("no longer required from the Trusted Networks", warnings[0]);
			StringAssert.Contains("under xg.home.lan either", warnings[1]);
			// External asks nobody anyway
			StringAssert.Contains("becomes External", Warnings(With(AuthenticationMethod.External, aFrom: named), aCurrent: bypass).Single());
		}

		[Test]
		public void LosingTheBypassIsSaid()
		{
			var bypass = With(aRequired: AuthenticationRequired.DisabledForTrustedNetworks);
			StringAssert.Contains("192.168.1.5 will need the web password", Warnings(With(aRequired: AuthenticationRequired.Enabled, aFrom: bypass), aCurrent: bypass).Single());
		}

		[Test]
		public void TheBasicPasswordIsAfterTheColon()
		{
			Func<string, string> header = aText => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(aText));
			Assert.AreEqual("xgisgreat", BasicCredentials.Password(header("admin:xgisgreat")));
			Assert.AreEqual("pa:ss", BasicCredentials.Password(header(":pa:ss")));
			Assert.AreEqual("pässwört", BasicCredentials.Password(header("x:pässwört")));
			Assert.AreEqual("xgisgreat", BasicCredentials.Password("basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("a:xgisgreat"))));
			Assert.IsNull(BasicCredentials.Password(header("nocolon")));
			Assert.IsNull(BasicCredentials.Password("Basic !!!"));
			Assert.IsNull(BasicCredentials.Password("Bearer abc"));
			Assert.IsNull(BasicCredentials.Password(null));
			Assert.AreEqual("Basic realm=\"XDCCGetarr\"", BasicCredentials.Challenge);
		}
	}
}
