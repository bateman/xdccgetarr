//
//  TasksApiTest.cs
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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin;
using XG.Plugin.Webserver.Http;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// System → Tasks as Sonarr's API: GET /system/task, the queue at GET /command, and a run now as
	/// POST /command {name}, answered at once; a second while it runs answers the run going.
	/// </summary>
	[TestFixture]
	public class TasksApiTest : V1RouterFixture
	{
		Scheduler _scheduler;
		ScheduledTasksTest.Gate _gate;

		[SetUp]
		public void StartScheduler()
		{
			_gate = new ScheduledTasksTest.Gate();
			_scheduler = new Scheduler();
			_scheduler.Add(typeof(ScheduledTasksTest.GateJob), "watchdog", "Core", TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(20), new JobItem("Gate", _gate));
			_scheduler.ListAsTask("watchdog", "Core", "RemoveOfflineBots", "Remove Offline Bots", true);
			_scheduler.Add(typeof(ScheduledTasksTest.GateJob), "sampler", "Core", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), new JobItem("Gate", _gate));
			_scheduler.ListAsTask("sampler", "Core", "StatsSample", "Stats Sample", false);
			_scheduler.Start();
			State.Scheduler = _scheduler;
		}

		[TearDown]
		public void StopScheduler()
		{
			_gate.Open.Set();
			_scheduler.Shutdown();
		}

		static bool WaitFor(Func<bool> aCondition)
		{
			var watch = Stopwatch.StartNew();
			while (watch.ElapsedMilliseconds < 5000 && !aCondition())
			{
				Thread.Sleep(10);
			}
			return aCondition();
		}

		[Test]
		public void TheTasksInSonarrsShape()
		{
			var response = Send("GET", "/api/v1/system/task");
			Assert.AreEqual(HttpStatus.OK, response.StatusCode);
			var tasks = (JArray)Body(response);
			CollectionAssert.AreEqual(new[] { "Remove Offline Bots", "Stats Sample" }, tasks.Select(t => (string)t["name"]).ToArray());
			var task = (JObject)tasks[0];
			CollectionAssert.AreEquivalent(
				new[] { "id", "name", "taskName", "interval", "lastExecution", "lastStartTime", "lastDuration", "nextExecution", "canRunNow", "isRunning" },
				task.Properties().Select(p => p.Name).ToArray());
			Assert.AreEqual("RemoveOfflineBots", (string)task["taskName"]);
			// minutes, as Sonarr's
			Assert.AreEqual(20, (double)task["interval"]);
			Assert.AreEqual(JTokenType.Null, task["lastExecution"].Type);
			Assert.AreEqual(JTokenType.Null, task["lastDuration"].Type);
			StringAssert.EndsWith("Z", (string)task["nextExecution"]);
			Assert.IsTrue((bool)task["canRunNow"]);
			Assert.IsFalse((bool)tasks[1]["canRunNow"]);

			var one = Send("GET", "/api/v1/system/task/" + (int)task["id"]);
			Assert.AreEqual("RemoveOfflineBots", (string)Body(one)["taskName"]);
			AssertError(Send("GET", "/api/v1/system/task/999"), HttpStatus.NotFound, "Unknown task");
			AssertError(Send("GET", "/api/v1/system/task/x"), HttpStatus.NotFound, "Unknown task");
		}

		[Test]
		public void ACommandRunsTheTaskInTheBackground()
		{
			_gate.Open.Reset();
			var response = Send("POST", "/api/v1/command", "{\"name\":\"RemoveOfflineBots\"}");
			Assert.AreEqual(HttpStatus.Created, response.StatusCode, response.BodyText());
			var command = (JObject)Body(response);
			int id = (int)command["id"];
			Assert.AreEqual("RemoveOfflineBots", (string)command["name"]);
			Assert.AreEqual("Remove Offline Bots", (string)command["commandName"]);
			Assert.AreEqual("manual", (string)command["trigger"]);
			Assert.That((string)command["status"], Is.EqualTo("queued").Or.EqualTo("started"));

			Assert.IsTrue(_gate.Entered.Wait(5000));
			Assert.IsTrue((bool)Body(Send("GET", "/api/v1/system/task"))[0]["isRunning"]);

			// a second while it runs: the run going, no second run
			var again = Send("POST", "/api/v1/command", "{\"name\":\"removeofflinebots\"}");
			Assert.AreEqual(HttpStatus.OK, again.StatusCode);
			Assert.AreEqual(id, (int)Body(again)["id"]);

			_gate.Open.Set();
			Assert.IsTrue(WaitFor(() => (string)Body(Send("GET", "/api/v1/command/" + id))["status"] == "completed"));
			Assert.AreEqual(1, _gate.Runs);

			var queue = (JArray)Body(Send("GET", "/api/v1/command"));
			Assert.AreEqual(1, queue.Count);
			var done = queue[0];
			Assert.AreEqual(id, (int)done["id"]);
			Assert.AreEqual("Completed", (string)done["message"]);
			Assert.AreEqual(JTokenType.Object, done["body"].Type);
			Assert.IsNotNull((string)done["queued"]);
			Assert.IsNotNull((string)done["started"]);
			Assert.IsNotNull((string)done["ended"]);
			Assert.GreaterOrEqual((double)done["duration"], 0);

			var task = Body(Send("GET", "/api/v1/system/task"))[0];
			Assert.AreEqual((string)done["ended"], (string)task["lastExecution"]);
			Assert.AreEqual((string)done["started"], (string)task["lastStartTime"]);
			Assert.IsFalse((bool)task["isRunning"]);
		}

		[Test]
		public void WhatCanNotRunIsRefused()
		{
			AssertError(Send("POST", "/api/v1/command", "{\"name\":\"StatsSample\"}"), HttpStatus.BadRequest, "This task can not be run on demand");
			AssertError(Send("POST", "/api/v1/command", "{\"name\":\"NoSuchTask\"}"), HttpStatus.NotFound, "Unknown task");
			AssertError(Send("POST", "/api/v1/command", "{}"), HttpStatus.BadRequest, "name is required: the taskName of a task");
			AssertError(Send("POST", "/api/v1/command", "{\"name\":3}"), HttpStatus.BadRequest, "name is required: the taskName of a task");
			AssertError(Send("POST", "/api/v1/command", "[]"), HttpStatus.BadRequest, "The body must be a JSON object");
			AssertError(Send("GET", "/api/v1/command/1"), HttpStatus.NotFound, "Unknown command");
			CollectionAssert.IsEmpty((JArray)Body(Send("GET", "/api/v1/command")));
			Assert.AreEqual(0, _gate.Runs);

			_scheduler.Shutdown();
			AssertError(Send("POST", "/api/v1/command", "{\"name\":\"RemoveOfflineBots\"}"), HttpStatus.NotFound, "Unknown task");
			CollectionAssert.IsEmpty((JArray)Body(Send("GET", "/api/v1/system/task")));
		}

		[Test]
		public void WithoutASchedulerThereAreNoTasks()
		{
			State.Scheduler = null;
			CollectionAssert.IsEmpty((JArray)Body(Send("GET", "/api/v1/system/task")));
			CollectionAssert.IsEmpty((JArray)Body(Send("GET", "/api/v1/command")));
			AssertError(Send("POST", "/api/v1/command", "{\"name\":\"RemoveOfflineBots\"}"), HttpStatus.NotFound, "Unknown task");
		}

		[Test]
		public void BehindTheLoginAndTheHeader()
		{
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("GET", "/api/v1/system/task", aLoggedIn: false)).StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("GET", "/api/v1/command", aLoggedIn: false)).StatusCode);
			Assert.AreEqual(HttpStatus.Unauthorized, Send(Request("POST", "/api/v1/command", "{\"name\":\"RemoveOfflineBots\"}", aLoggedIn: false)).StatusCode);
			Assert.AreEqual(HttpStatus.Forbidden, Send(Request("POST", "/api/v1/command", "{\"name\":\"RemoveOfflineBots\"}", aRequestedWith: false)).StatusCode);
			Assert.AreEqual(0, _gate.Runs);
		}
	}
}
