//
//  PasswordTest.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  This program is free software; you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation; either version 2 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program; if not, write to the Free Software
//  Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA 02111-1307 USA
//

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class PasswordTest
	{
		static PasswordChange Parse(string aJson, List<string> aErrors)
		{
			return PasswordChange.Parse((JObject)Json.Parse(aJson), aErrors);
		}

		[Test]
		public void ChecksTheCurrentPassword()
		{
			var errors = new List<string>();
			var credentials = TestCredentials.Of();
			Assert.IsTrue(Parse("{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"new one\"}", errors).IsCurrentAsync(credentials).Result);
			Assert.IsFalse(Parse("{\"currentPassword\":\"xgisgreat \",\"newPassword\":\"new one\"}", errors).IsCurrentAsync(credentials).Result);
			Assert.IsFalse(Parse("{\"currentPassword\":\"\",\"newPassword\":\"new one\"}", errors).IsCurrentAsync(credentials).Result);
			Assert.IsFalse(Parse("{\"currentPassword\":\"xgisgreat\",\"username\":\"new\"}", errors).IsCurrentAsync(null).Result);
			CollectionAssert.IsEmpty(errors);
		}

		[Test]
		public void TheDefaultIsTheOneOfAnEmptyPassword()
		{
			// empty in xg.config: the default, which the first start setup asks to change
			Assert.AreEqual("", new Settings().Properties["Password"].DefaultValue);
			Assert.AreEqual(WebCredentials.DefaultUsername, new Settings().Properties["Username"].DefaultValue);
			Assert.IsTrue(TestCredentials.Of().IsDefaultPassword);
			Assert.IsFalse(TestCredentials.Of(WebCredentials.DefaultUsername, "xgisgreat ").IsDefaultPassword);
		}

		[Test]
		public void RefusesWhatIsWrong()
		{
			foreach (string body in new[]
			{
				"{}",
				"{\"newPassword\":\"new\"}",
				"{\"username\":\"new\"}",
				"{\"currentPassword\":\"xgisgreat\"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"\"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"   \"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":5}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"new\\r\\nline\"}",
				// the default again: the first-start setup would never end
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"xgisgreat\"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"" + new string('a', PasswordChange.MaxLength + 1) + "\"}",
				"{\"currentPassword\":\"xgisgreat\",\"username\":\"\"}",
				"{\"currentPassword\":\"xgisgreat\",\"username\":\"  \"}",
				"{\"currentPassword\":\"xgisgreat\",\"username\":\"a:b\"}",
				"{\"currentPassword\":\"xgisgreat\",\"username\":\"a\\tb\"}",
				"{\"currentPassword\":\"xgisgreat\",\"username\":\"" + new string('a', WebCredentials.MaxUsernameLength + 1) + "\"}",
				"{\"currentPassword\":\"xgisgreat\",\"username\":\"new\",\"newPassword\":\"\"}",
				// longer than 256 once in NFC, as XG keeps it
				"{\"currentPassword\":\"xgisgreat\",\"username\":\"" + new string('\u0958', 200) + "\"}"
			})
			{
				var errors = new List<string>();
				Parse(body, errors);
				Assert.IsNotEmpty(errors, body);
			}
			var colon = new List<string>();
			Parse("{\"currentPassword\":\"xgisgreat\",\"username\":\"a:b\",\"newPassword\":\"new one\"}", colon);
			CollectionAssert.AreEqual(new[] { "username must not contain ':'" }, colon);
		}

		[Test]
		public void SetsTheNewPasswordAsItsHashAndAnswersTheNewCookie()
		{
			var settings = new Settings();
			settings.Password = "";
			var credentials = TestCredentials.Of();
			var errors = new List<string>();
			var change = Parse("{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"a new one\"}", errors);
			int saved = 0;

			var next = change.ApplyTo(settings, credentials, () => saved++);
			Assert.AreEqual(1, saved);
			// Sonarr's hash, never the password
			Assert.AreEqual(next.PasswordHash, settings.Password);
			Assert.AreEqual(next.Salt, settings.PasswordSalt);
			Assert.AreEqual(WebCredentials.Iterations, settings.PasswordIterations);
			Assert.AreEqual(WebCredentials.DefaultUsername, settings.Username);
			Assert.IsTrue(next.VerifyAsync("xdccgetarr", "a new one").Result);
			Assert.IsFalse(next.VerifyPasswordAsync("xgisgreat").Result);
			// the cookie of the new password; the old one logs in no more
			string hash = next.SessionToken;
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/servers", hash, hash, "XMLHttpRequest"));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", credentials.SessionToken, hash, "XMLHttpRequest"));
		}

		[Test]
		public void SetsTheNewUsernameInLowerCaseWithThePasswordItHas()
		{
			var settings = new Settings();
			var credentials = TestCredentials.Of("xdccgetarr", "an own one");
			var change = Parse("{\"currentPassword\":\"an own one\",\"username\":\"Someone\"}", new List<string>());
			Assert.IsTrue(change.ChangesUsername(credentials));
			Assert.IsFalse(Parse("{\"currentPassword\":\"x\",\"username\":\"XdccGetarr\"}", new List<string>()).ChangesUsername(credentials));

			var next = change.ApplyTo(settings, credentials, () => {});
			Assert.AreEqual("someone", settings.Username);
			Assert.AreEqual("someone", next.Username);
			Assert.AreEqual(credentials.PasswordHash, settings.Password);
			Assert.IsTrue(next.VerifyAsync("someone", "an own one").Result);
			Assert.IsFalse(next.VerifyAsync("xdccgetarr", "an own one").Result);
			Assert.AreNotEqual(credentials.SessionToken, next.SessionToken);
		}

		[Test]
		public void AFailedSaveKeepsTheOldCredentials()
		{
			var settings = new Settings();
			settings.Username = "old";
			settings.Password = "";
			settings.PasswordSalt = "";
			settings.PasswordIterations = 0;
			var change = Parse("{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"a new one\",\"username\":\"new\"}", new List<string>());
			Assert.Throws<InvalidOperationException>(() => change.ApplyTo(settings, TestCredentials.Of("old"), () => { throw new InvalidOperationException(); }));
			Assert.AreEqual("old", settings.Username);
			Assert.AreEqual("", settings.Password);
			Assert.AreEqual("", settings.PasswordSalt);
			Assert.AreEqual(0, settings.PasswordIterations);
		}

		[Test]
		public void PasswordAndFileHandlersNeedTheLoginAndTheHeader()
		{
			string hash = TestCredentials.Cookie;
			foreach (string path in new[] { "/password", "/config/filehandlers" })
			{
				Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("PUT", path, null, hash, "XMLHttpRequest"), path);
				Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("PUT", path, hash.Substring(1), hash, "XMLHttpRequest"), path);
				Assert.AreEqual(Access.NoCsrfHeader, Auth.Decide("PUT", path, hash, hash, null), path);
				Assert.AreEqual(Access.Allowed, Auth.Decide("PUT", path, hash, hash, "XMLHttpRequest"), path);
			}
		}
	}
}
