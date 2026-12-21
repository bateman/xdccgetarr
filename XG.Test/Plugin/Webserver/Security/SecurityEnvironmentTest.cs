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
	/// XG__AUTH__* of the environment over xg.config, read from a dictionary instead of the process.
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
				TrustedHostNames = "nas.home.lan",
				AllowedNetworks = "10.0.0.0/8,127.0.0.0/8"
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
			CollectionAssert.AreEqual(new[] { "nas.home.lan" }, policy.TrustedHostNames);
			CollectionAssert.IsEmpty(Logged(Level.Info));
			CollectionAssert.IsEmpty(Logged(Level.Error));
		}

		[Test]
		public void ValidValuesInAnyCaseTakePrecedence()
		{
			var env = Read(
				"XG__AUTH__METHOD", "forms",
				"XG__AUTH__REQUIRED", " disabledfortrustednetworks ",
				"XG__AUTH__TRUSTEDNETWORKS", "192.168.0.0/16, 127.0.0.1",
				"XG__AUTH__TRUSTEDHOSTNAMES", "XG.Home.Lan,other.lan",
				"XG__AUTH__ALLOWEDNETWORKS", "192.168.0.0/16");
			CollectionAssert.AreEqual(new[] { "authenticationMethod", "authenticationRequired", "trustedNetworks", "trustedHostNames", "allowedNetworks" }, env.Fields);
			var policy = SecuritySettings.PolicyFrom(Config(), env);
			Assert.AreEqual(AuthenticationMethod.Forms, policy.Method);
			Assert.AreEqual(AuthenticationRequired.DisabledForTrustedNetworks, policy.Required);
			CollectionAssert.AreEqual(new[] { "192.168.0.0/16", "127.0.0.1/32" }, policy.TrustedNetworks.Select(n => n.ToString()));
			CollectionAssert.AreEqual(new[] { "xg.home.lan", "other.lan" }, policy.TrustedHostNames);
			CollectionAssert.AreEqual(new[] { "192.168.0.0/16" }, policy.AllowedNetworks.Select(n => n.ToString()));

			// one line of what the environment sets
			var info = Logged(Level.Info);
			Assert.AreEqual(1, info.Length);
			StringAssert.Contains("XG__AUTH__REQUIRED=DisabledForTrustedNetworks", info[0]);
			StringAssert.Contains("XG__AUTH__TRUSTEDHOSTNAMES=xg.home.lan,other.lan", info[0]);
			CollectionAssert.IsEmpty(Logged(Level.Error));
		}

		[Test]
		public void OnlyWhatIsSetIsOverridden()
		{
			var env = Read("XG__AUTH__REQUIRED", "DisabledForTrustedNetworks");
			CollectionAssert.AreEqual(new[] { "authenticationRequired" }, env.Fields);
			var policy = SecuritySettings.PolicyFrom(Config(), env);
			Assert.AreEqual(AuthenticationMethod.Basic, policy.Method);
			Assert.AreEqual(AuthenticationRequired.DisabledForTrustedNetworks, policy.Required);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, policy.TrustedNetworks.Select(n => n.ToString()));
		}

		[TestCase("XG__AUTH__METHOD", "none", "'none' is not Forms, Basic or External")]
		[TestCase("XG__AUTH__REQUIRED", "Disabled", "'Disabled' is not Enabled or DisabledForTrustedNetworks")]
		[TestCase("XG__AUTH__REQUIRED", "", "'' is not Enabled or DisabledForTrustedNetworks")]
		[TestCase("XG__AUTH__TRUSTEDNETWORKS", "0.0.0.0/0,10.0.0/33", "'10.0.0/33' is not a network")]
		[TestCase("XG__AUTH__ALLOWEDNETWORKS", "10.0.0.0/8,192.168.1.0/240", "'192.168.1.0/240' is not a network")]
		[TestCase("XG__AUTH__TRUSTEDHOSTNAMES", "xg.home.lan,evil.example:8080", "'evil.example:8080' is not a host name")]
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
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8" }, policy.TrustedNetworks.Select(n => n.ToString()));
			CollectionAssert.AreEqual(new[] { "nas.home.lan" }, policy.TrustedHostNames);
			CollectionAssert.AreEqual(new[] { "10.0.0.0/8", "127.0.0.0/8" }, policy.AllowedNetworks.Select(n => n.ToString()));
		}

		[Test]
		public void AnEmptyTrustedListIsNoneAndAllNeedsAStar()
		{
			// the trusted lists can only narrow: empty is none
			var env = Read("XG__AUTH__TRUSTEDNETWORKS", "", "XG__AUTH__TRUSTEDHOSTNAMES", " ", "XG__AUTH__ALLOWEDNETWORKS", "*");
			CollectionAssert.AreEqual(new[] { "trustedNetworks", "trustedHostNames", "allowedNetworks" }, env.Fields);
			var policy = SecuritySettings.PolicyFrom(Config(), env);
			CollectionAssert.IsEmpty(policy.TrustedNetworks);
			CollectionAssert.IsEmpty(policy.TrustedHostNames);
			// * is every network
			CollectionAssert.IsEmpty(policy.AllowedNetworks);
			CollectionAssert.IsEmpty(Logged(Level.Error));
		}

		[Test]
		public void AnEmptyAllowedListKeepsXgConfig()
		{
			// an empty value is also what an unset ${VARIABLE} of a compose file gives: it must not open everything
			foreach (string empty in new[] { "", "   ", ",", " ; " })
			{
				_log.Clear();
				var env = Read("XG__AUTH__ALLOWEDNETWORKS", empty);
				CollectionAssert.IsEmpty(env.Fields, "'" + empty + "'");
				CollectionAssert.AreEqual(new[] { "10.0.0.0/8", "127.0.0.0/8" }, SecuritySettings.PolicyFrom(Config(), env).AllowedNetworks.Select(n => n.ToString()));
				StringAssert.Contains("XG__AUTH__ALLOWEDNETWORKS is ignored, xg.config's value stays: it is empty: write * to allow every network", Logged(Level.Error).Single());
			}
		}

		[Test]
		public void XgConfigKeepsItsOwnValues()
		{
			var settings = Config();
			var env = Read("XG__AUTH__REQUIRED", "DisabledForTrustedNetworks", "XG__AUTH__ALLOWEDNETWORKS", "*");
			var policy = SecuritySettings.PolicyFrom(settings, env);
			// a change of the other settings is written, the environment's are not
			var next = new NetworkPolicy(AuthenticationMethod.Forms, policy.Required, policy.TrustedNetworks, policy.AllowedNetworks, new[] { "xg.home.lan" });
			SecuritySettings.ApplyTo(next, settings, env);
			Assert.AreEqual("Forms", settings.AuthenticationMethod);
			Assert.AreEqual("xg.home.lan", settings.TrustedHostNames);
			Assert.AreEqual("Enabled", settings.AuthenticationRequired);
			Assert.AreEqual("10.0.0.0/8,127.0.0.0/8", settings.AllowedNetworks);
			// without the variables xg.config's values are back
			var without = SecuritySettings.PolicyFrom(settings, Read());
			Assert.AreEqual(AuthenticationRequired.Enabled, without.Required);
			Assert.AreEqual(2, without.AllowedNetworks.Count);
		}
	}
}
