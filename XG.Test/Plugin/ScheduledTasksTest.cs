//
//  ScheduledTasksTest.cs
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
using System.Linq;
using System.Threading;
using NUnit.Framework;
using XG.Plugin;

namespace XG.Test.Plugin
{
	/// <summary>
	/// System → Tasks: the scheduler's listed jobs, their times, a run on demand in the background,
	/// no second run while one is going, and the queue of the runs.
	/// </summary>
	[TestFixture]
	public class ScheduledTasksTest
	{
		public class Gate
		{
			public readonly ManualResetEventSlim Open = new ManualResetEventSlim(true);
			public readonly ManualResetEventSlim Entered = new ManualResetEventSlim(false);
			int _runs;
			int _onDemand;
			public int Runs { get { return Volatile.Read(ref _runs); } }
			public int OnDemand { get { return Volatile.Read(ref _onDemand); } }

			public void Pass(bool aOnDemand)
			{
				Interlocked.Increment(ref _runs);
				if (aOnDemand)
				{
					Interlocked.Increment(ref _onDemand);
				}
				Entered.Set();
				if (!Open.Wait(5000))
				{
					throw new TimeoutException("the gate stayed shut");
				}
			}
		}

		public class GateJob : IJob
		{
			public Gate Gate { get; set; }
			public void Execute() { Gate.Pass(false); }
		}

		public class FailingJob : IJob
		{
			public void Execute() { throw new InvalidOperationException("a task that fails on purpose"); }
		}

		// a check that finds nothing due on schedule, and works on demand, as BackupJob
		public class CheckJob : ITaskJob
		{
			public Gate Gate { get; set; }
			public bool Executed { get; private set; }
			public void Execute() { Gate.Pass(false); Executed = false; }
			public void ExecuteOnDemand() { Gate.Pass(true); Executed = true; }
		}

		static readonly TimeSpan Hour = TimeSpan.FromHours(1);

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

		static Scheduler Started(Gate aGate, TimeSpan aFirstRun, TimeSpan aInterval, bool aOnDemand = true)
		{
			var scheduler = new Scheduler();
			Assert.IsTrue(scheduler.Add(typeof(GateJob), "job", "test", aFirstRun, aInterval, new JobItem("Gate", aGate)));
			scheduler.ListAsTask("job", "test", "TestTask", "Test Task", aOnDemand);
			scheduler.Start();
			return scheduler;
		}

		[Test]
		public void OnlyTheListedJobsAreTasks()
		{
			var scheduler = new Scheduler();
			var gate = new Gate();
			DateTime before = DateTime.UtcNow;
			scheduler.Add(typeof(GateJob), "b", "test", Hour, TimeSpan.FromMinutes(20), new JobItem("Gate", gate));
			scheduler.Add(typeof(GateJob), "a", "test", Hour, TimeSpan.FromMinutes(5), new JobItem("Gate", gate));
			scheduler.Add(typeof(GateJob), "unlisted", "test", Hour, Hour, new JobItem("Gate", gate));
			scheduler.Add(typeof(GateJob), "once", "test", Hour, null, new JobItem("Gate", gate));
			scheduler.ListAsTask("b", "test", "Bravo", "Bravo Task", true);
			scheduler.ListAsTask("a", "test", "Alpha", "Alpha Task", false);
			scheduler.ListAsTask("once", "test", "Once", "Once Task", true);
			// listed, never added: not shown
			scheduler.ListAsTask("missing", "test", "Missing", "Missing Task", true);

			var tasks = scheduler.Tasks();
			// by name, as Sonarr's
			CollectionAssert.AreEqual(new[] { "Alpha Task", "Bravo Task" }, tasks.Select(t => t.Name).ToArray());
			var alpha = tasks[0];
			Assert.AreEqual("Alpha", alpha.TaskName);
			Assert.AreEqual(TimeSpan.FromMinutes(5), alpha.Interval);
			Assert.IsFalse(alpha.OnDemand);
			Assert.IsTrue(tasks[1].OnDemand);
			Assert.IsNull(alpha.LastStartUtc);
			Assert.IsNull(alpha.LastEndUtc);
			Assert.IsNull(alpha.LastDuration);
			Assert.That(alpha.NextRunUtc, Is.InRange(before + Hour, DateTime.UtcNow + Hour));
			Assert.AreNotEqual(tasks[0].Id, tasks[1].Id);
			Assert.AreEqual("Bravo", scheduler.Task(tasks[1].Id).TaskName);
			Assert.IsNull(scheduler.Task(999));

			// removed: gone from the list; added again: back with its id
			int id = tasks[1].Id;
			scheduler.Remove("b", "test");
			Assert.AreEqual(1, scheduler.Tasks().Count);
			scheduler.Add(typeof(GateJob), "b", "test", Hour, TimeSpan.FromMinutes(20), new JobItem("Gate", gate));
			Assert.AreEqual(id, scheduler.Tasks().Single(t => t.TaskName == "Bravo").Id);
			scheduler.Shutdown();
			CollectionAssert.IsEmpty(scheduler.Tasks());
		}

