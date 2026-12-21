//
//  HashGateTest.cs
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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XG.Plugin.Webserver.Security;

namespace XG.Test.Plugin.Webserver.Security
{
	[TestFixture]
	public class HashGateTest
	{
		[Test]
		public void AtMostTwoHashesRunAtOnce()
		{
			var gate = new HashGate(2, TimeSpan.FromSeconds(30));
			int running = 0, most = 0;
			var release = new ManualResetEventSlim();
			Func<bool> hash = () =>
			{
				int now = Interlocked.Increment(ref running);
				int seen;
				while ((seen = most) < now && Interlocked.CompareExchange(ref most, now, seen) != seen) {}
				release.Wait(TimeSpan.FromSeconds(10));
				Interlocked.Decrement(ref running);
				return true;
			};
			var checks = Enumerable.Range(0, 6).Select(i => Task.Run(() => gate.Run(hash))).ToArray();
			Thread.Sleep(300);
			// two hash, four wait without a thread of their own
			Assert.AreEqual(2, Volatile.Read(ref running));
			release.Set();
			Assert.IsTrue(Task.WaitAll(checks, TimeSpan.FromSeconds(10)));
			Assert.IsTrue(checks.All(c => c.Result));
			Assert.AreEqual(2, most);
		}

		[Test]
		public void NoSlotInTimeIsAFailedCheck()
		{
			var gate = new HashGate(1, TimeSpan.FromMilliseconds(100));
			var release = new ManualResetEventSlim();
			var busy = Task.Run(() => gate.Run(() => release.Wait(TimeSpan.FromSeconds(10))));
			Thread.Sleep(100);
			bool ran = false;
			Assert.IsFalse(gate.Run(() => ran = true).Result);
			Assert.IsFalse(ran, "never queued without bound");
			release.Set();
			Assert.IsTrue(busy.Result);
			Assert.IsTrue(gate.Run(() => true).Result, "the slot is free again");
		}

		[Test]
		public void EveryCheckOfThePasswordGoesThroughTheGate()
		{
			var credentials = TestCredentials.Of("xdccgetarr", "an own one");
			var gate = HashGate.Default;
			var timeout = gate.Timeout;
			var release = new ManualResetEventSlim();
			var held = new CountdownEvent(2);
			// both slots taken, as by a flood of guesses
			var busy = Enumerable.Range(0, 2).Select(i => Task.Run(() => gate.Run(() =>
			{
				held.Signal();
				return release.Wait(TimeSpan.FromSeconds(10));
			}))).ToArray();
			Assert.IsTrue(held.Wait(TimeSpan.FromSeconds(10)), "both slots taken");
			try
			{
				gate.Timeout = TimeSpan.FromMilliseconds(100);
				// the right password fails while no slot is free
				Assert.IsFalse(credentials.VerifyPasswordAsync("an own one").Result);
				Assert.IsFalse(credentials.VerifyAsync("xdccgetarr", "an own one").Result);
				Assert.AreEqual(false, credentials.VerifyBasicAsync("Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("xdccgetarr:an own one"))).Result);
			}
			finally
			{
				release.Set();
				Task.WaitAll(busy, TimeSpan.FromSeconds(10));
				gate.Timeout = timeout;
			}
			Assert.IsTrue(credentials.VerifyPasswordAsync("an own one").Result);
		}
	}
}
