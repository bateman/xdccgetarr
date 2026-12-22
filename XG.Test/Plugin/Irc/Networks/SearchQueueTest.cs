//
//  SearchQueueTest.cs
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
using NUnit.Framework;
using XG.Plugin.Irc.Networks;

namespace XG.Test.Plugin.Irc.Networks
{
	[TestFixture]
	public class SearchQueueTest
	{
		DateTime _now;

		[SetUp]
		public void SetUp()
		{
			_now = new DateTime(2026, 12, 19, 12, 0, 0);
		}

		SearchQueue Queue(SearchDefinition aSettings)
		{
			return new SearchQueue(aSettings, () => _now, new Random(1));
		}

		static SearchDefinition Settings()
		{
			return new SearchDefinition { MinIntervalSeconds = 60, JitterSeconds = 0, MaxPerDay = 3, QueueLimit = 2, CacheHours = 6 };
		}

		SearchRequest Request(SearchQueue aQueue, string aGroup, string aQuery)
		{
			string reason;
			return aQueue.Request(aGroup, aQuery, out reason);
		}

		/// <summary>
		/// Lets the request go out and answers it.
		/// </summary>
		void Answer(SearchQueue aQueue, SearchRequest aRequest)
		{
			Assert.AreSame(aRequest, aQueue.Next());
			aQueue.Sent();
			aQueue.Finish(aRequest, true);
		}

		[Test]
		public void SameQueryIsAskedOnceTest()
		{
			var queue = Queue(Settings());
			var first = Request(queue, "serie", "mobland");
			Assert.IsNotNull(first);
			// every season and episode search of Sonarr waits for the same answer
			Assert.AreSame(first, Request(queue, "serie", "MobLand"));
			Assert.AreEqual(1, queue.Waiting);

			Assert.AreSame(first, queue.Next());
			Assert.AreSame(first, Request(queue, "serie", "mobland"));

			var otherGroup = Request(queue, "film", "mobland");
			Assert.IsNotNull(otherGroup);
			Assert.AreNotSame(first, otherGroup);
		}

		[Test]
		public void OneAtATimeAndIntervalTest()
		{
			var queue = Queue(Settings());
			var first = Request(queue, "serie", "mobland");
			var second = Request(queue, "serie", "lioness");

			Assert.AreSame(first, queue.Next());
			queue.Sent();
			Assert.IsNull(queue.Next(), "one request at a time");

			queue.Finish(first, true);
			Assert.IsTrue(first.IsDone);
			Assert.IsFalse(second.IsDone);
			Assert.IsNull(queue.Next(), "the interval did not pass");

			_now = _now.AddSeconds(59);
			Assert.IsNull(queue.Next());
			_now = _now.AddSeconds(1);
			Assert.AreSame(second, queue.Next());
		}

		[Test]
		public void JitterTest()
		{
			var settings = Settings();
			settings.JitterSeconds = 30;
			var queue = Queue(settings);
			Answer(queue, Request(queue, "serie", "mobland"));
			var second = Request(queue, "serie", "lioness");

			_now = _now.AddSeconds(59);
			Assert.IsNull(queue.Next());
			_now = _now.AddSeconds(31);
			Assert.AreSame(second, queue.Next());
		}

		[Test]
		public void AnsweredQueryIsCachedTest()
		{
			var queue = Queue(Settings());
			Answer(queue, Request(queue, "serie", "mobland"));

			string reason;
			Assert.IsNull(queue.Request("serie", "mobland", out reason));
			StringAssert.Contains("asked at", reason);

			_now = _now.AddHours(6).AddSeconds(1);
			Assert.IsNotNull(Request(queue, "serie", "mobland"));
		}

		[Test]
		public void UnansweredQueryIsNotCachedTest()
		{
			var queue = Queue(Settings());
			var request = Request(queue, "serie", "mobland");
			Assert.AreSame(request, queue.Next());
			// no bot of the group was online
			queue.Finish(request, false);
			Assert.IsTrue(request.IsDone);

			var again = Request(queue, "serie", "mobland");
			Assert.IsNotNull(again);
			Assert.AreNotSame(request, again);
			Assert.AreSame(again, queue.Next(), "nothing was sent, so there is no interval to wait");
		}

		[Test]
		public void QueueLimitTest()
		{
			var queue = Queue(Settings());
			Assert.IsNotNull(Request(queue, "serie", "one"));
			Assert.IsNotNull(Request(queue, "serie", "two"));

			string reason;
			Assert.IsNull(queue.Request("serie", "three", out reason));
			StringAssert.Contains("already waiting", reason);
			Assert.AreEqual(2, queue.Waiting);
		}