		[Test]
		public void AScheduledRunRecordsItsStartEndAndNextRun()
		{
			var gate = new Gate();
			gate.Open.Reset();
			var interval = TimeSpan.FromSeconds(2);
			var scheduler = Started(gate, TimeSpan.Zero, interval);
			try
			{
				Assert.IsTrue(gate.Entered.Wait(5000));
				Assert.IsTrue(WaitFor(() => scheduler.Tasks()[0].Running));
				// as Sonarr's: the last times are those of the last run that ended
				Assert.IsNull(scheduler.Tasks()[0].LastStartUtc);
				Thread.Sleep(50);
				DateTime released = DateTime.UtcNow;
				gate.Open.Set();

				Assert.IsTrue(WaitFor(() => scheduler.Tasks()[0].LastEndUtc != null));
				var task = scheduler.Tasks()[0];
				Assert.That(task.LastEndUtc, Is.GreaterThanOrEqualTo(released));
				Assert.That(task.LastStartUtc, Is.LessThan(released));
				Assert.That(task.LastDuration, Is.GreaterThanOrEqualTo(TimeSpan.FromMilliseconds(40)));
				Assert.That(task.NextRunUtc, Is.GreaterThan(task.LastStartUtc));
				Assert.That(task.NextRunUtc, Is.LessThanOrEqualTo(task.LastStartUtc + interval + TimeSpan.FromMilliseconds(100)));

				// in the queue as a scheduled run? Not more often than every 5 minutes: it would hold nothing else
				CollectionAssert.IsEmpty(scheduler.Commands());
			}
			finally
			{
				gate.Open.Set();
				scheduler.Shutdown();
			}
		}

		[Test]
		public void RunNowRunsInTheBackgroundAndASecondIsRefused()
		{
			var gate = new Gate();
			gate.Open.Reset();
			var scheduler = Started(gate, Hour, Hour);
			try
			{
				TaskCommand first;
				var watch = Stopwatch.StartNew();
				Assert.AreEqual(RunNowResult.Started, scheduler.RunNow("testtask", out first));
				// it answers at once, while the run waits at the gate
				Assert.Less(watch.ElapsedMilliseconds, 1000);
				Assert.AreEqual(CommandTrigger.Manual, first.Trigger);
				Assert.AreEqual("TestTask", first.TaskName);
				Assert.AreEqual("Test Task", first.Name);
				Assert.Greater(first.Id, 0);
				Assert.IsTrue(gate.Entered.Wait(5000));
				Assert.IsTrue(WaitFor(() => scheduler.Command(first.Id).Status == CommandStatus.Started));
				Assert.IsTrue(scheduler.Tasks()[0].Running);

				// a second while it runs: no second run, the answer is the run going
				TaskCommand second;
				Assert.AreEqual(RunNowResult.AlreadyRunning, scheduler.RunNow("TestTask", out second));
				Assert.AreEqual(first.Id, second.Id);
				Assert.AreEqual(1, scheduler.Commands().Count);

				gate.Open.Set();
				Assert.IsTrue(WaitFor(() => scheduler.Command(first.Id).Status == CommandStatus.Completed));
				Assert.AreEqual(1, gate.Runs);
				var done = scheduler.Command(first.Id);
				Assert.AreEqual("Completed", done.Message);
				Assert.IsNotNull(done.StartedUtc);
				Assert.IsNotNull(done.EndedUtc);
				Assert.That(done.Duration, Is.GreaterThanOrEqualTo(TimeSpan.Zero));
				var task = scheduler.Tasks()[0];
				Assert.IsFalse(task.Running);
				Assert.AreEqual(done.StartedUtc, task.LastStartUtc);
				Assert.AreEqual(done.EndedUtc, task.LastEndUtc);
				// as Sonarr's: the next run an interval after this one
				Assert.That(task.NextRunUtc, Is.InRange(done.EndedUtc.Value + Hour - TimeSpan.FromSeconds(1), DateTime.UtcNow + Hour));

				// once it ended it runs again
				Assert.AreEqual(RunNowResult.Started, scheduler.RunNow("TestTask", out second));
				Assert.AreNotEqual(first.Id, second.Id);
				Assert.IsTrue(WaitFor(() => gate.Runs == 2 && scheduler.Command(second.Id).Status == CommandStatus.Completed));
				// the queue: newest first
				CollectionAssert.AreEqual(new[] { second.Id, first.Id }, scheduler.Commands().Select(c => c.Id).ToArray());
			}
			finally
			{
				gate.Open.Set();
				scheduler.Shutdown();
			}
		}

