//
//  LockoutTest.cs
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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// Sonarr's lockout: 5 failures of an address, each within 5 minutes of the one before, lock it out
	/// for 5 minutes. XG counts every check of the web password, and refuses them all while locked.
	/// </summary>
	[TestFixture]
	public class LockoutTest : V1RouterFixture
	{
		DateTime _now;

		[SetUp]
		public void SetClock()
		{
			_now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
			State.Clock = () => _now;
		}

		HttpResponseData Login(string aPassword, string aAddress = "192.0.2.1")
		{
			var request = Request("POST", "/api/v1/login", "{\"username\":\"xdccgetarr\",\"password\":\"" + aPassword + "\"}", false);
			request.RemoteAddress = aAddress;
			return Send(request);
		}

		static long? LockoutUntil(HttpResponseData aResponse)
		{
			var body = JObject.Parse(aResponse.BodyText());
			return body["lockoutUntil"] != null ? (long?)body["lockoutUntil"] : null;
		}

		long In5Minutes
		{
			get { return LoginLockout.UnixMilliseconds(_now.AddMinutes(5)); }
		}

		[Test]
		public void TheFifthFailureLocksTheAddressOutAndSaysUntilWhen()
		{
			for (int i = 1; i < 5; i++)
			{
				var wrong = Login("wrong");
				AssertError(wrong, HttpStatus.Unauthorized, "Incorrect Username or Password");
				Assert.IsNull(LockoutUntil(wrong), "failure " + i);
			}
			var fifth = Login("wrong");
			Assert.AreEqual(HttpStatus.Unauthorized, fifth.StatusCode);
			Assert.AreEqual(In5Minutes, LockoutUntil(fifth));
			Assert.AreEqual("Too many failed sign in attempts. Please try again in 5:00.", (string)Body(fifth)["message"]);

			// locked: the right password too, with the time left, rounded up, and the lockout is not extended
			_now = _now.AddSeconds(61.5);
			var right = Login("xgisgreat");
			Assert.AreEqual(HttpStatus.Unauthorized, right.StatusCode);
			CollectionAssert.IsEmpty(right.SetCookies);
			Assert.AreEqual("Too many failed sign in attempts. Please try again in 3:59.", (string)Body(right)["message"]);
			Assert.AreEqual(LoginLockout.UnixMilliseconds(new DateTime(2026, 12, 1, 12, 5, 0, DateTimeKind.Utc)), LockoutUntil(right));
			// every refusal waits, as a wrong login
			Assert.AreEqual(6, Delays.Count);

			// another address is not
			Assert.AreEqual(HttpStatus.NoContent, Login("xgisgreat", "198.51.100.7").StatusCode);

			// it ends 5 minutes after the 5th failure
			_now = new DateTime(2026, 12, 1, 12, 5, 0, DateTimeKind.Utc);
			Assert.AreEqual(HttpStatus.NoContent, Login("xgisgreat").StatusCode);
		}

		[Test]
		public void LockedOutNothingIsHashed()
		{
			for (int i = 0; i < 5; i++)
			{
				Login("wrong");
			}
			var gate = HashGate.Default;
			var timeout = gate.Timeout;
			var release = new ManualResetEventSlim();
			var held = new CountdownEvent(2);
			// both slots taken: a check would wait for one
			var busy = Enumerable.Range(0, 2).Select(i => Task.Run(() => gate.Run("203.0.113." + i, () =>
			{
				held.Signal();
				return release.Wait(TimeSpan.FromSeconds(10));
			}))).ToArray();
			Assert.IsTrue(held.Wait(TimeSpan.FromSeconds(10)));
			try
			{
				gate.Timeout = TimeSpan.FromSeconds(3);
				var watch = Stopwatch.StartNew();
				Assert.IsNotNull(LockoutUntil(Login("xgisgreat")));
				var download = Request("PUT", "/api/v1/config/filehandlers", "{\"fileHandlers\":[],\"password\":\"xgisgreat\"}");
				var refused = Send(download);
				Assert.AreEqual(HttpStatus.Unauthorized, refused.StatusCode);
				Assert.IsNotNull(LockoutUntil(refused));
				Assert.Less(watch.Elapsed, TimeSpan.FromSeconds(2), "refused at once, without waiting for a slot");
			}
			finally
			{
				release.Set();
				Task.WaitAll(busy, TimeSpan.FromSeconds(10));
				gate.Timeout = timeout;
			}
		}

		[Test]
		public void FailuresAddUpWithinFiveMinutesOfTheOneBefore()
		{
			for (int i = 0; i < 4; i++)
			{
				Login("wrong");
				_now = _now.AddMinutes(4);
			}
			Assert.IsNotNull(LockoutUntil(Login("wrong")), "each within 5 minutes of the one before: locked");

			State.Lockout.RecordSuccess("192.0.2.1");
			for (int i = 0; i < 4; i++)
			{
				Login("wrong");
			}
			_now = _now.AddMinutes(5);
			Assert.IsNull(LockoutUntil(Login("wrong")), "5 minutes after the last: the count starts again");
		}

		[Test]
		public void ASuccessClearsTheAddress()
		{
			for (int i = 0; i < 4; i++)
			{
				Login("wrong");
			}
			Assert.AreEqual(HttpStatus.NoContent, Login("xgisgreat").StatusCode);
			for (int i = 0; i < 4; i++)
			{
				Assert.IsNull(LockoutUntil(Login("wrong")));
			}
		}

		[Test]
		public void EveryCheckOfThePasswordCounts()
		{
			// the routes that ask the password again, the current password of a change, a reset token, the login
			var handlers = Send(Request("PUT", "/api/v1/config/filehandlers", "{\"fileHandlers\":[],\"password\":\"wrong\"}"));
			Assert.AreEqual(HttpStatus.Unauthorized, handlers.StatusCode);
			var change = Send(Request("PUT", "/api/v1/password", "{\"currentPassword\":\"wrong\",\"newPassword\":\"an own one\"}"));
			AssertError(change, HttpStatus.BadRequest, PasswordChange.WrongCurrent);
			var reset = Send(Request("POST", "/api/v1/reset-password", "{\"token\":\"wrong\",\"username\":\"xdccgetarr\",\"password\":\"an own one\",\"passwordConfirmation\":\"an own one\"}", false));
			Assert.AreEqual(HttpStatus.Unauthorized, reset.StatusCode);
			// no password is a question for it, not a guess
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("PUT", "/api/v1/config/filehandlers", "{\"fileHandlers\":[]}")).StatusCode);
			Login("wrong");
			var fifth = Send(Request("PUT", "/api/v1/config/filehandlers", "{\"fileHandlers\":[],\"password\":\"wrong\"}"));
			Assert.AreEqual(In5Minutes, LockoutUntil(fifth));
			Assert.AreEqual(true, (bool)Body(fifth)["passwordRequired"]);

			// and each of them is refused while locked, with the right password too
			StringAssert.StartsWith("Too many failed sign in attempts", (string)Body(Send(Request("PUT", "/api/v1/password", "{\"currentPassword\":\"xgisgreat\",\"newPassword\":\"an own one\"}")))["message"]);
			Assert.IsFalse(State.Credentials.VerifyAsync("xdccgetarr", "an own one").Result);
			Assert.IsNotNull(LockoutUntil(Send(Request("PUT", "/api/v1/config/filehandlers", "{\"fileHandlers\":[],\"password\":\"xgisgreat\"}"))));
			Assert.IsNotNull(LockoutUntil(Login("xgisgreat")));
		}

		[Test]
		public void ALoginWithoutTheRequestedWithHeaderIsRefusedAndNotCounted()
		{
			// a form of another site posts to the login: refused before any check, and no failure,
			// so it can not lock the address of the browser out
			for (int i = 0; i < 6; i++)
			{
				var request = Request("POST", "/api/v1/login", "{\"username\":\"xdccgetarr\",\"password\":\"wrong\"}", false, false);
				Assert.AreEqual(HttpStatus.Forbidden, Send(request).StatusCode);
			}
			Assert.IsNull(State.Lockout.LockedUntil("192.0.2.1"));
			Assert.AreEqual(HttpStatus.NoContent, Login("xgisgreat").StatusCode);
		}

		[Test]
		public void ACheckWhileOneOfTheAddressRunsIsNoFailure()
		{
			var gate = HashGate.Default;
			var release = new ManualResetEventSlim();
			var held = new ManualResetEventSlim();
			// a check of the address hashing
			var first = Task.Run(() => gate.Run("192.0.2.1", () =>
			{
				held.Set();
				return release.Wait(TimeSpan.FromSeconds(10));
			}));
			Assert.IsTrue(held.Wait(TimeSpan.FromSeconds(10)));
			try
			{
				// a double submit fails at once, answered as a busy one, and counts for nothing
				for (int i = 0; i < 6; i++)
				{
					var repeated = Login("wrong");
					AssertError(repeated, HttpStatus.Unauthorized, "Incorrect Username or Password");
					Assert.IsNull(LockoutUntil(repeated));
				}
				Assert.IsNull(State.Lockout.LockedUntil("192.0.2.1"));
			}
			finally
			{
				release.Set();
				first.Wait(TimeSpan.FromSeconds(10));
			}
			Assert.AreEqual(HttpStatus.NoContent, Login("xgisgreat").StatusCode);
		}

		[Test]
		public void AMissingFieldIsNoFailure()
		{
			for (int i = 0; i < 6; i++)
			{
				AssertError(Send(Request("POST", "/api/v1/login", "{\"password\":\"wrong\"}", false)), HttpStatus.BadRequest, "username and password are required");
			}
			Assert.AreEqual(HttpStatus.NoContent, Login("xgisgreat").StatusCode);
		}
	}
}
