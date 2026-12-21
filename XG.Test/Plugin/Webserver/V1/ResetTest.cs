//
//  ResetTest.cs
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
using System.Text.RegularExpressions;
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// Sonarr's reset of a lost password: a token written to the log, single use, 15 minutes, one at a
	/// time, one request a minute per address; or the token of XG__AUTH__RESETTOKEN, once.
	/// </summary>
	[TestFixture]
	public class ResetTest : V1RouterFixture
	{
		DateTime _now;
		MemoryAppender _log;
		Level _rootLevel;

		[SetUp]
		public void SetUp()
		{
			_now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
			State.Clock = () => _now;
			State.Reset = new PasswordReset(null, () => _now);
			_log = new MemoryAppender { Threshold = Level.Debug };
			_log.ActivateOptions();
			var hierarchy = (Hierarchy)log4net.LogManager.GetRepository(typeof(LoginLockout).Assembly);
			hierarchy.Root.AddAppender(_log);
			_rootLevel = hierarchy.Root.Level;
			hierarchy.Root.Level = Level.Debug;
			hierarchy.Configured = true;
		}

		[TearDown]
		public void TearDown()
		{
			var hierarchy = (Hierarchy)log4net.LogManager.GetRepository(typeof(LoginLockout).Assembly);
			hierarchy.Root.RemoveAppender(_log);
			hierarchy.Root.Level = _rootLevel;
		}

		string[] Logged(string aStart)
		{
			return _log.GetEvents().Where(e => e.LoggerName == "Auth").Select(e => e.Level + " " + e.RenderedMessage).Where(m => m.Contains(aStart)).ToArray();
		}

		HttpResponseData RequestToken(string aAddress = "192.0.2.1")
		{
			var request = Request("POST", "/api/v1/reset-password/request", null, false);
			request.RemoteAddress = aAddress;
			return Send(request);
		}

		// the token of the last Auth-ResetRequested line
		string TokenOfTheLog()
		{
			var line = Logged("Auth-ResetRequested").Last();
			return Regex.Match(line, "token: (\\S+) valid for 15 minutes").Groups[1].Value;
		}

		HttpResponseData Reset(string aToken, string aUsername = "someone", string aPassword = "an own one", string aConfirmation = null, string aAddress = "192.0.2.1")
		{
			var body = new JObject { { "token", aToken }, { "username", aUsername }, { "password", aPassword }, { "passwordConfirmation", aConfirmation ?? aPassword } };
			var request = Request("POST", "/api/v1/reset-password", body.ToString(), false);
			request.RemoteAddress = aAddress;
			return Send(request);
		}

		[Test]
		public void TheTokenIsSonarrs()
		{
			var tokens = Enumerable.Range(0, 50).Select(i => PasswordReset.NewToken()).ToList();
			Assert.IsTrue(tokens.All(t => Regex.IsMatch(t, "^[ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789]{20}$")), string.Join(" ", tokens));
			Assert.AreEqual(50, tokens.Distinct().Count());
		}

		[Test]
		public void ATokenOfTheLogResetsBothOnce()
		{
			var requested = RequestToken();
			Assert.AreEqual(HttpStatus.OK, requested.StatusCode);
			Assert.IsFalse((bool)Body(requested)["tokenUnavailable"]);
			string token = TokenOfTheLog();
			// never in the answer
			StringAssert.DoesNotContain(token, requested.BodyText());
			StringAssert.StartsWith("WARN Auth-ResetRequested ip 192.0.2.1 token: ", Logged("Auth-ResetRequested").Single());

			var reset = Reset(token, "SomeOne");
			Assert.AreEqual(HttpStatus.NoContent, reset.StatusCode, reset.BodyText());
			// not logged in by it, and every login ends
			CollectionAssert.IsEmpty(reset.SetCookies);
			Assert.IsFalse(State.IsLoggedIn(Hash));
			Assert.AreEqual("someone", State.Settings.Username);
			Assert.IsTrue(State.Credentials.VerifyAsync("someone", "an own one").Result);
			StringAssert.DoesNotContain("an own one", State.Settings.Password);
			CollectionAssert.AreEqual(new[] { "WARN Auth-PasswordReset ip 192.0.2.1 username 'someone'" }, Logged("Auth-PasswordReset"));

			// single use
			var again = Reset(token, "other");
			Assert.AreEqual(HttpStatus.Unauthorized, again.StatusCode);
			Assert.AreEqual(true, (bool)Body(again)["resetFailed"]);
			Assert.AreEqual("Invalid or expired reset token", (string)Body(again)["message"]);
			Assert.AreEqual("someone", State.Credentials.Username);
		}

		[Test]
		public void ATokenLastsFifteenMinutes()
		{
			RequestToken();
			string token = TokenOfTheLog();
			_now = _now.AddMinutes(15);
			Assert.AreEqual(HttpStatus.Unauthorized, Reset(token).StatusCode);
			Assert.IsTrue(State.Credentials.VerifyAsync("xdccgetarr", "xgisgreat").Result);

			// a new one may be asked for then
			Assert.IsFalse((bool)Body(RequestToken())["tokenUnavailable"]);
			Assert.AreEqual(HttpStatus.NoContent, Reset(TokenOfTheLog()).StatusCode);
		}

		[Test]
		public void OneRequestAMinuteAndOneTokenAtATime()
		{
			RequestToken();
			string first = TokenOfTheLog();
			_now = _now.AddSeconds(30);
			Assert.IsTrue((bool)Body(RequestToken())["tokenUnavailable"], "throttled");
			CollectionAssert.AreEqual(new[] { "DEBUG Auth-ResetThrottled ip 192.0.2.1" }, Logged("Auth-ResetThrottled"));
			// another address: the token is still active
			Assert.IsTrue((bool)Body(RequestToken("198.51.100.7"))["tokenUnavailable"]);
			CollectionAssert.AreEqual(new[] { "INFO Auth-ResetTokenActive ip 198.51.100.7 a password reset token has already been issued, restart XDCCGetarr to issue another" },
				Logged("Auth-ResetTokenActive"));
			Assert.AreEqual(1, Logged("Auth-ResetRequested").Length);
			// the first one stays valid
			Assert.AreEqual(HttpStatus.NoContent, Reset(first).StatusCode);
		}

		[Test]
		public void AWrongTokenCountsAndALockedOutAddressIsRefused()
		{
			RequestToken();
			string token = TokenOfTheLog();
			for (int i = 1; i < 5; i++)
			{
				var wrong = Reset("not the token");
				Assert.AreEqual(HttpStatus.Unauthorized, wrong.StatusCode);
				Assert.AreEqual(true, (bool)Body(wrong)["resetFailed"]);
			}
			var fifth = Reset("not the token");
			Assert.IsNotNull(Body(fifth)["lockoutUntil"]);
			// the right token too, which stays for later
			var locked = Reset(token);
			Assert.AreEqual(HttpStatus.Unauthorized, locked.StatusCode);
			Assert.IsTrue(State.Credentials.VerifyAsync("xdccgetarr", "xgisgreat").Result);
			_now = _now.AddMinutes(5);
			Assert.AreEqual(HttpStatus.NoContent, Reset(token).StatusCode);
			Assert.IsNull(State.Lockout.LockedUntil("192.0.2.1"));
		}

		[TestCase("", "an own one", "an own one")]
		[TestCase("someone", "", "")]
		[TestCase("someone", "an own one", "another")]
		[TestCase("  ", "an own one", "an own one")]
		public void MissingFieldsOrOtherPasswordsAreInvalidAndNotCounted(string aUsername, string aPassword, string aConfirmation)
		{
			RequestToken();
			string token = TokenOfTheLog();
			for (int i = 0; i < 6; i++)
			{
				var invalid = Reset(token, aUsername, aPassword, aConfirmation);
				Assert.AreEqual(HttpStatus.BadRequest, invalid.StatusCode);
				Assert.AreEqual(true, (bool)Body(invalid)["resetInvalid"]);
				Assert.AreEqual("Username and password are required, and the passwords must match", (string)Body(invalid)["message"]);
			}
			Assert.IsNull(State.Lockout.LockedUntil("192.0.2.1"));
			// and the token is still there
			Assert.AreEqual(HttpStatus.NoContent, Reset(token).StatusCode);
		}

		[Test]
		public void AUsernameOrPasswordXgRefusesKeepsTheToken()
		{
			RequestToken();
			string token = TokenOfTheLog();
			var colon = Reset(token, "some:one");
			Assert.AreEqual(HttpStatus.BadRequest, colon.StatusCode);
			Assert.AreEqual("username must not contain ':'", (string)Body(colon)["message"]);
			Assert.AreEqual(HttpStatus.BadRequest, Reset(token, "someone", "xgisgreat").StatusCode);
			Assert.AreEqual(HttpStatus.NoContent, Reset(token).StatusCode);
		}

		[Test]
		public void TheEnvironmentsUsernameStays()
		{
			var variables = new Dictionary<string, string> { { SecurityEnvironment.UsernameVariable, "admin" } };
			State.SecurityEnvironment = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			State.Credentials = State.Credentials.WithUsername("admin");
			RequestToken();
			string token = TokenOfTheLog();

			var other = Reset(token, "someone");
			Assert.AreEqual(HttpStatus.BadRequest, other.StatusCode);
			StringAssert.Contains("XG__AUTH__USERNAME", (string)Body(other)["message"]);
			Assert.IsNull(State.Lockout.LockedUntil("192.0.2.1"));

			// the token stays for a reset with that username
			Assert.AreEqual(HttpStatus.NoContent, Reset(token, "Admin").StatusCode);
			Assert.IsTrue(State.Credentials.VerifyAsync("admin", "an own one").Result);
			Assert.AreEqual("xdccgetarr", State.Settings.Username, "xg.config's stays");
		}

		[Test]
		public void AWrongTokenTellsNothingOfTheEnvironmentsUsername()
		{
			var variables = new Dictionary<string, string> { { SecurityEnvironment.UsernameVariable, "admin" } };
			State.SecurityEnvironment = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			State.Credentials = State.Credentials.WithUsername("admin");
			RequestToken();
			string token = TokenOfTheLog();

			// a wrong token with a wrong username is a wrong token: a 401, counted, without the variable
			for (int i = 1; i < 5; i++)
			{
				var wrong = Reset("not the token", "someone");
				Assert.AreEqual(HttpStatus.Unauthorized, wrong.StatusCode);
				Assert.AreEqual(AuthHandler.ResetFailed, (string)Body(wrong)["message"]);
				StringAssert.DoesNotContain("XG__AUTH__USERNAME", wrong.BodyText());
			}
			Assert.IsNotNull(Body(Reset("not the token", "someone"))["lockoutUntil"], "the 5th locks the address out");
			// locked: the right token is refused too, and tells nothing either
			var locked = Reset(token, "someone");
			Assert.AreEqual(HttpStatus.Unauthorized, locked.StatusCode);
			StringAssert.DoesNotContain("XG__AUTH__USERNAME", locked.BodyText());
		}

		[Test]
		public void TheConfiguredTokenWorksOnce()
		{
			string configured = "a configured token of 32 letters";
			State.Reset = new PasswordReset(configured, () => _now);
			Assert.AreEqual(PasswordReset.Configured.Set, State.Reset.ConfiguredToken);
			Assert.AreEqual(HttpStatus.NoContent, Reset(configured).StatusCode);
			CollectionAssert.AreEqual(new[] { "INFO Auth-ResetTokenDisabled ip 192.0.2.1 the configured password reset token has been used and is now disabled, remove the XG__AUTH__RESETTOKEN environment variable" },
				Logged("Auth-ResetTokenDisabled"));
			// disabled until XG starts again
			Assert.AreEqual(HttpStatus.Unauthorized, Reset(configured, "other").StatusCode);
			Assert.AreEqual("someone", State.Credentials.Username);
			Assert.AreEqual(PasswordReset.Configured.Set, State.Reset.ConfiguredToken, "the notice stays while the variable is set");
		}

		[Test]
		public void AShortConfiguredTokenIsIgnored()
		{
			State.Reset = new PasswordReset("too short", () => _now);
			Assert.AreEqual(PasswordReset.Configured.TooShort, State.Reset.ConfiguredToken);
			CollectionAssert.AreEqual(new[] { "ERROR Configured password reset token is shorter than 20 characters and will be ignored" },
				Logged("Configured password reset token"));
			Assert.AreEqual(HttpStatus.Unauthorized, Reset("too short").StatusCode);
		}

		[Test]
		public void TheHealthSaysAConfiguredTokenIsThere()
		{
			var none = Health.Check(new XG.Model.Domain.Server[0], new XG.Model.Domain.ApiKey[0], new KeyValuePair<string, string>[0]);
			Assert.IsFalse(none.Any(h => h.Source == Health.PasswordResetTokenCheck));
			var set = Health.Check(new XG.Model.Domain.Server[0], new XG.Model.Domain.ApiKey[0], new KeyValuePair<string, string>[0], null, PasswordReset.Configured.Set).Single(h => h.Source == Health.PasswordResetTokenCheck);
			Assert.AreEqual("notice", set.Type);
			Assert.AreEqual("A password reset token is configured. Remove the XG__AUTH__RESETTOKEN environment variable once you no longer need it", set.Message);
			var shorter = Health.Check(new XG.Model.Domain.Server[0], new XG.Model.Domain.ApiKey[0], new KeyValuePair<string, string>[0], null, PasswordReset.Configured.TooShort).Single(h => h.Source == Health.PasswordResetTokenCheck);
			Assert.AreEqual("warning", shorter.Type);
			Assert.AreEqual("The configured password reset token is shorter than 20 characters and is being ignored", shorter.Message);
		}

		[Test]
		public void TheResetNeedsTheHeaderAndForms()
		{
			var request = Request("POST", "/api/v1/reset-password/request", null, false, false);
			Assert.AreEqual(HttpStatus.Forbidden, Send(request).StatusCode);
			State.Security = new NetworkPolicy(AuthenticationMethod.Basic, AuthenticationRequired.Enabled, null);
			Assert.IsTrue((bool)Body(RequestToken())["tokenUnavailable"]);
			Assert.AreEqual(0, Logged("Auth-ResetRequested").Length);
		}
	}
}
