//
//  WebCredentialsTest.cs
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
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using XG.Config;
using XG.Plugin.Webserver.Security;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.Security
{
	[TestFixture]
	public class WebCredentialsTest
	{
		// PBKDF2-HMAC-SHA512 of "xgisgreat", the salt 00 01 .. 0f, 220,000 iterations, 32 bytes (Python's hashlib)
		const string Salt = "AAECAwQFBgcICQoLDA0ODw==";
		const string Hash = "novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=";

		static Settings Stored(string aPassword, string aSalt = "", int aIterations = 0, string aUsername = WebCredentials.DefaultUsername)
		{
			var settings = new Settings();
			settings.Username = aUsername;
			settings.Password = aPassword;
			settings.PasswordSalt = aSalt;
			settings.PasswordIterations = aIterations;
			return settings;
		}

		static WebCredentials FromSettings(Settings aSettings, string aEnvironmentUsername = null)
		{
			string problem;
			var credentials = FromSettings(aSettings, aEnvironmentUsername, out problem);
			Assert.IsNull(problem);
			return credentials;
		}

		static WebCredentials FromSettings(Settings aSettings, string aEnvironmentUsername, out string aProblem)
		{
			return WebCredentials.FromSettings(aSettings, aEnvironmentUsername, "key", out aProblem);
		}

		[Test]
		public void TheHashIsSonarrs()
		{
			var stored = WebCredentials.FromStored("xdccgetarr", Hash, Salt, 220000, "key");
			Assert.IsTrue(stored.VerifyPassword("xgisgreat"));
			Assert.IsTrue(stored.IsDefaultPassword);
			Assert.IsFalse(stored.VerifyPassword("xgisgreat "));

			var created = WebCredentials.Create("xdccgetarr", "pässwört", "key");
			Assert.AreEqual(220000, created.HashIterations);
			Assert.AreEqual(16, Convert.FromBase64String(created.Salt).Length);
			Assert.AreEqual(32, Convert.FromBase64String(created.PasswordHash).Length);
			Assert.IsTrue(WebCredentials.FromStored("xdccgetarr", created.PasswordHash, created.Salt, created.HashIterations, "key").VerifyPassword("pässwört"));
			Assert.IsFalse(created.IsDefaultPassword);

			// a salt of its own every time
			var again = WebCredentials.Create("xdccgetarr", "pässwört", "key");
			Assert.AreNotEqual(created.Salt, again.Salt);
			Assert.AreNotEqual(created.PasswordHash, again.PasswordHash);
		}

		[Test]
		public void BothMustBeRightTheUsernameInAnyCase()
		{
			var credentials = TestCredentials.Of("Someone", "an own one");
			Assert.AreEqual("someone", credentials.Username);
			Assert.IsTrue(credentials.Verify("someone", "an own one"));
			Assert.IsTrue(credentials.Verify("SOMEONE", "an own one"));
			Assert.IsFalse(credentials.Verify("someone ", "an own one"));
			Assert.IsFalse(credentials.Verify("xdccgetarr", "an own one"));
			Assert.IsFalse(credentials.Verify("someone", "An own one"));
			Assert.IsFalse(credentials.Verify(null, "an own one"));
			Assert.IsFalse(credentials.Verify("someone", null));
			Assert.IsFalse(credentials.Verify("someone", ""));
			// the password alone, as X-XG-Password and the file handlers send it
			Assert.IsTrue(credentials.VerifyPassword("an own one"));
		}

		[Test]
		public void TheCookieChangesWithTheUsernameThePasswordAndTheStart()
		{
			var credentials = TestCredentials.Of();
			StringAssert.IsMatch("^[0-9a-f]{64}$", credentials.SessionToken);
			Assert.AreEqual(credentials.SessionToken, TestCredentials.Of().SessionToken);
			Assert.AreNotEqual(credentials.SessionToken, credentials.WithUsername("someone").SessionToken);
			Assert.AreNotEqual(credentials.SessionToken, TestCredentials.Of("xdccgetarr", "another").SessionToken);
			var otherStart = WebCredentials.FromStored(credentials.Username, credentials.PasswordHash, credentials.Salt, credentials.HashIterations, "another key");
			Assert.AreNotEqual(credentials.SessionToken, otherStart.SessionToken);
			// xg.config does not give it
			StringAssert.DoesNotContain(credentials.PasswordHash, credentials.SessionToken);
		}

		[TestCase("", "AAECAwQFBgcICQoLDA0ODw==", 220000)]
		[TestCase("not base64!", "AAECAwQFBgcICQoLDA0ODw==", 220000)]
		[TestCase("AAECAw==", "AAECAwQFBgcICQoLDA0ODw==", 220000)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "not base64!", 220000)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "AAECAwQFBgcICQoLDA0ODw==", 0)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "AAECAwQFBgcICQoLDA0ODw==", -1)]
		public void ABrokenHashLetsNobodyIn(string aHash, string aSalt, int aIterations)
		{
			Assert.IsNull(WebCredentials.FromStored("xdccgetarr", aHash, aSalt, aIterations, "key"));

			string problem;
			var credentials = FromSettings(Stored(aHash.Length > 0 ? aHash : "x", aSalt, aIterations), null, out problem);
			StringAssert.Contains("is broken: nobody can log in. Empty Password and restart XG for the default password xgisgreat", problem);
			Assert.IsFalse(credentials.Verify("xdccgetarr", "xgisgreat"));
			Assert.IsFalse(credentials.IsDefaultPassword);
			Assert.IsNull(credentials.SessionToken, "no cookie logs in");
		}

		[Test]
		public void AnEmptyPasswordIsTheDefaultAndIsNotWritten()
		{
			foreach (string empty in new[] { "", "  " })
			{
				// the salt of the password that was there stays, and does not matter
				var settings = Stored(empty, Salt, 220000, "someone");
				var credentials = FromSettings(settings);
				Assert.IsTrue(credentials.IsDefaultPassword);
				Assert.IsTrue(credentials.Verify("someone", "xgisgreat"));
				Assert.AreEqual(empty, settings.Password, "nothing to write: it is the default at every start");
			}
		}

		[Test]
		public void APlainTextPasswordBecomesItsHash()
		{
			var settings = Stored("my old one");
			var credentials = FromSettings(settings);
			Assert.IsTrue(credentials.Verify("xdccgetarr", "my old one"));
			Assert.IsFalse(credentials.IsDefaultPassword);
			Assert.AreNotEqual("my old one", settings.Password);
			Assert.AreEqual(credentials.PasswordHash, settings.Password);
			Assert.AreEqual(credentials.Salt, settings.PasswordSalt);
			Assert.AreEqual(220000, settings.PasswordIterations);

			// the default in plain text too: still the default
			Assert.IsTrue(FromSettings(Stored("xgisgreat")).IsDefaultPassword);

			// once
			Assert.IsFalse(WebCredentials.MigratePlainText(settings));
			Assert.AreEqual(credentials.PasswordHash, settings.Password);
			Assert.IsFalse(WebCredentials.MigratePlainText(Stored("")));
		}

		[Test]
		public void TheEnvironmentsUsernameGoesFirst()
		{
			var settings = Stored("", aUsername: "someone");
			Assert.AreEqual("other", FromSettings(settings, "other").Username);
			Assert.AreEqual("someone", settings.Username, "never written");

			string problem;
			var credentials = FromSettings(Stored("", aUsername: "a:b"), null, out problem);
			Assert.AreEqual("xdccgetarr", credentials.Username);
			StringAssert.Contains("the Username in xg.config is wrong (username must not contain ':')", problem);
			Assert.AreEqual("xdccgetarr", FromSettings(Stored("", aUsername: ""), null, out problem).Username);
			Assert.IsNotNull(problem);
		}

		[TestCase("xdccgetarr", null)]
		[TestCase("Someone Else", null)]
		[TestCase("ü", null)]
		[TestCase("a:b", "username must not contain ':'")]
		[TestCase(":", "username must not contain ':'")]
		[TestCase("", "username must not be empty")]
		[TestCase("  ", "username must not be empty")]
		[TestCase(null, "username must not be empty")]
		[TestCase("a\nb", "username must be at most 256 characters, without control characters")]
		public void AUsernameHasNoColon(string aUsername, string aError)
		{
			Assert.AreEqual(aError, WebCredentials.UsernameError(aUsername));
		}

		static string Basic(string aText)
		{
			return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(aText));
		}

		[Test]
		public void BasicChecksBothAndRemembersWhatItVerified()
		{
			var credentials = WebCredentials.Create("xdccgetarr", "an own one", "key");
			Assert.IsNull(credentials.VerifyBasic(null));
			Assert.IsNull(credentials.VerifyBasic("Bearer x"));
			Assert.IsNull(credentials.VerifyBasic(Basic("no colon")));
			Assert.AreEqual(false, credentials.VerifyBasic(Basic("admin:an own one")));
			Assert.AreEqual(false, credentials.VerifyBasic(Basic("xdccgetarr:wrong")));
			Assert.AreEqual(false, credentials.VerifyBasic(Basic(":an own one")));

			var first = Stopwatch.StartNew();
			Assert.AreEqual(true, credentials.VerifyBasic(Basic("xdccgetarr:an own one")));
			first.Stop();
			var second = Stopwatch.StartNew();
			for (int i = 0; i < 10; i++)
			{
				Assert.AreEqual(true, credentials.VerifyBasic(Basic("xdccgetarr:an own one")));
			}
			second.Stop();
			// 220,000 iterations once, not for every request
			Assert.Less(second.Elapsed.TotalMilliseconds, first.Elapsed.TotalMilliseconds, "ten remembered take less than one hashed");

			// a wrong one is never remembered as right, and new credentials remember nothing
			Assert.AreEqual(false, credentials.VerifyBasic(Basic("xdccgetarr:an own one ")));
			Assert.AreEqual(false, credentials.WithPassword("another").VerifyBasic(Basic("xdccgetarr:an own one")));
			Assert.AreEqual(false, credentials.WithUsername("someone").VerifyBasic(Basic("xdccgetarr:an own one")));
			Assert.AreEqual(true, credentials.WithUsername("someone").VerifyBasic(Basic("SomeOne:an own one")));
		}

		[Test]
		public void TheMigrationLeavesNoPlainTextInXgConfig()
		{
			string file = Path.Combine(new XgSettingsProvider().GetAppPath(), "xg.config");
			string before = File.Exists(file) ? File.ReadAllText(file) : null;
			try
			{
				// an xg.config of an XG before the hash, or of an old backup restored
				File.WriteAllText(file, "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><userSettings><XG.Config.Properties.Settings>" +
					"<setting name=\"Password\" serializeAs=\"String\"><value>my plain old one</value></setting>" +
					"<setting name=\"IrcPasswort\" serializeAs=\"String\"><value>nickserv secret</value></setting>" +
					"</XG.Config.Properties.Settings></userSettings></configuration>");
				var settings = new Settings();
				Assert.AreEqual("my plain old one", settings.Password);
				Assert.AreEqual("xdccgetarr", settings.Username, "an existing install gets the default username");

				Assert.IsTrue(WebCredentials.MigratePlainText(settings));
				settings.Save();

				string text = File.ReadAllText(file);
				StringAssert.DoesNotContain("my plain old one", text);
				var xml = new System.Xml.XmlDocument();
				xml.LoadXml(text);
				Func<string, string> value = aName => xml.SelectSingleNode("//setting[@name='" + aName + "']/value").InnerText;
				Assert.AreEqual(settings.Password, value("Password"));
				Assert.AreEqual(32, Convert.FromBase64String(value("Password")).Length);
				Assert.AreEqual(16, Convert.FromBase64String(value("PasswordSalt")).Length);
				Assert.AreEqual("220000", value("PasswordIterations"));
				Assert.AreEqual("xdccgetarr", value("Username"));
				// the NickServ password stays as it is
				StringAssert.Contains("nickserv secret", text);

				// the next start logs in with the same password, and changes nothing
				var next = new Settings();
				Assert.IsFalse(WebCredentials.MigratePlainText(next));
				Assert.IsTrue(FromSettings(next).Verify("xdccgetarr", "my plain old one"));
			}
			finally
			{
				if (before != null)
				{
					File.WriteAllText(file, before);
				}
				else
				{
					File.Delete(file);
				}
			}
		}
	}
}