		[Test]
		public void AScheduledRunWhileOneOnDemandRunsIsSkipped()
		{
			var gate = new Gate();
			gate.Open.Reset();
			var scheduler = Started(gate, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(50));
			try
			{
				TaskCommand command;
				Assert.AreEqual(RunNowResult.Started, scheduler.RunNow("TestTask", out command));
				Assert.IsTrue(gate.Entered.Wait(5000));
				// its first scheduled runs come while the one on demand runs
				Thread.Sleep(500);
				Assert.AreEqual(1, gate.Runs);
			}
			finally
			{
				gate.Open.Set();
				scheduler.Shutdown();
			}
		}

		[Test]
		public void WhatMayNotRunNowIsRefused()
		{
			var gate = new Gate();
			var scheduler = Started(gate, Hour, Hour, false);
			TaskCommand command;
			Assert.AreEqual(RunNowResult.NotOnDemand, scheduler.RunNow("TestTask", out command));
			Assert.IsNull(command);
			Assert.AreEqual(RunNowResult.Unknown, scheduler.RunNow("NoSuchTask", out command));
			CollectionAssert.IsEmpty(scheduler.Commands());
			Thread.Sleep(50);
			Assert.AreEqual(0, gate.Runs);
			scheduler.Shutdown();
			Assert.AreEqual(RunNowResult.Unknown, scheduler.RunNow("TestTask", out command));

			// before Start nothing runs
			var early = new Scheduler();
			early.Add(typeof(GateJob), "job", "test", Hour, Hour, new JobItem("Gate", gate));
			early.ListAsTask("job", "test", "TestTask", "Test Task", true);
			Assert.AreEqual(RunNowResult.Unavailable, early.RunNow("TestTask", out command));
			early.Shutdown();
		}

		[Test]
		public void AFailedRunIsFailedInTheQueue()
		{
			var scheduler = new Scheduler();
			scheduler.Add(typeof(FailingJob), "job", "test", Hour, Hour);
			scheduler.ListAsTask("job", "test", "TestTask", "Test Task", true);
			scheduler.Start();
			TaskCommand command;
			Assert.AreEqual(RunNowResult.Started, scheduler.RunNow("TestTask", out command));
			Assert.IsTrue(WaitFor(() => scheduler.Command(command.Id).Status == CommandStatus.Failed));
			Assert.AreEqual("a task that fails on purpose", scheduler.Command(command.Id).Message);
			Assert.IsNotNull(scheduler.Tasks()[0].LastEndUtc);
			scheduler.Shutdown();
		}

		[Test]
		public void TheQueueKeepsTheLastRuns()
		{
			var gate = new Gate();
			var scheduler = Started(gate, Hour, Hour);
			try
			{
				TaskCommand command = null;
				for (int i = 0; i < Scheduler.CommandsKept + 5; i++)
				{
					Assert.IsTrue(WaitFor(() => scheduler.RunNow("TestTask", out command) == RunNowResult.Started));
					var id = command.Id;
					Assert.IsTrue(WaitFor(() => scheduler.Command(id).Status == CommandStatus.Completed));
				}
				var commands = scheduler.Commands();
				Assert.AreEqual(Scheduler.CommandsKept, commands.Count);
				Assert.AreEqual(command.Id, commands[0].Id);
				Assert.IsNull(scheduler.Command(1));
			}
			finally
			{
				scheduler.Shutdown();
			}
		}

