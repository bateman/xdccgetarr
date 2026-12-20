//
//  SchedulerTest.cs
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
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using XG.Plugin;

namespace XG.Test.Plugin
{
	/// <summary>
	/// What XG relied on when the scheduler was Quartz: jobs by name and group, one-time jobs that
	/// can be added again once they ran, nothing before Start or after Shutdown, a failing run that
	/// does not stop the next.
	/// </summary>
	[TestFixture]
	public class SchedulerTest
	{
		public class Counter
		{
			int _runs;
			public int Runs { get { return Thread.VolatileRead(ref _runs); } }
			public void Hit() { Interlocked.Increment(ref _runs); }
		}

		public class CountingJob : IJob
		{
			public Counter Counter { get; set; }
			public void Execute() { Counter.Hit(); }
		}

		public class FailingJob : IJob
		{
			public Counter Counter { get; set; }
			public void Execute()
			{
				Counter.Hit();
				throw new InvalidOperationException("a job that fails on purpose");
			}
		}

		// adds itself again from its first run, as a reconnect that fails at once does
		public class AgainJob : IJob
		{
			public Counter Counter { get; set; }
			public Scheduler Scheduler { get; set; }
			public void Execute()
			{
				Counter.Hit();
				if (Counter.Runs == 1)
				{
					Scheduler.Add(typeof(AgainJob), "again", "test", TimeSpan.Zero, null,
						new JobItem("Counter", Counter), new JobItem("Scheduler", Scheduler));
				}
			}
		}

		class Worker : AWorker {}

		static readonly TimeSpan Short = TimeSpan.FromMilliseconds(30);

		static bool WaitFor(Func<bool> aCondition)
		{
			var watch = Stopwatch.StartNew();
			while (watch.ElapsedMilliseconds < 5000)
			{
				if (aCondition())
				{
					return true;
				}
				Thread.Sleep(10);
			}
			return aCondition();
		}

		[Test]
		public void RepeatingJobRunsUntilRemoved()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			scheduler.Start();
			Assert.IsTrue(scheduler.Add(typeof(CountingJob), "repeat", "test", TimeSpan.Zero, Short, new JobItem("Counter", counter)));

			Assert.IsTrue(WaitFor(() => counter.Runs >= 3));
			scheduler.Remove("repeat", "test");
			// runs already going when the job was removed may still finish
			Thread.Sleep(100);
			int runs = counter.Runs;
			Thread.Sleep(200);

			Assert.AreEqual(runs, counter.Runs);
			Assert.IsFalse(scheduler.Contains("repeat", "test"));
			scheduler.Shutdown();
		}

		[Test]
		public void NothingRunsBeforeStart()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			scheduler.Add(typeof(CountingJob), "early", "test", TimeSpan.Zero, Short, new JobItem("Counter", counter));
			Thread.Sleep(200);
			Assert.AreEqual(0, counter.Runs);

			scheduler.Start();
			Assert.IsTrue(WaitFor(() => counter.Runs >= 1));
			scheduler.Shutdown();
		}

		[Test]
		public void AJobThatExistsIsRefused()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			Assert.IsTrue(scheduler.Add(typeof(CountingJob), "same", "test", TimeSpan.FromHours(1), null, new JobItem("Counter", counter)));
			Assert.IsFalse(scheduler.Add(typeof(CountingJob), "same", "test", TimeSpan.FromHours(1), null, new JobItem("Counter", counter)));
			Assert.IsTrue(scheduler.Add(typeof(CountingJob), "same", "other", TimeSpan.FromHours(1), null, new JobItem("Counter", counter)));
			scheduler.Shutdown();
		}

		[Test]
		public void AOneTimeJobRunsOnceAndCanBeAddedAgain()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			scheduler.Start();
			scheduler.Add(typeof(CountingJob), "once", "test", Short, null, new JobItem("Counter", counter));

			Assert.IsTrue(WaitFor(() => counter.Runs == 1));
			Thread.Sleep(200);
			Assert.AreEqual(1, counter.Runs);
			Assert.IsFalse(scheduler.Contains("once", "test"));
			Assert.IsTrue(scheduler.Add(typeof(CountingJob), "once", "test", Short, null, new JobItem("Counter", counter)));
			Assert.IsTrue(WaitFor(() => counter.Runs == 2));
			scheduler.Shutdown();
		}

		[Test]
		public void AOneTimeJobCanAddItselfAgainWhileRunning()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			scheduler.Start();
			scheduler.Add(typeof(AgainJob), "again", "test", TimeSpan.Zero, null,
				new JobItem("Counter", counter), new JobItem("Scheduler", scheduler));

			Assert.IsTrue(WaitFor(() => counter.Runs == 2));
			scheduler.Shutdown();
		}

		[Test]
		public void AFailingRunDoesNotStopTheNext()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			scheduler.Start();
			scheduler.Add(typeof(FailingJob), "fail", "test", TimeSpan.Zero, Short, new JobItem("Counter", counter));

			Assert.IsTrue(WaitFor(() => counter.Runs >= 3));
			scheduler.Shutdown();
		}

		[Test]
		public void ShutdownStopsEverythingAndRefusesNewJobs()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			scheduler.Start();
			scheduler.Add(typeof(CountingJob), "repeat", "test", TimeSpan.Zero, Short, new JobItem("Counter", counter));
			Assert.IsTrue(WaitFor(() => counter.Runs >= 1));

			scheduler.Shutdown();
			Thread.Sleep(100);
			int runs = counter.Runs;
			Thread.Sleep(200);

			Assert.AreEqual(runs, counter.Runs);
			Assert.IsTrue(scheduler.IsShutdown);
			Assert.IsFalse(scheduler.Add(typeof(CountingJob), "late", "test", TimeSpan.Zero, null, new JobItem("Counter", counter)));
		}

		[Test]
		public void OnlyJobsCanBeAdded()
		{
			var scheduler = new Scheduler();
			Assert.Throws<ArgumentException>(() => scheduler.Add(typeof(string), "text", "test", TimeSpan.Zero, null));
		}

		[Test]
		public void AStoppedWorkerRemovesItsJobs()
		{
			var scheduler = new Scheduler();
			var counter = new Counter();
			var worker = new Worker { Scheduler = scheduler };
			worker.AddRepeatingJob(typeof(CountingJob), "watch", "worker", 3600, new JobItem("Counter", counter));
			worker.AddFutureJob(typeof(CountingJob), "connect", "worker", 3600, new JobItem("Counter", counter));
			Assert.IsTrue(scheduler.Contains("watch", "worker"));
			Assert.IsTrue(scheduler.Contains("connect", "worker"));

			worker.Stop();

			Assert.IsFalse(scheduler.Contains("watch", "worker"));
			Assert.IsFalse(scheduler.Contains("connect", "worker"));
		}
	}
}
