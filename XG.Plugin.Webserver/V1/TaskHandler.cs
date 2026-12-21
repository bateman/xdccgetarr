//
//  TaskHandler.cs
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
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// System → Tasks, as Sonarr's TaskController and CommandController: the scheduled tasks, the
	/// queue of their runs, and a run now as a command with the task's name, answered at once while
	/// it runs in the background. A command for a task that runs is not started again: the answer
	/// is the run going, as Sonarr's.
	/// </summary>
	public class TaskHandler : V1Handler
	{
		public TaskHandler(WebState aState) : base(aState) {}

		Scheduler Scheduler
		{
			get { return State.Scheduler; }
		}

		static double? Seconds(TimeSpan? aSpan)
		{
			return aSpan.HasValue ? Math.Round(aSpan.Value.TotalSeconds, 3) : (double?)null;
		}

		public static TaskResource ToResource(ScheduledTask aTask)
		{
			return new TaskResource
			{
				Id = aTask.Id,
				Name = aTask.Name,
				TaskName = aTask.TaskName,
				Interval = Math.Round(aTask.Interval.TotalMinutes, 4),
				LastExecution = aTask.LastEndUtc,
				LastStartTime = aTask.LastStartUtc,
				LastDuration = Seconds(aTask.LastDuration),
				NextExecution = aTask.NextRunUtc,
				CanRunNow = aTask.OnDemand,
				IsRunning = aTask.Running
			};
		}

		public static CommandResource ToResource(TaskCommand aCommand)
		{
			return new CommandResource
			{
				Id = aCommand.Id,
				Name = aCommand.TaskName,
				CommandName = aCommand.Name,
				Message = aCommand.Message,
				Body = new JObject(),
				Status = aCommand.Status.ToString().ToLowerInvariant(),
				Trigger = aCommand.Trigger.ToString().ToLowerInvariant(),
				Queued = aCommand.QueuedUtc,
				Started = aCommand.StartedUtc,
				Ended = aCommand.EndedUtc,
				Duration = Seconds(aCommand.Duration)
			};
		}

		public HttpResponseData ListTasks(HttpRequestData aRequest)
		{
			var tasks = Scheduler != null ? Scheduler.Tasks() : new List<ScheduledTask>();
			return Ok(tasks.Select(ToResource).ToList());
		}

		public HttpResponseData GetTask(HttpRequestData aRequest)
		{
			int id;
			var task = Scheduler != null && int.TryParse(aRequest.RouteValue("id"), out id) ? Scheduler.Task(id) : null;
			return task != null ? Ok(ToResource(task)) : Error(HttpStatus.NotFound, "Unknown task");
		}

		public HttpResponseData ListCommands(HttpRequestData aRequest)
		{
			var commands = Scheduler != null ? Scheduler.Commands() : new List<TaskCommand>();
			return Ok(commands.Select(ToResource).ToList());
		}

		public HttpResponseData GetCommand(HttpRequestData aRequest)
		{
			int id;
			var command = Scheduler != null && int.TryParse(aRequest.RouteValue("id"), out id) ? Scheduler.Command(id) : null;
			return command != null ? Ok(ToResource(command)) : Error(HttpStatus.NotFound, "Unknown command");
		}

		/// <summary>{ "name": "Backup" }: the task's taskName</summary>
		public HttpResponseData RunCommand(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			JObject body = ReadBody(aRequest, errors);
			if (body == null)
			{
				return Invalid(errors);
			}
			var name = body["name"] as JValue;
			string taskName = name != null && name.Type == JTokenType.String ? (string)name : null;
			if (string.IsNullOrWhiteSpace(taskName))
			{
				return Invalid(new List<string> { "name is required: the taskName of a task" });
			}
			if (Scheduler == null)
			{
				return Error(HttpStatus.NotFound, "Unknown task");
			}

			TaskCommand command;
			switch (Scheduler.RunNow(taskName, out command))
			{
				case RunNowResult.Started:
					Log.Info("RunCommand() " + aRequest.RemoteAddress + " runs " + command.TaskName);
					return Ok(ToResource(command), HttpStatus.Created);
				case RunNowResult.AlreadyRunning:
					return Ok(ToResource(command));
				case RunNowResult.NotOnDemand:
					return Error(HttpStatus.BadRequest, "This task can not be run on demand");
				case RunNowResult.Unavailable:
					return Error(HttpStatus.ServiceUnavailable, "XG is starting or stopping");
				default:
					return Error(HttpStatus.NotFound, "Unknown task");
			}
		}
	}

	/// <summary>a scheduled task, as Sonarr's TaskResource: the interval in minutes, the last duration in seconds</summary>
	public class TaskResource
	{
		public int Id { get; set; }
		public string Name { get; set; }
		public string TaskName { get; set; }
		public double Interval { get; set; }
		public DateTime? LastExecution { get; set; }
		public DateTime? LastStartTime { get; set; }
		public double? LastDuration { get; set; }
		public DateTime? NextExecution { get; set; }
		/// <summary>whether a command may run it out of its schedule</summary>
		public bool CanRunNow { get; set; }
		public bool IsRunning { get; set; }
	}

	/// <summary>a run of a task, as Sonarr's CommandResource: the duration in seconds</summary>
	public class CommandResource
	{
		public int Id { get; set; }
		/// <summary>the task's taskName</summary>
		public string Name { get; set; }
		public string CommandName { get; set; }
		public string Message { get; set; }
		public JObject Body { get; set; }
		/// <summary>queued, started, completed or failed</summary>
		public string Status { get; set; }
		/// <summary>manual or scheduled</summary>
		public string Trigger { get; set; }
		public DateTime Queued { get; set; }
		public DateTime? Started { get; set; }
		public DateTime? Ended { get; set; }
		public double? Duration { get; set; }
	}
}