		[Test]
		public void OnlyTheScheduledRunsEveryFiveMinutesOrLessOftenAreQueued()
		{
			var often = new Gate();
			var seldom = new Gate();
			var scheduler = new Scheduler();
			// both run at once, then after their interval
			scheduler.Add(typeof(GateJob), "often", "test", TimeSpan.Zero, TimeSpan.FromMinutes(4), new JobItem("Gate", often));
			scheduler.ListAsTask("often", "test", "Often", "Often", true);
			scheduler.Add(typeof(GateJob), "seldom", "test", TimeSpan.Zero, Scheduler.QueuedShortest, new JobItem("Gate", seldom));
			scheduler.ListAsTask("seldom", "test", "Seldom", "Seldom", true);
			scheduler.Start();
			try
			{
				Assert.IsTrue(WaitFor(() => scheduler.Tasks().All(t => t.LastEndUtc != null)));
				var queued = scheduler.Commands();
				CollectionAssert.AreEqual(new[] { "Seldom" }, queued.Select(c => c.TaskName).ToArray());
				Assert.AreEqual(CommandTrigger.Scheduled, queued[0].Trigger);

				// on demand it is queued however often it runs
				TaskCommand command;
				Assert.AreEqual(RunNowResult.Started, scheduler.RunNow("Often", out command));
				Assert.IsTrue(WaitFor(() => scheduler.Command(command.Id).Status == CommandStatus.Completed));
				CollectionAssert.AreEqual(new[] { "Often", "Seldom" }, scheduler.Commands().Select(c => c.TaskName).ToArray());
			}
			finally
			{
				scheduler.Shutdown();
			}
		}

		[Test]
		public void ACheckThatFoundNothingPushesNoRunOutOfTheQueue()
		{
			var gate = new Gate();
			var scheduler = Started(gate, Hour, Hour);
			try
			{
				TaskCommand command = null;
				for (int i = 0; i < Scheduler.CommandsKept; i++)
				{
					Assert.IsTrue(WaitFor(() => scheduler.RunNow("TestTask", out command) == RunNowResult.Started));
					var id = command.Id;
					Assert.IsTrue(WaitFor(() => scheduler.Command(id).Status == CommandStatus.Completed));
				}
				int oldest = scheduler.Commands().Last().Id;
				Assert.AreEqual(Scheduler.CommandsKept, scheduler.Commands().Count);

				// the queue is full: an hourly check that finds nothing due leaves it as it was
				var check = new Gate();
				scheduler.Add(typeof(CheckJob), "check", "test", TimeSpan.Zero, Hour, new JobItem("Gate", check));
				scheduler.ListAsTask("check", "test", "Check", "Check", true);
				Assert.IsTrue(WaitFor(() => check.Runs == 1));
				Assert.IsTrue(WaitFor(() => !scheduler.Tasks().Single(t => t.TaskName == "Check").Running));
				Assert.AreEqual(Scheduler.CommandsKept, scheduler.Commands().Count);
				Assert.AreEqual(oldest, scheduler.Commands().Last().Id);
				Assert.IsFalse(scheduler.Commands().Any(c => c.TaskName == "Check"));
			}
			finally
			{
				scheduler.Shutdown();
			}
		}

		[Test]
		public void AScheduledRunTheQueueDoesNotHoldIsAnsweredWithItsId()
		{
			var gate = new Gate();
			gate.Open.Reset();
			// every minute: its scheduled runs are not queued
			var scheduler = Started(gate, TimeSpan.Zero, TimeSpan.FromMinutes(1));
			try
			{
				Assert.IsTrue(gate.Entered.Wait(5000));
				Assert.IsTrue(WaitFor(() => scheduler.Tasks()[0].Running));
				CollectionAssert.IsEmpty(scheduler.Commands());

				TaskCommand going;
				Assert.AreEqual(RunNowResult.AlreadyRunning, scheduler.RunNow("TestTask", out going));
				Assert.Greater(going.Id, 0);
				Assert.AreEqual(CommandTrigger.Scheduled, going.Trigger);
				Assert.AreEqual(CommandStatus.Started, scheduler.Command(going.Id).Status);
				// asked for, it is in the queue now, where the page finds it
				CollectionAssert.AreEqual(new[] { going.Id }, scheduler.Commands().Select(c => c.Id).ToArray());

				gate.Open.Set();
				Assert.IsTrue(WaitFor(() => scheduler.Command(going.Id).Status == CommandStatus.Completed));
				Assert.AreEqual(1, gate.Runs);
			}
			finally
			{
				gate.Open.Set();
				scheduler.Shutdown();
			}
		}

