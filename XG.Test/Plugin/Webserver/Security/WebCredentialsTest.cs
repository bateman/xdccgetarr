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
			return WebCredentials.FromSettings(aSettings, aEnvironmentUsername, TestCredentials.Key("key"), out aProblem);
		}

		[Test]
		public void TheHashIsSonarrs()
		{
			var stored = WebCredentials.FromStored("xdccgetarr", Hash, Salt, 220000, TestCredentials.Key("key"));
			Assert.IsTrue(stored.VerifyPasswordAsync("xgisgreat").Result);
			Assert.IsTrue(stored.IsDefaultPassword);
			Assert.IsFalse(stored.VerifyPasswordAsync("xgisgreat ").Result);

			var created = WebCredentials.Create("xdccgetarr", "pässwört", TestCredentials.Key("key"));
			Assert.AreEqual(220000, created.HashIterations);
			Assert.AreEqual(16, Convert.FromBase64String(created.Salt).Length);
			Assert.AreEqual(32, Convert.FromBase64String(created.PasswordHash).Length);
			Assert.IsTrue(WebCredentials.FromStored("xdccgetarr", created.PasswordHash, created.Salt, created.HashIterations, TestCredentials.Key("key")).VerifyPasswordAsync("pässwört").Result);
			Assert.IsFalse(created.IsDefaultPassword);

			// a salt of its own every time
			var again = WebCredentials.Create("xdccgetarr", "pässwört", TestCredentials.Key("key"));
			Assert.AreNotEqual(created.Salt, again.Salt);
			Assert.AreNotEqual(created.PasswordHash, again.PasswordHash);
		}

		[Test]
		public void BothMustBeRightTheUsernameInAnyCase()
		{
			var credentials = TestCredentials.Of("Someone", "an own one");
			Assert.AreEqual("someone", credentials.Username);
			Assert.IsTrue(credentials.VerifyAsync("someone", "an own one").Result);
			Assert.IsTrue(credentials.VerifyAsync("SOMEONE", "an own one").Result);
			Assert.IsFalse(credentials.VerifyAsync("someone ", "an own one").Result);
			Assert.IsFalse(credentials.VerifyAsync("xdccgetarr", "an own one").Result);
			Assert.IsFalse(credentials.VerifyAsync("someone", "An own one").Result);
			Assert.IsFalse(credentials.VerifyAsync(null, "an own one").Result);
			Assert.IsFalse(credentials.VerifyAsync("someone", null).Result);
			Assert.IsFalse(credentials.VerifyAsync("someone", "").Result);
			// the password alone, as X-XG-Password and the file handlers send it
			Assert.IsTrue(credentials.VerifyPasswordAsync("an own one").Result);
		}

		[Test]
		public void ATicketEndsWithTheUsernameThePasswordAndTheKey()
		{
			var now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
			var credentials = TestCredentials.Of();
			string ticket = credentials.IssueTicket(now, true);
			StringAssert.IsMatch("^2\\.[0-9a-f]{32}\\.1796126400\\.1796731200\\.1\\.[0-9a-f]{64}$", ticket);
			// the id, the times and Remember Me are signed: none of them can be changed
			string[] parts = ticket.Split('.');
			foreach (int part in new[] { 1, 2, 3, 4 })
			{
				string[] changed = (string[])parts.Clone();
				changed[part] = part == 1 ? new string('0', 32) : part == 4 ? "0" : (long.Parse(parts[part]) - 1).ToString();
				Assert.IsNull(credentials.ReadTicket(string.Join(".", changed), now), "part " + part);
			}
			// a ticket of the format before the id is none
			Assert.IsNull(credentials.ReadTicket("1.1796126400.1796731200.1." + parts[5], now));
			// the same credentials, loaded again at a restart with the same key
			Assert.IsNotNull(TestCredentials.Of().ReadTicket(ticket, now));
			Assert.IsNull(credentials.WithUsername("someone").ReadTicket(ticket, now));
			Assert.IsNull(TestCredentials.Of("xdccgetarr", "another").ReadTicket(ticket, now));
			Assert.IsNull(credentials.Rehashed("xgisgreat").ReadTicket(ticket, now));
			var otherKey = WebCredentials.FromStored(credentials.Username, credentials.PasswordHash, credentials.Salt, credentials.HashIterations, TestCredentials.Key("another key"));
			Assert.IsNull(otherKey.ReadTicket(ticket, now));
			// xg.config does not give it
			StringAssert.DoesNotContain(credentials.PasswordHash, ticket);
		}

		[Test]
		public void ATicketLastsSevenDaysAndIsRenewedPastHalf()
		{
			var issued = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
			var credentials = TestCredentials.Of();
			string ticket = credentials.IssueTicket(issued, false);
			var read = credentials.ReadTicket(ticket, issued);
			Assert.IsFalse(read.Persistent);
			Assert.AreEqual(7 * 86400, read.Expires - read.Issued);
			Assert.IsFalse(read.NeedsRenewal(issued.AddDays(3.5)));
			Assert.IsTrue(read.NeedsRenewal(issued.AddDays(3.5).AddSeconds(1)));
			Assert.IsNotNull(credentials.ReadTicket(ticket, issued.AddDays(7).AddSeconds(-1)));
			Assert.IsNull(credentials.ReadTicket(ticket, issued.AddDays(7)), "expired");
			Assert.IsTrue(credentials.ReadTicket(credentials.IssueTicket(issued, true), issued).Persistent);
		}

		[TestCase("")]
		[TestCase("1.1796126400.1796731200.1")]
		[TestCase("2.1796126400.1796731200.1.00")]
		[TestCase("1.1796126400.1796731200.2.00")]
		[TestCase("1.-1.1796731200.1.00")]
		public void ABrokenTicketIsNone(string aTicket)
		{
			var now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
			Assert.IsNull(TestCredentials.Of().ReadTicket(aTicket, now));
		}

		[Test]
		public void AForgedTicketIsNone()
		{
			var now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
			var credentials = TestCredentials.Of();
			string[] parts = credentials.IssueTicket(now, false).Split('.');
			// later, or kept by the browser: the mac signs both
			Assert.IsNull(credentials.ReadTicket(string.Join(".", parts[0], parts[1], (long.Parse(parts[2]) + 86400).ToString(), parts[3], parts[4]), now));
			Assert.IsNull(credentials.ReadTicket(string.Join(".", parts[0], parts[1], parts[2], "1", parts[4]), now));
			Assert.IsNull(credentials.ReadTicket(string.Join(".", parts[0], parts[1], parts[2], parts[3], parts[4].ToUpperInvariant()), now));
		}

		[TestCase("", "AAECAwQFBgcICQoLDA0ODw==", 220000)]
		[TestCase("not base64!", "AAECAwQFBgcICQoLDA0ODw==", 220000)]
		[TestCase("AAECAw==", "AAECAwQFBgcICQoLDA0ODw==", 220000)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "not base64!", 220000)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "AAECAwQFBgcICQoLDA0ODw==", 0)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "AAECAwQFBgcICQoLDA0ODw==", -1)]
		// out of a sane range: a typo, or a hash that would take minutes
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "AAECAwQFBgcICQoLDA0ODw==", 9999)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "AAECAwQFBgcICQoLDA0ODw==", 10000001)]
		[TestCase("novLPKt3YwdoQrnYpC+f/QhjspkDp84d3qTXRpz1beQ=", "AAECAwQFBgcICQoLDA0ODw==", int.MaxValue)]
		public void ABrokenHashLetsNobodyIn(string aHash, string aSalt, int aIterations)
		{
			Assert.IsNull(WebCredentials.FromStored("xdccgetarr", aHash, aSalt, aIterations, TestCredentials.Key("key")));

			string problem;
			var credentials = FromSettings(Stored(aHash.Length > 0 ? aHash : "x", aSalt, aIterations), null, out problem);
			StringAssert.Contains("is broken: nobody can log in. Empty Password and restart XG for the default password xgisgreat", problem);
			Assert.IsFalse(credentials.VerifyAsync("xdccgetarr", "xgisgreat").Result);
			Assert.IsFalse(credentials.IsDefaultPassword);
			Assert.IsFalse(credentials.CanLogIn());
			Assert.IsNull(credentials.IssueTicket(DateTime.UtcNow, true), "no cookie logs in");
		}

		[Test]
		public void AnEmptyPasswordBecomesTheHashOfTheDefault()
		{
			foreach (string empty in new[] { "", "  " })
			{
				// the salt of the password that was there is replaced
				var settings = Stored(empty, Salt, 220000, "someone");
				Assert.IsTrue(WebCredentials.MigratePlainText(settings));
				// never left empty: an older XG would take that for an empty password
				Assert.AreEqual(32, Convert.FromBase64String(settings.Password).Length);
				Assert.AreNotEqual(Salt, settings.PasswordSalt);
				Assert.AreEqual(220000, settings.PasswordIterations);
				Assert.AreEqual("someone", settings.Username);

				var credentials = FromSettings(settings);
				// the first start setup asks for an own password again
				Assert.IsTrue(credentials.IsDefaultPassword);
				Assert.IsTrue(credentials.VerifyAsync("someone", "xgisgreat").Result);
			}
		}

		[Test]
		public void APlainTextPasswordBecomesItsHash()
		{
			var settings = Stored("my old one");
			Assert.IsTrue(WebCredentials.MigratePlainText(settings));
			var credentials = FromSettings(settings);
			Assert.IsTrue(credentials.VerifyAsync("xdccgetarr", "my old one").Result);
			Assert.IsFalse(credentials.IsDefaultPassword);
			Assert.AreNotEqual("my old one", settings.Password);
			Assert.AreEqual(credentials.PasswordHash, settings.Password);
			Assert.AreEqual(credentials.Salt, settings.PasswordSalt);
			Assert.AreEqual(220000, settings.PasswordIterations);

			// the default in plain text too: still the default
			var plainDefault = Stored("xgisgreat");
			WebCredentials.MigratePlainText(plainDefault);
			Assert.IsTrue(FromSettings(plainDefault).IsDefaultPassword);

			// once
			Assert.IsFalse(WebCredentials.MigratePlainText(settings));
			Assert.AreEqual(credentials.PasswordHash, settings.Password);

			// what is not migrated is no hash, and lets nobody in
			string problem;
			Assert.IsFalse(FromSettings(Stored("my old one"), null, out problem).CanLogIn());
			Assert.IsNotNull(problem);
		}

		[Test]
		public void AHashOfOtherIterationsIsTakenAndHashedAgainAtTheLogin()
		{
			var stored = TestCredentials.Of("xdccgetarr", "an own one");
			Assert.AreEqual(WebCredentials.MinIterations, stored.HashIterations);
			Assert.IsTrue(stored.NeedsRehash);
			Assert.IsTrue(stored.VerifyAsync("xdccgetarr", "an own one").Result);

			var rehashed = stored.Rehashed("an own one");
			Assert.AreEqual(220000, rehashed.HashIterations);
			Assert.IsFalse(rehashed.NeedsRehash);
			Assert.AreNotEqual(stored.Salt, rehashed.Salt);
			Assert.IsTrue(rehashed.VerifyAsync("xdccgetarr", "an own one").Result);
			Assert.IsFalse(WebCredentials.Create("xdccgetarr", "x", TestCredentials.Key("key")).NeedsRehash);
		}

		[Test]
		public void TheEnvironmentsUsernameGoesFirst()
		{
			var settings = Stored(Hash, Salt, 220000, "someone");
			Assert.AreEqual("other", FromSettings(settings, "other").Username);
			Assert.AreEqual("someone", settings.Username, "never written");

			string problem;
			var credentials = FromSettings(Stored(Hash, Salt, 220000, "a:b"), null, out problem);
			Assert.AreEqual("xdccgetarr", credentials.Username);
			StringAssert.Contains("the Username in xg.config is wrong (username must not contain ':')", problem);
			Assert.AreEqual("xdccgetarr", FromSettings(Stored(Hash, Salt, 220000, ""), null, out problem).Username);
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
		[TestCase("a\nb", "username must not contain control or invisible format characters")]
		[TestCase(" admin", "username must not start or end with a space")]
		[TestCase("admin\u00a0", "username must not start or end with a space")]
		[TestCase("ad min", null)]
		// a zero-width space, a direction mark, and a tag character beyond U+FFFF
		[TestCase("ad\u200bmin", "username must not contain control or invisible format characters")]
		[TestCase("\u200fadmin", "username must not contain control or invisible format characters")]
		[TestCase("admin\U000E0041", "username must not contain control or invisible format characters")]
		[TestCase("\U0001F600", null)]
		public void AUsernameHasNoColon(string aUsername, string aError)
		{
			Assert.AreEqual(aError, WebCredentials.UsernameError(aUsername));
		}

		[Test]
		public void AUsernameIsMeasuredAsItIsKept()
		{
			// U+0958 is two characters in NFC: 200 of them are 400 as XG keeps them
			string longer = new string('\u0958', 200);
			Assert.AreEqual(400, WebCredentials.Canonical(longer).Length);
			Assert.AreEqual("username must be at most 256 characters", WebCredentials.UsernameError(longer));
			Assert.IsNull(WebCredentials.UsernameError(new string('\u0958', 128)));
		}

		[Test]
		public void AUsernameIsValidText()
		{
			// a lone half of a surrogate pair, as JSON can send it (an attribute could not hold it)
			Assert.AreEqual("username must be valid text", WebCredentials.UsernameError("ad" + (char)0xD800 + "min"));
			Assert.AreEqual("username must be valid text", WebCredentials.UsernameError("admin" + (char)0xDC00));
		}

		[Test]
		public void AUsernameIsInNfcAndLowerCase()
		{
			// é as one character and as e with a combining accent
			var credentials = TestCredentials.Of("Ren\u00e9", "an own one");
			Assert.AreEqual("ren\u00e9", credentials.Username);
			Assert.IsTrue(credentials.VerifyAsync("RENE\u0301", "an own one").Result);
			Assert.IsTrue(credentials.WithUsername("Rene\u0301").VerifyAsync("ren\u00e9", "an own one").Result);
			Assert.IsFalse(credentials.VerifyAsync("rene", "an own one").Result);
			Assert.IsFalse(credentials.VerifyAsync("ren" + (char)0xD800, "an own one").Result);
			Assert.IsNull(WebCredentials.Canonical("ren" + (char)0xD800));
		}

		static string Basic(string aText)
		{
			return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(aText));
		}

		[Test]
		public void BasicChecksBothAndRemembersWhatItVerified()
		{
			var credentials = WebCredentials.Create("xdccgetarr", "an own one", TestCredentials.Key("key"));
			Assert.IsNull(credentials.VerifyBasicAsync(null).Result);
			Assert.IsNull(credentials.VerifyBasicAsync("Bearer x").Result);
			Assert.IsNull(credentials.VerifyBasicAsync(Basic("no colon")).Result);
			Assert.AreEqual(false, credentials.VerifyBasicAsync(Basic("admin:an own one")).Result);
			Assert.AreEqual(false, credentials.VerifyBasicAsync(Basic("xdccgetarr:wrong")).Result);
			Assert.AreEqual(false, credentials.VerifyBasicAsync(Basic(":an own one")).Result);

			var first = Stopwatch.StartNew();
			Assert.AreEqual(true, credentials.VerifyBasicAsync(Basic("xdccgetarr:an own one")).Result);
			first.Stop();
			var second = Stopwatch.StartNew();
			for (int i = 0; i < 10; i++)
			{
				Assert.AreEqual(true, credentials.VerifyBasicAsync(Basic("xdccgetarr:an own one")).Result);
			}
			second.Stop();
			// 220,000 iterations once, not for every request
			Assert.Less(second.Elapsed.TotalMilliseconds, first.Elapsed.TotalMilliseconds, "ten remembered take less than one hashed");

			// a wrong one is never remembered as right, and new credentials remember nothing
			Assert.AreEqual(false, credentials.VerifyBasicAsync(Basic("xdccgetarr:an own one ")).Result);
			Assert.AreEqual(false, credentials.WithPassword("another").VerifyBasicAsync(Basic("xdccgetarr:an own one")).Result);
			Assert.AreEqual(false, credentials.WithUsername("someone").VerifyBasicAsync(Basic("xdccgetarr:an own one")).Result);
			Assert.AreEqual(true, credentials.WithUsername("someone").VerifyBasicAsync(Basic("SomeOne:an own one")).Result);
		}

		[Test]
		public void TheMigrationLeavesNoPlainTextInXgConfig()
		{
			using (var snapshot = new XgConfigSnapshot())
			{
				string file = snapshot.File;
				// an xg.config of an XG before the hash, or of an old backup restored
				File.WriteAllText(file, "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><userSettings><XG.Config.Properties.Settings>" +
					"<setting name=\"Password\" serializeAs=\"String\"><value>my plain old one</value></setting>" +
					"<setting name=\"IrcPasswort\" serializeAs=\"String\"><value>nickserv secret</value></setting>" +
					"</XG.Config.Properties.Settings></userSettings></configuration>");
				var settings = new Settings();
				Assert.AreEqual("my plain old one", settings.Password);
				Assert.AreEqual("xdccgetarr", settings.Username, "an existing install gets the default username");

				// what XG's start runs (Programm.PrepareSettings)
				Assert.IsTrue(WebCredentials.MigrateAndSave(settings));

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
				Assert.IsFalse(WebCredentials.MigrateAndSave(next));
				Assert.AreEqual(text, File.ReadAllText(file));
				Assert.IsTrue(FromSettings(next).VerifyAsync("xdccgetarr", "my plain old one").Result);

				// emptied (a lost password): the default's hash is written, never an empty Password
				next.Password = "";
				next.Save();
				var reset = new Settings();
				Assert.AreEqual("", reset.Password);
				Assert.IsTrue(WebCredentials.MigrateAndSave(reset));
				xml.Load(file);
				Assert.AreEqual(32, Convert.FromBase64String(value("Password")).Length);
				Assert.IsTrue(FromSettings(new Settings()).IsDefaultPassword);
			}
		}
	}
}
