//
//  SecurityEnvironmentTest.cs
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
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using NUnit.Framework;
using XG.Plugin.Webserver.Security;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.Security
{
	/// <summary>
	/// XG__AUTH__* and XG__SERVER__* of the environment over xg.config, read from a dictionary instead of the process.
	/// </summary>
	[TestFixture]
	public class SecurityEnvironmentTest
	{
		MemoryAppender _log;

		[SetUp]
		public void SetUp()
		{
			_log = new MemoryAppender { Threshold = Level.Info };
			_log.ActivateOptions();
			var hierarchy = (Hierarchy)log4net.LogManager.GetRepository();
			hierarchy.Root.AddAppender(_log);
			hierarchy.Root.Level = Level.Info;
			hierarchy.Configured = true;
		}

		[TearDown]
		public void TearDown()
		{
			((Hierarchy)log4net.LogManager.GetRepository()).Root.RemoveAppender(_log);
		}

		string[] Logged(Level aLevel)
		{
			return _log.GetEvents().Where(e => e.Level == aLevel && e.LoggerName == typeof(SecurityEnvironment).FullName)
				.Select(e => e.RenderedMessage).ToArray();
		}

		static SecurityEnvironment Read(params string[] aVariables)
		{
			var variables = new Dictionary<string, string>();
			for (int i = 0; i + 1 < aVariables.Length; i += 2)
			{
				variables[aVariables[i]] = aVariables[i + 1];
			}
			return SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
		}

		static Settings Config()
		{
			return new Settings
			{
				AuthenticationMethod = "Basic",
				AuthenticationRequired = "Enabled",
				TrustedNetworks = "10.0.0.0/8",
				AllowedHosts = "xg,localhost"
			};
		}

		[Test]
		public void UnsetChangesNothing()
		{
			var env = Read();
			CollectionAssert.IsEmpty(env.Fields);
			var policy = SecuritySettings.PolicyFrom(Config(), env);
			Assert.AreEqual(AuthenticationMethod.Basic, policy.Method);
			Assert.AreEqual(AuthenticationRequired.Enabled, policy.Required);
			Assert.IsFalse(policy.TrustCgnatIpAddresses);
			CollectionAssert.AreEqual(new[] { "xg", "localhost" }, policy.AllowedHosts);
			CollectionAssert.IsEmpty(Logged(Level.Info));
			CollectionAssert.IsEmpty(Logged(Level.Error));
		}

		[Test]
		public void ValidValuesInAnyCaseTakePrecedence()
		{
			var env = Read(
				"XG__AUTH__METHOD", "forms",
				"XG__AUTH__REQUIRED", " disabledforlocaladdresses ",
				"XG__AUTH__TRUSTCGNATIPADDRESSES", "True",
				"XG__SERVER__TRUSTEDNETWORKS", "172.18.0.0/16, 127.0.0.1",
				"XG__SERVER__ALLOWEDHOSTS", "XG.Example.Com,xg");
			CollectionAssert.AreEqual(new[] { "authenticationMethod", "authenticationRequired", "trustCgnatIpAddresses", "trustedNetworks", "allowedHosts" }, env.Fields);
			var policy = SecuritySettings.PolicyFrom(Config(), env);
			Assert.AreEqual(AuthenticationMethod.Forms, policy.Method);
			Assert.AreEqual(AuthenticationRequired.DisabledForLocalAddresses, policy.Required);
			Assert.IsTrue(policy.TrustCgnatIpAddresses);
			CollectionAssert.AreEqual(new[] { "172.18.0.0/16", "127.0.0.1/32" }, policy.TrustedNetworks.Select(n => n.ToString()));
			CollectionAssert.AreEqual(new[] { "xg.example.com", "xg" }, policy.AllowedHosts);

			// one line of what the environment sets
			var info = Logged(Level.Info);
			Assert.AreEqual(1, info.Length);
			StringAssert.Contains("XG__AUTH__REQUIRED=DisabledForLocalAddresses", info[0]);
			StringAssert.Contains("XG__AUTH__TRUSTCGNATIPADDRESSES=true", info[0]);
			StringAssert.Contains("XG__SERVER__ALLOWEDHOSTS=xg.example.com,xg", info[0]);
			CollectionAssert.IsEmpty(Logged(Level.Error));
		}

		[Test]
		public void TheUsernameIsInLowerCase()
		{
			var env = Read("XG__AUTH__USERNAME", "Admin");
			CollectionAssert.AreEqual(new[] { "username" }, env.Fields);
			Assert.AreEqual("admin", env.Username);
			// kept as XG compares it: NFC
			Assert.AreEqual("ren\u00e9", Read("XG__AUTH__USERNAME", "Rene\u0301").Username);
			// and measured so
			Assert.IsNull(Read("XG__AUTH__USERNAME", new string('\u0958', 200)).Username);
			StringAssert.Contains("XG__AUTH__USERNAME=admin", Logged(Level.Info).First());
			Assert.AreEqual("XG__AUTH__USERNAME", SecurityEnvironment.VariableOf("username"));
			Assert.IsNull(Read().Username);
		}

		[Test]
		public void OnlyWhatIsSetIsOverridden()
		{
			var env = Read("XG__AUTH__REQUIRED", "DisabledForLocalhost");
			CollectionAssert.AreEqual(new[] { "authenticationRequired" }, env.Fields);
			var policy = SecuritySettings.PolicyFrom(Config(), env);
			Assert.AreEqual(AuthenticationMethod.Basic, policy.Method);
			Assert.AreEqual(AuthenticationRequired.DisabledForLocalhost, policy.Required);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, policy.TrustedNetworks.Select(n => n.ToString()));
		}

		[TestCase("XG__AUTH__METHOD", "none", "'none' is not Forms, Basic or External")]
		[TestCase("XG__AUTH__REQUIRED", "Disabled", "'Disabled' is not Enabled, DisabledForLocalAddresses or DisabledForLocalhost")]
		[TestCase("XG__AUTH__REQUIRED", "DisabledForTrustedNetworks", "'DisabledForTrustedNetworks' is not Enabled")]
		[TestCase("XG__AUTH__REQUIRED", "", "'' is not Enabled")]
		[TestCase("XG__AUTH__TRUSTCGNATIPADDRESSES", "yes", "'yes' is not true or false")]
		[TestCase("XG__AUTH__TRUSTCGNATIPADDRESSES", "", "'' is not true or false")]
		[TestCase("XG__SERVER__TRUSTEDNETWORKS", "172.18.0.0/16,10.0.0/33", "'10.0.0/33' is not a network")]
		[TestCase("XG__SERVER__TRUSTEDNETWORKS", "172.18.0.0/16,0.0.0.0/0", "'0.0.0.0/0' is every address, not a reverse proxy")]
		[TestCase("XG__SERVER__TRUSTEDNETWORKS", "::/0", "'::/0' is every address, not a reverse proxy")]
		[TestCase("XG__SERVER__ALLOWEDHOSTS", "xg,evil.example:8080", "'evil.example:8080' is not a host name")]
		[TestCase("XG__AUTH__USERNAME", "some:one", "username must not contain ':'")]
		[TestCase("XG__AUTH__USERNAME", "", "username must not be empty")]
		public void AWrongValueIsLoggedAndXgConfigKept(string aVariable, string aValue, string aWhy)
		{
			var env = Read(aVariable, aValue);
			CollectionAssert.IsEmpty(env.Fields);
			var errors = Logged(Level.Error);
			Assert.AreEqual(1, errors.Length);
			StringAssert.Contains(aVariable + " is ignored, xg.config's value stays", errors[0]);
			StringAssert.Contains(aWhy, errors[0]);

			// the whole list stays xg.config's: not the valid entries of it
			var policy = SecuritySettings.PolicyFrom(Config(), env);
			Assert.AreEqual(AuthenticationMethod.Basic, policy.Method);
			Assert.AreEqual(AuthenticationRequired.Enabled, policy.Required);
			Assert.IsFalse(policy.TrustCgnatIpAddresses);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, policy.TrustedNetworks.Select(n => n.ToString()));
			CollectionAssert.AreEqual(new[] { "xg", "localhost" }, policy.AllowedHosts);
		}

		[Test]
		public void AnEmptyTrustedListIsNone()
		{
			// the Trusted Networks can only narrow: empty is none
			var env = Read("XG__SERVER__TRUSTEDNETWORKS", "");
			CollectionAssert.AreEqual(new[] { "trustedNetworks" }, env.Fields);
			CollectionAssert.IsEmpty(SecuritySettings.PolicyFrom(Config(), env).TrustedNetworks);
			CollectionAssert.IsEmpty(Logged(Level.Error));
		}

		[Test]
		public void AnEmptyAllowedHostsKeepsXgConfig()
		{
			// an empty value is also what an unset ${VARIABLE} of a compose file gives: it must not open everything
			foreach (string empty in new[] { "", "   ", ",", " ; " })
			{
				_log.Clear();
				var env = Read("XG__SERVER__ALLOWEDHOSTS", empty);
				CollectionAssert.IsEmpty(env.Fields, "'" + empty + "'");
				CollectionAssert.AreEqual(new[] { "xg", "localhost" }, SecuritySettings.PolicyFrom(Config(), env).AllowedHosts);
				StringAssert.Contains("XG__SERVER__ALLOWEDHOSTS is ignored, xg.config's value stays: it is empty: write * to allow any host", Logged(Level.Error).Single());
			}
		}

		[Test]
		public void TheNamesOfXg40AreNotReadAnyMore()
		{
			var env = Read("XG__AUTH__TRUSTEDNETWORKS", "0.0.0.0/0", "XG__AUTH__ALLOWEDNETWORKS", "*", "XG__AUTH__TRUSTEDHOSTNAMES", "evil.example");
			CollectionAssert.IsEmpty(env.Fields);
		}

		[Test]
		public void XgConfigKeepsItsOwnValues()
		{
			var settings = Config();
			var env = Read("XG__AUTH__REQUIRED", "DisabledForLocalAddresses", "XG__SERVER__ALLOWEDHOSTS", "*", "XG__AUTH__TRUSTCGNATIPADDRESSES", "true");
			var policy = SecuritySettings.PolicyFrom(settings, env);
			// a change of the other settings is written, the environment's are not
			var next = new NetworkPolicy(AuthenticationMethod.Forms, policy.Required, IpNetworkList("172.18.0.0/16"), policy.AllowedHosts, policy.TrustCgnatIpAddresses);
			SecuritySettings.ApplyTo(next, settings, env);
			Assert.AreEqual("Forms", settings.AuthenticationMethod);
			Assert.AreEqual("172.18.0.0/16", settings.TrustedNetworks);
			Assert.AreEqual("Enabled", settings.AuthenticationRequired);
			Assert.AreEqual("xg,localhost", settings.AllowedHosts);
			Assert.IsFalse(settings.TrustCgnatIpAddresses);
			// without the variables xg.config's values are back
			var without = SecuritySettings.PolicyFrom(settings, Read());
			Assert.AreEqual(AuthenticationRequired.Enabled, without.Required);
			Assert.AreEqual(2, without.AllowedHosts.Count);
			Assert.IsFalse(without.TrustCgnatIpAddresses);
		}

		static IpNetwork[] IpNetworkList(params string[] aNetworks)
		{
			return aNetworks.Select(IpNetwork.Parse).ToArray();
		}
	}
}