		[Test]
		public void ACheckThatFoundNothingIsNoRun()
		{
			var gate = new Gate();
			var scheduler = new Scheduler();
			// hourly, as the backup's: a run of it would be in the queue
			scheduler.Add(typeof(CheckJob), "check", "test", TimeSpan.Zero, Hour, new JobItem("Gate", gate));
			scheduler.ListAsTask("check", "test", "Check", "Check", true);
			scheduler.Start();
			try
			{
				Assert.IsTrue(WaitFor(() => gate.Runs == 1));
				Thread.Sleep(50);
				// it checked, on schedule, and found nothing to do
				Assert.IsNull(scheduler.Tasks()[0].LastEndUtc);
				CollectionAssert.IsEmpty(scheduler.Commands());

				TaskCommand command;
				Assert.AreEqual(RunNowResult.Started, scheduler.RunNow("Check", out command));
				Assert.IsTrue(WaitFor(() => scheduler.Command(command.Id).Status == CommandStatus.Completed));
				Assert.AreEqual(1, gate.OnDemand);
				Assert.IsNotNull(scheduler.Tasks()[0].LastEndUtc);
			}
			finally
			{
				scheduler.Shutdown();
			}
		}

		[Test]
		public void AScheduleOfItsOwn()
		{
			var scheduler = new Scheduler();
			var gate = new Gate();
			DateTime start = DateTime.UtcNow;
			scheduler.Add(typeof(GateJob), "backup", "test", Hour, Hour, new JobItem("Gate", gate));
			DateTime due = start + TimeSpan.FromHours(5.5);
			scheduler.ListAsTask("backup", "test", "Backup", "Backup", true, new TaskSchedule
			{
				Interval = () => TimeSpan.FromDays(7),
				DueUtc = () => due
			});
			var task = scheduler.Tasks()[0];
			Assert.AreEqual(TimeSpan.FromDays(7), task.Interval);
			// the first hourly check at or after it: the sixth
			Assert.That(task.NextRunUtc.Value - start, Is.InRange(TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromSeconds(5)));

			// due already: the next check
			due = start - TimeSpan.FromDays(1);
			Assert.That(scheduler.Tasks()[0].NextRunUtc.Value - start, Is.InRange(Hour, Hour + TimeSpan.FromSeconds(5)));
			scheduler.Shutdown();
		}

		[Test]
		public void AScheduleOfItsOwnWithAnEarlierFirstCheck()
		{
			// the backup's: the first check a minute after the start, then every hour
			var scheduler = new Scheduler();
			var gate = new Gate();
			DateTime start = DateTime.UtcNow;
			TimeSpan minute = TimeSpan.FromMinutes(1);
			scheduler.Add(typeof(GateJob), "backup", "test", minute, Hour, new JobItem("Gate", gate));
			DateTime? due = start + TimeSpan.FromHours(5.5);
			scheduler.ListAsTask("backup", "test", "Backup", "Backup", true, new TaskSchedule
			{
				Interval = () => TimeSpan.FromDays(7),
				DueUtc = () => due
			});
			// the check at or after it: a minute after the sixth hour
			TimeSpan sixth = TimeSpan.FromHours(6) + minute;
			Assert.That(scheduler.Tasks()[0].NextRunUtc.Value - start, Is.InRange(sixth, sixth + TimeSpan.FromSeconds(5)));

			// none yet: the first check
			due = null;
			Assert.That(scheduler.Tasks()[0].NextRunUtc.Value - start, Is.InRange(minute, minute + TimeSpan.FromSeconds(5)));
			scheduler.Shutdown();
		}
	}
}
