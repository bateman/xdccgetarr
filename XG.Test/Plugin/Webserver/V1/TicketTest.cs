//
//  TicketTest.cs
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
using System.IO;
using System.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// The login cookie as Sonarr's: 7 days, renewed once half of them passed, kept by the browser
	/// with Remember Me only; signed with the key of xg.sessionkey, so it lasts over a restart.
	/// </summary>
	[TestFixture]
	public class TicketTest : V1RouterFixture
	{
		DateTime _now;

		[SetUp]
		public void SetClock()
		{
			_now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
			State.Clock = () => _now;
		}

		string LoginTicket(bool aRememberMe, out string aCookie)
		{
			var login = Send(Request("POST", "/api/v1/login", "{\"username\":\"xdccgetarr\",\"password\":\"xgisgreat\",\"rememberMe\":" + (aRememberMe ? "true" : "false") + "}", false));
			Assert.AreEqual(HttpStatus.NoContent, login.StatusCode);
			aCookie = login.SetCookies.Single();
			return TicketOf(login);
		}

		HttpResponseData With(string aTicket)
		{
			var request = Request("GET", "/api/v1/system/status", null, false);
			request.Cookies[Auth.CookieName] = aTicket;
			return Send(request);
		}

		[TestCase(true)]
		[TestCase(false)]
		public void RenewedPastHalfWithTheSamePersistence(bool aRememberMe)
		{
			string cookie;
			string ticket = LoginTicket(aRememberMe, out cookie);
			Assert.AreEqual(aRememberMe, cookie.Contains("; Max-Age=604800"), cookie);

			// before half of the 7 days: nothing new
			_now = _now.AddDays(3);
			var early = With(ticket);
			Assert.AreEqual(HttpStatus.OK, early.StatusCode);
			CollectionAssert.IsEmpty(early.SetCookies);

			// past it: a ticket for 7 days from now, kept as the old one was
			_now = _now.AddDays(1);
			var late = With(ticket);
			Assert.AreEqual(HttpStatus.OK, late.StatusCode);
			string renewed = TicketOf(late);
			Assert.IsNotNull(renewed);
			Assert.AreEqual(aRememberMe, late.SetCookies.Single().Contains("; Max-Age=604800"));
			var read = State.Credentials.ReadTicket(renewed, _now);
			Assert.AreEqual(aRememberMe, read.Persistent);
			Assert.AreEqual(LoginLockout.UnixMilliseconds(_now.AddDays(7)) / 1000, read.Expires);

			// the old one ends after its 7 days, the new one goes on
			_now = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
			Assert.AreEqual(HttpStatus.Unauthorized, With(ticket).StatusCode);
			Assert.AreEqual(HttpStatus.OK, With(renewed).StatusCode);
		}

		[Test]
		public void NoRenewalOverACookieTheRouteSetsItself()
		{
			string cookie;
			string ticket = LoginTicket(true, out cookie);
			_now = _now.AddDays(5);
			var request = Request("POST", "/api/v1/logout", null, false);
			request.Cookies[Auth.CookieName] = ticket;
			var logout = Send(request);
			StringAssert.StartsWith("xg.password=;", logout.SetCookies.Single());
		}

		HttpResponseData Logout(string aTicket)
		{
			var request = Request("POST", "/api/v1/logout", null, false);
			request.Cookies[Auth.CookieName] = aTicket;
			return Send(request);
		}

		[Test]
		public void ALogoutEndsEveryCopyOfTheLoginRenewedOrNot()
		{
			string cookie;
			string first = LoginTicket(true, out cookie);
			// another browser in the same second: a login of its own
			string other = LoginTicket(true, out cookie);
			Assert.AreNotEqual(first, other);

			// past half of the 7 days the browser gets a renewal, and so does a copy of its first cookie
			_now = _now.AddDays(4);
			string renewed = TicketOf(With(first));
			Assert.IsNotNull(renewed);
			string otherRenewed = TicketOf(With(other));
			_now = _now.AddSeconds(1);
			string copy = TicketOf(With(first));
			Assert.IsNotNull(copy);
			Assert.AreNotEqual(renewed, copy);

			// the logout with the renewed cookie ends them all, and none is renewed any more
			_now = _now.AddSeconds(1);
			Assert.AreEqual(HttpStatus.NoContent, Logout(renewed).StatusCode);
			foreach (string ticket in new[] { first, renewed, copy })
			{
				var refused = With(ticket);
				Assert.AreEqual(HttpStatus.Unauthorized, refused.StatusCode);
				CollectionAssert.IsEmpty(refused.SetCookies);
			}
			// the copy's renewal would last nearly 7 days from the logout: refused until its end
			_now = _now.AddDays(6).AddHours(23);
			Assert.AreEqual(HttpStatus.Unauthorized, With(copy).StatusCode);
			// the other login goes on
			Assert.AreEqual(HttpStatus.OK, With(otherRenewed).StatusCode);
		}

		[Test]
		public void TheLoggedOutTicketsAreBounded()
		{
			var logouts = new LoggedOutTickets();
			var credentials = TestCredentials.Of();
			Func<Ticket> issued = () => credentials.ReadTicket(credentials.IssueTicket(_now, false), _now);
			// one logout a second: each entry ends a second after the one before
			var tickets = Enumerable.Range(0, LoggedOutTickets.MaxEntries).Select(i => issued()).ToList();
			for (int i = 0; i < tickets.Count; i++)
			{
				logouts.Add(tickets[i], _now.AddSeconds(i));
			}
			Assert.AreEqual(LoggedOutTickets.MaxEntries, logouts.Count);

			// full, none expired: the soonest to end goes
			logouts.Add(issued(), _now.AddSeconds(LoggedOutTickets.MaxEntries));
			Assert.AreEqual(LoggedOutTickets.MaxEntries, logouts.Count);
			Assert.IsFalse(logouts.Contains(tickets[0]));
			Assert.IsTrue(logouts.Contains(tickets[1]));

			// full, some ended (7 days after their logout): they all go first
			var last = issued();
			logouts.Add(last, _now.AddDays(7).AddSeconds(10));
			Assert.AreEqual(LoggedOutTickets.MaxEntries - 9, logouts.Count);
			Assert.IsFalse(logouts.Contains(tickets[10]));
			Assert.IsTrue(logouts.Contains(tickets[11]));
			Assert.IsTrue(logouts.Contains(last));
		}

		[Test]
		public void ATicketOfOldCredentialsIsNone()
		{
			string cookie;
			string ticket = LoginTicket(true, out cookie);
			Assert.AreEqual(HttpStatus.NoContent, Send(Current("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"an own one\"}")).StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, With(ticket).StatusCode);
		}

		[Test]
		public void TheKeyFileKeepsTheLoginsOverARestart()
		{
			// the rights of a file are Unix's
			if (OperatingSystem.IsWindows())
			{
				Assert.Ignore("Unix file modes only");
				return;
			}
			string folder = Path.Combine(Path.GetTempPath(), "xg-sessionkey-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			try
			{
				string problem;
				byte[] key = SessionKeyFile.Load(folder, out problem);
				Assert.IsNull(problem);
				Assert.AreEqual(32, key.Length);
				string file = Path.Combine(folder, "xg.sessionkey");
				CollectionAssert.AreEqual(key, File.ReadAllBytes(file));
				Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));

				var settings = new XG.Config.Properties.Settings();
				WebCredentials.Create("xdccgetarr", "an own one", TestCredentials.Key("")).WriteTo(settings, true);
				string ticket = WebCredentials.FromSettings(settings, null, key, out problem).IssueTicket(_now, true);

				// the next start reads the same key: the ticket still logs in
				byte[] again = SessionKeyFile.Load(folder, out problem);
				Assert.IsNull(problem);
				CollectionAssert.AreEqual(key, again);
				Assert.IsNotNull(WebCredentials.FromSettings(settings, null, again, out problem).ReadTicket(ticket, _now));

				// deleted (or broken): a new key, and everybody logs in again
				File.WriteAllBytes(file, new byte[5]);
				byte[] renewed = SessionKeyFile.Load(folder, out problem);
				StringAssert.Contains("is not 32 bytes", problem);
				CollectionAssert.AreNotEqual(key, renewed);
				Assert.IsNull(WebCredentials.FromSettings(settings, null, renewed, out problem).ReadTicket(ticket, _now));
				Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));

				// copied in with other rights: XG's user's alone again
				File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
				CollectionAssert.AreEqual(renewed, SessionKeyFile.Load(folder, out problem));
				Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
			}
			finally
			{
				Directory.Delete(folder, true);
			}
		}

		[Test]
		public void AKeyThatCanNotBeWrittenLastsUntilXgStops()
		{
			string folder = Path.Combine(Path.GetTempPath(), "xg-sessionkey-missing-" + Guid.NewGuid().ToString("N"));
			string problem;
			byte[] key = SessionKeyFile.Load(folder, out problem);
			Assert.AreEqual(32, key.Length);
			StringAssert.StartsWith("can not write " + Path.Combine(folder, "xg.sessionkey"), problem);
			StringAssert.EndsWith("the logins last until XG stops", problem);
			Assert.IsFalse(Directory.Exists(folder));
		}

		[Test]
		public void AKeyWhoseRightsCanNotBeNarrowedIsUsedWithAWarning()
		{
			if (OperatingSystem.IsWindows())
			{
				Assert.Ignore("Unix file modes only");
				return;
			}
			string folder = Path.Combine(Path.GetTempPath(), "xg-sessionkey-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			try
			{
				string problem;
				byte[] key = SessionKeyFile.Load(folder, out problem);
				string file = Path.Combine(folder, "xg.sessionkey");
				File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
				// the key read, not a new one: that would log everybody out
				byte[] again = SessionKeyFile.Load(folder, out problem, (aPath, aMode) => throw new UnauthorizedAccessException("not the owner"));
				CollectionAssert.AreEqual(key, again);
				Assert.AreEqual("can not make " + file + " readable by XG's user only (not the owner): others on the host may read the key of the logins", problem);
				CollectionAssert.AreEqual(key, File.ReadAllBytes(file));
			}
			finally
			{
				Directory.Delete(folder, true);
			}
		}
	}
}