		[Test]
		public void DailyLimitTest()
		{
			var settings = Settings();
			settings.QueueLimit = 5;
			var queue = Queue(settings);
			for (int i = 0; i < 3; i++)
			{
				Answer(queue, Request(queue, "serie", "title " + i));
				_now = _now.AddMinutes(1);
			}

			string reason;
			Assert.IsNull(queue.Request("serie", "title 3", out reason));
			StringAssert.Contains("24 hours", reason);

			// a day after the first message there is room for one more
			_now = new DateTime(2026, 12, 20, 12, 0, 0);
			Assert.IsNotNull(Request(queue, "serie", "title 3"));
		}

		[Test]
		public void WaitingRequestsEndAtTheDailyLimitTest()
		{
			var settings = Settings();
			settings.MaxPerDay = 1;
			var queue = Queue(settings);
			var first = Request(queue, "serie", "one");
			var second = Request(queue, "serie", "two");
			Answer(queue, first);

			_now = _now.AddMinutes(1);
			Assert.IsNull(queue.Next());
			Assert.IsTrue(second.IsDone, "nobody must wait for a search that is not sent today");
			Assert.AreEqual(0, queue.Waiting);
		}

		[Test]
		public void GrabsUseAThirdOfTheDayTest()
		{
			// grabs of showcase items, whose names anyone can post, must leave the rest to the user's searches
			var settings = Settings();
			settings.MaxPerDay = 6;
			settings.QueueLimit = 5;
			var queue = Queue(settings);
			string reason;
			Func<string, SearchRequest> grab = query => queue.Request("serie", query, out reason, true);

			// the user's own do not count
			for (int a = 0; a < 2; a++)
			{
				Answer(queue, Request(queue, "serie", "own" + a));
				_now = _now.AddMinutes(1);
			}
			var first = grab("one");
			var second = grab("two");
			var third = grab("three");
			var fourth = grab("four");
			// a search for the same waits for it: then it is the user's, and goes first
			Assert.AreSame(fourth, Request(queue, "serie", "four"));
			Answer(queue, fourth);
			_now = _now.AddMinutes(1);
			Answer(queue, first);
			_now = _now.AddMinutes(1);
			Answer(queue, second);
			_now = _now.AddMinutes(1);
			Assert.IsNull(queue.Next());
			Assert.IsTrue(third.IsDone, "nobody must wait for a search that is not sent today");
			Assert.IsFalse(third.Answered);
			Assert.IsNull(queue.Request("serie", "five", out reason, true));
			StringAssert.Contains("the limit of 2 searches", reason);

			_now = _now.AddMinutes(1);
			Answer(queue, Request(queue, "serie", "own2"));
			Assert.IsNull(Request(queue, "serie", "own3"), "six in all");
			_now = _now.AddDays(1);
			Assert.IsNotNull(grab("five"));
		}

		[Test]
		public void SearchesGoBeforeGrabsTest()
		{
			var settings = Settings();
			settings.MaxPerDay = 100;
			settings.QueueLimit = 2;
			var queue = Queue(settings);
			string reason;
			var grab = queue.Request("serie", "grab", out reason, true);
			Assert.IsNotNull(queue.Request("serie", "grab2", out reason, true));
			Assert.IsNull(queue.Request("serie", "grab3", out reason, true), "the queue is full for grabs");
			var one = Request(queue, "serie", "one");
			var two = Request(queue, "serie", "two");
			Assert.IsNotNull(two, "grabs take no place of a search");
			Assert.IsNull(Request(queue, "serie", "three"), "two searches wait");
			foreach (var next in new[] { one, two, grab })
			{
				Answer(queue, next);
				_now = _now.AddMinutes(2);
			}

			// a bot that does not answer a grab does not put it before a search either
			Assert.AreEqual("grab2", queue.Next().Query);
			queue.Sent();
			var three = Request(queue, "serie", "three");
			queue.Retry(queue.Running);
			_now = _now.AddMinutes(2);
			Answer(queue, three);
			_now = _now.AddMinutes(2);
			Assert.AreEqual("grab2", queue.Next().Query);
		}

		[Test]
		public void RetryTest()
		{
			var queue = Queue(Settings());
			var first = Request(queue, "serie", "one");
			var second = Request(queue, "serie", "two");
			Assert.AreSame(first, queue.Next());
			queue.Sent();

			// the bot did not answer: the same request goes first, for another bot
			queue.Retry(first);
			Assert.IsNull(queue.Running);
			Assert.AreEqual(2, queue.Waiting);
			_now = _now.AddSeconds(60);
			Assert.AreSame(first, queue.Next());
			Assert.IsFalse(second.IsDone);
		}

		[Test]
		public void ClearTest()
		{
			var queue = Queue(Settings());
			var first = Request(queue, "serie", "one");
			var second = Request(queue, "serie", "two");
			queue.Next();

			queue.Clear();
			Assert.IsTrue(first.IsDone);
			Assert.IsTrue(second.IsDone);
			Assert.IsNull(queue.Running);
			Assert.AreEqual(0, queue.Waiting);
		}
	}
}
