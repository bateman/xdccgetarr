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
using XG.Plugin.Webserver.V1;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class PasswordTest
	{
		const string Salt = "salt";

		static PasswordChange Parse(string aJson, List<string> aErrors)
		{
			return PasswordChange.Parse((JObject)Json.Parse(aJson), aErrors);
		}

		[Test]
		public void ChecksTheCurrentPassword()
		{
			var errors = new List<string>();
			string hash = Auth.HashPassword(Salt, "xgisgreat");
			Assert.IsTrue(Parse("{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"new one\"}", errors).IsCurrent(Salt, hash));
			Assert.IsFalse(Parse("{\"currentPassword\":\"xgisgreat \",\"newPassword\":\"new one\"}", errors).IsCurrent(Salt, hash));
			Assert.IsFalse(Parse("{\"currentPassword\":\"\",\"newPassword\":\"new one\"}", errors).IsCurrent(Salt, hash));
			CollectionAssert.IsEmpty(errors);
		}

		[Test]
		public void TheDefaultIsTheSettingsDefault()
		{
			Assert.AreEqual(Auth.DefaultPassword, new XG.Config.Properties.Settings().Properties["Password"].DefaultValue);
			Assert.IsTrue(Auth.IsDefaultPassword(Salt, Auth.HashPassword(Salt, "xgisgreat")));
			Assert.IsFalse(Auth.IsDefaultPassword(Salt, Auth.HashPassword(Salt, "xgisgreat ")));
		}

		[Test]
		public void RefusesWhatIsWrong()
		{
			foreach (string body in new[]
			{
				"{}",
				"{\"newPassword\":\"new\"}",
				"{\"currentPassword\":\"xgisgreat\"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"\"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"   \"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":5}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"new\\r\\nline\"}",
				// the default again: the first-start setup would never end
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"xgisgreat\"}",
				"{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"" + new string('a', PasswordChange.MaxLength + 1) + "\"}"
			})
			{
				var errors = new List<string>();
				Parse(body, errors);
				Assert.IsNotEmpty(errors, body);
			}
		}

		[Test]
		public void SetsTheNewPasswordAndAnswersItsHash()
		{
			var settings = new Settings();
			settings.Password = "xgisgreat";
			var errors = new List<string>();
			var change = Parse("{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"a new one\"}", errors);
			int saved = 0;

			string hash = change.ApplyTo(settings, Salt, () => saved++);
			Assert.AreEqual("a new one", settings.Password);
			Assert.AreEqual(1, saved);
			// the cookie of the new password; the old one logs in no more
			Assert.AreEqual(Auth.HashPassword(Salt, "a new one"), hash);
			Assert.AreEqual(Access.Allowed, Auth.Decide("GET", "/servers", hash, hash, "XMLHttpRequest"));
			Assert.AreEqual(Access.NotLoggedIn, Auth.Decide("GET", "/servers", Auth.HashPassword(Salt, "xgisgreat"), hash, "XMLHttpRequest"));
		}

		[Test]
		public void AFailedSaveKeepsTheOldPassword()
		{
			var settings = new Settings();
			settings.Password = "xgisgreat";
			var change = Parse("{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"a new one\"}", new List<string>());
			Assert.Throws<InvalidOperationException>(() => change.ApplyTo(settings, Salt, () => { throw new InvalidOperationException(); }));
			Assert.AreEqual("xgisgreat", settings.Password);
		}

		[Test]
		public void PasswordAndFileHandlersNeedTheLoginAndTheHeader()
		{
			string hash = Auth.HashPassword(Salt, "xgisgreat");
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
