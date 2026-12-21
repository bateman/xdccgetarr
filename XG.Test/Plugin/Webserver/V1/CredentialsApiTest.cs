//
//  CredentialsApiTest.cs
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
using NUnit.Framework;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// The username beside the web password, and both kept as a hash: PUT /password, the login, GET /config.
	/// </summary>
	[TestFixture]
	public class CredentialsApiTest : V1RouterFixture
	{
		static string Login(string aUsername, string aPassword)
		{
			return "{\"username\":\"" + aUsername + "\",\"password\":\"" + aPassword + "\"}";
		}

		HttpResponseData LoginAs(string aUsername, string aPassword)
		{
			return Send(Request("POST", "/api/v1/login", Login(aUsername, aPassword), false, false));
		}

		// a request with the cookie of the credentials XG has now
		HttpRequestData Current(string aMethod, string aPath, string aBody = null)
		{
			var request = Request(aMethod, aPath, aBody);
			request.Cookies[Auth.CookieName] = State.SessionToken;
			return request;
		}

		[Test]
		public void TheUsernameChangesWithTheCurrentPasswordOnly()
		{
			State.Settings.Password = "";
			// the current password is asked, and a wrong one waits
			var wrong = Send("PUT", "/api/v1/password", "{\"currentPassword\":\"wrong\",\"username\":\"someone\"}");
			AssertError(wrong, HttpStatus.BadRequest, PasswordChange.WrongCurrent);
			CollectionAssert.AreEqual(new[] { Auth.FailedLoginDelay }, Delays);
			AssertError(Send("PUT", "/api/v1/password", "{\"username\":\"someone\"}"), HttpStatus.BadRequest, "currentPassword is required");
			Assert.AreEqual("xdccgetarr", State.Credentials.Username);
			Assert.AreEqual("xdccgetarr", State.Settings.Username);
			Assert.AreEqual("", State.Settings.Password);

			// no ':', which ends the username of Basic
			AssertError(Send("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"username\":\"some:one\"}"), HttpStatus.BadRequest, "username must not contain ':'");
			Assert.AreEqual(1, Delays.Count, "refused before the password is checked");

			var saved = Send("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"username\":\"SomeOne\"}");
			Assert.AreEqual(HttpStatus.NoContent, saved.StatusCode, saved.BodyText());
			Assert.AreEqual("someone", State.Credentials.Username);
			Assert.AreEqual("someone", State.Settings.Username);
			StringAssert.StartsWith("xg.password=" + State.SessionToken + ";", saved.SetCookies.Single());
			Assert.AreNotEqual(Hash, State.SessionToken, "every other browser logs in again");
			// the password stays the one it was, now as a hash in xg.config
			Assert.IsTrue(State.Credentials.IsDefaultPassword);
			Assert.AreEqual(State.Credentials.PasswordHash, State.Settings.Password);

			Assert.AreEqual("someone", (string)Body(Send(Current("GET", "/api/v1/config")))["username"]);
			Assert.AreEqual(HttpStatus.Unauthorized, LoginAs("xdccgetarr", "xgisgreat").StatusCode);
			Assert.AreEqual(HttpStatus.NoContent, LoginAs("someone", "xgisgreat").StatusCode);
		}

		[Test]
		public void BothChangeAtOnce()
		{
			var saved = Send("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"username\":\"someone\",\"newPassword\":\"an own one\"}");
			Assert.AreEqual(HttpStatus.NoContent, saved.StatusCode, saved.BodyText());
			Assert.IsTrue(State.Credentials.VerifyAsync("someone", "an own one").Result);
			Assert.IsFalse(State.Credentials.IsDefaultPassword);
			StringAssert.DoesNotContain("an own one", State.Settings.Password);
			Assert.AreEqual(WebCredentials.Iterations, State.Settings.PasswordIterations);

			Assert.AreEqual(HttpStatus.Unauthorized, LoginAs("someone", "xgisgreat").StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, LoginAs("xdccgetarr", "an own one").StatusCode);
			var login = LoginAs("someone", "an own one");
			Assert.AreEqual(HttpStatus.NoContent, login.StatusCode);
			StringAssert.StartsWith("xg.password=" + State.SessionToken + ";", login.SetCookies.Single());

			// the new password is the current one now
			AssertError(Send(Current("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"third\"}")), HttpStatus.BadRequest, PasswordChange.WrongCurrent);
		}

		[Test]
		public void TheEnvironmentsUsernameIsReadOnly()
		{
			var variables = new Dictionary<string, string> { { SecurityEnvironment.UsernameVariable, "Admin" } };
			State.SecurityEnvironment = SecurityEnvironment.Read(aName => variables.TryGetValue(aName, out string value) ? value : null);
			State.Credentials = State.Credentials.WithUsername(State.SecurityEnvironment.Username);

			var config = Body(Send(Current("GET", "/api/v1/config")));
			Assert.AreEqual("admin", (string)config["username"]);
			CollectionAssert.Contains(config["fromEnvironment"].Select(t => (string)t), "username");

			AssertError(Send(Current("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"username\":\"someone\"}")), HttpStatus.BadRequest,
				"username is set from the environment (XG__AUTH__USERNAME): change it there");
			CollectionAssert.IsEmpty(Delays);
			// its own value, or none: the password changes, xg.config's username stays
			var saved = Send(Current("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"username\":\"ADMIN\",\"newPassword\":\"an own one\"}"));
			Assert.AreEqual(HttpStatus.NoContent, saved.StatusCode, saved.BodyText());
			Assert.IsTrue(State.Credentials.VerifyAsync("admin", "an own one").Result);
			Assert.AreEqual("xdccgetarr", State.Settings.Username);
		}

		[Test]
		public void AnEmptyPasswordInXgConfigIsTheDefaultAgain()
		{
			// lost: Password emptied in xg.config, XG restarted
			var settings = State.Settings;
			WebCredentials.Create("someone", "forgotten", "salt").WriteTo(settings, true);
			settings.Password = "";
			// as XG's start
			Assert.IsTrue(WebCredentials.MigratePlainText(settings));
			string problem;
			State.Credentials = WebCredentials.FromSettings(settings, null, "salt", out problem);
			Assert.IsNull(problem);

			var login = LoginAs("someone", "xgisgreat");
			Assert.AreEqual(HttpStatus.NoContent, login.StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, LoginAs("someone", "forgotten").StatusCode);
			// and the first start setup asks for an own password again
			Assert.IsTrue((bool)Body(Send(Current("GET", "/api/v1/auth")))["passwordIsDefault"]);
			var own = Send(Current("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"an own one\"}"));
			Assert.AreEqual(HttpStatus.NoContent, own.StatusCode, own.BodyText());
			Assert.IsFalse((bool)Body(Send(Current("GET", "/api/v1/auth")))["passwordIsDefault"]);
		}

		[Test]
		public void TheLoginHashesAgainWithSonarrsIterations()
		{
			// the fixture's hash has the fewest iterations XG takes
			State.Settings.Password = "";
			Assert.AreEqual(WebCredentials.MinIterations, State.Credentials.HashIterations);
			var login = LoginAs("xdccgetarr", "xgisgreat");
			Assert.AreEqual(HttpStatus.NoContent, login.StatusCode);
			Assert.AreEqual(WebCredentials.Iterations, State.Credentials.HashIterations);
			Assert.AreEqual(WebCredentials.Iterations, State.Settings.PasswordIterations);
			Assert.AreEqual(State.Credentials.PasswordHash, State.Settings.Password);
			// nobody is logged out by it
			Assert.AreEqual(Hash, State.SessionToken);
			StringAssert.StartsWith("xg.password=" + Hash + ";", login.SetCookies.Single());
			Assert.AreEqual(HttpStatus.NoContent, LoginAs("xdccgetarr", "xgisgreat").StatusCode);
			Assert.AreEqual(WebCredentials.Iterations, State.Credentials.HashIterations);
		}

		[Test]
		public void AReHashNeverUndoesAChangeOfThePassword()
		{
			// a login verified the fixture's hash, of other iterations; before it hashes again, the password changes
			var verified = State.Credentials;
			Assert.IsTrue(verified.NeedsRehash);
			Assert.IsTrue(verified.VerifyAsync("xdccgetarr", "xgisgreat").Result);
			var changed = Send("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"an own one\"}");
			Assert.AreEqual(HttpStatus.NoContent, changed.StatusCode, changed.BodyText());
			var current = State.Credentials;
			string saved = State.Settings.Password;

			var auth = new AuthHandler(State, aDelay => System.Threading.Tasks.Task.CompletedTask);
			Assert.IsFalse(auth.Rehash(verified, "xgisgreat"));
			Assert.AreSame(current, State.Credentials);
			Assert.AreEqual(saved, State.Settings.Password);
			Assert.IsTrue(State.Credentials.VerifyAsync("xdccgetarr", "an own one").Result);
			Assert.IsFalse(State.Credentials.VerifyAsync("xdccgetarr", "xgisgreat").Result);

			// with the credentials XG has, it does hash again
			State.Credentials = verified;
			Assert.IsTrue(auth.Rehash(verified, "xgisgreat"));
			Assert.AreEqual(WebCredentials.Iterations, State.Credentials.HashIterations);
		}

		[Test]
		public void NoAnswerHoldsTheHash()
		{
			var credentials = State.Credentials;
			foreach (var answer in new[] { Send(Current("GET", "/api/v1/config")), Send(Current("GET", "/api/v1/auth")), Send(Current("GET", "/api/v1/system/status")) })
			{
				StringAssert.DoesNotContain(credentials.PasswordHash, answer.BodyText());
				StringAssert.DoesNotContain(credentials.Salt, answer.BodyText());
			}
		}
	}
}
