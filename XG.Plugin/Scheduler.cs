//
//  Scheduler.cs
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
using System.Reflection;
using System.Threading;
using log4net;

namespace XG.Plugin
{
	/// <summary>
	/// A job of the Scheduler. Every run gets a new instance, with its public properties set from the
	/// JobItems the job was added with (the key is the property name).
	/// </summary>
	public interface IJob
	{
		void Execute();
	}

	/// <summary>
	/// Runs jobs once after a delay, or again and again at a fixed interval, on thread-pool threads.
	/// It replaces Quartz 2.2.4 and keeps what XG relied on: a job is known by its name and group and
	/// adding one that exists is refused; a one-time job is forgotten when it starts, so it can be
	/// added again, even by the code it runs; nothing runs before Start() or after Shutdown(); an
	/// exception in a run is logged and the next run happens anyway; and a run that takes longer than
	/// the interval does not delay the next one.
	/// The repeating jobs listed with ListAsTask are System → Tasks, as Sonarr's scheduled tasks:
	/// their last start and end, their next run, a run on demand, and their runs in a queue of the
	/// last CommandsKept. A listed job does not run twice at once: a run while one is going is
	/// skipped, or answered with the run going.
	/// </summary>
	public sealed class Scheduler
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		sealed class Job
		{
			public string Key;
			public Type Type;
			public JobItem[] Items;
			public DateTime FirstRunUtc;
			public TimeSpan? Interval;
			public Timer Timer;
			public DateTime NextRunUtc;
		}

		// a job of System → Tasks
		sealed class TaskInfo
		{
			public int Id;
			public string Key;
			public string TaskName;
			public string Name;
			public bool OnDemand;
			public TaskSchedule Schedule;
			public DateTime? LastStartUtc;
			public DateTime? LastEndUtc;
			// the run going, null when none
			public TaskCommand Current;
		}

		/// <summary>the runs the queue keeps, as Sonarr's command queue keeps the recent ones</summary>
		public const int CommandsKept = 50;

		/// <summary>
		/// the scheduled runs of a task more often than this are not in the queue: the ones every minute
		/// would push everything else out of it within the hour. Its runs on demand always are.
		/// </summary>
		public static readonly TimeSpan QueuedShortest = TimeSpan.FromMinutes(5);

		readonly object _lock = new object();
		readonly Dictionary<string, Job> _jobs = new Dictionary<string, Job>();
		readonly Dictionary<string, TaskInfo> _tasks = new Dictionary<string, TaskInfo>();
		readonly List<TaskCommand> _commands = new List<TaskCommand>();
		int _lastCommandId;
		bool _started;

		public bool IsShutdown { get; private set; }

		static string KeyOf(string aName, string aGroup)
		{
			return aGroup + "." + aName;
		}

		public bool Contains(string aName, string aGroup)
		{
			lock (_lock)
			{
				return _jobs.ContainsKey(KeyOf(aName, aGroup));
			}
		}

		/// <param name="aInterval">null: run once</param>
		/// <returns>false when a job with this name and group exists or the scheduler is shut down</returns>
		public bool Add(Type aType, string aName, string aGroup, TimeSpan aFirstRun, TimeSpan? aInterval, params JobItem[] aItems)
		{
			if (!typeof(IJob).IsAssignableFrom(aType))
			{
				throw new ArgumentException(aType + " is not an IJob", "aType");
			}
			lock (_lock)
			{
				string key = KeyOf(aName, aGroup);
				if (IsShutdown || _jobs.ContainsKey(key))
				{
					return false;
				}
				var job = new Job
				{
					Key = key,
					Type = aType,
					Items = aItems,
					FirstRunUtc = DateTime.UtcNow + aFirstRun,
					Interval = aInterval
				};
				job.NextRunUtc = job.FirstRunUtc;
				_jobs.Add(key, job);
				if (_started)
				{
					Arm(job);
				}
				return true;
			}
		}

		public void Remove(string aName, string aGroup)
		{
			lock (_lock)
			{
				Job job;
				string key = KeyOf(aName, aGroup);
				if (_jobs.TryGetValue(key, out job))
				{
					_jobs.Remove(key);
					Disarm(job);
				}
			}
		}

		public void Start()
		{
			lock (_lock)
			{
				if (_started || IsShutdown)
				{
					return;
				}
				_started = true;
				foreach (Job job in _jobs.Values)
				{
					Arm(job);
				}
			}
		}

		/// <summary>Stops every job; runs already going finish on their own.</summary>
		public void Shutdown()
		{
			lock (_lock)
			{
				IsShutdown = true;
				foreach (Job job in _jobs.Values)
				{
					Disarm(job);
				}
				_jobs.Clear();
			}
		}

		// under _lock
		void Arm(Job aJob)
		{
			TimeSpan due = aJob.FirstRunUtc - DateTime.UtcNow;
			if (due < TimeSpan.Zero)
			{
				due = TimeSpan.Zero;
			}
			aJob.NextRunUtc = DateTime.UtcNow + due;
			aJob.Timer = new Timer(Fire, aJob, due, aJob.Interval ?? Timeout.InfiniteTimeSpan);
		}

		// under _lock
		static void Disarm(Job aJob)
		{
			if (aJob.Timer != null)
			{
				aJob.Timer.Dispose();
				aJob.Timer = null;
			}
		}

		void Fire(object aState)
		{
			var job = (Job)aState;
			TaskInfo task;
			TaskCommand command = null;
			lock (_lock)
			{
				// a callback already queued when the job was removed or the scheduler shut down
				Job current;
				if (!_jobs.TryGetValue(job.Key, out current) || current != job)
				{
					return;
				}
				if (job.Interval == null)
				{
					_jobs.Remove(job.Key);
					Disarm(job);
				}
				else
				{
					job.NextRunUtc = DateTime.UtcNow + job.Interval.Value;
				}
				if (_tasks.TryGetValue(job.Key, out task) && job.Interval != null)
				{
					if (task.Current != null)
					{
						Log.Debug("Fire(" + job.Key + ") skipped: a run is going");
						return;
					}
					command = Begin(task, CommandTrigger.Scheduled, job.Interval.Value >= QueuedShortest);
				}
			}
			bool executed;
			Exception error = Run(job, false, out executed);
			if (command != null)
			{
				lock (_lock)
				{
					End(task, command, error, executed);
				}
			}
		}

		/// <returns>what the run threw, null when it did not</returns>
		static Exception Run(Job aJob, bool aOnDemand, out bool aExecuted)
		{
			aExecuted = true;
			try
			{
				var instance = (IJob)Activator.CreateInstance(aJob.Type);
				foreach (JobItem item in aJob.Items)
				{
					PropertyInfo property = aJob.Type.GetProperty(item.Key);
					if (property == null)
					{
						throw new MissingMemberException(aJob.Type.Name, item.Key);
					}
					property.SetValue(instance, item.Value, null);
				}
				var taskJob = instance as ITaskJob;
				if (aOnDemand && taskJob != null)
				{
					taskJob.ExecuteOnDemand();
				}
				else
				{
					instance.Execute();
					aExecuted = taskJob == null || taskJob.Executed;
				}
				return null;
			}
			catch (Exception ex)
			{
				Log.Error("Run(" + aJob.Key + ")", ex);
				return ex;
			}
		}

		#region SYSTEM → TASKS

		/// <summary>
		/// Lists the repeating job of aName and aGroup in System → Tasks as aTitle, run by aTaskName;
		/// aOnDemand: it may also run out of its schedule. A job removed and added again keeps its
		/// place and times; one not added (yet) is not shown.
		/// </summary>
		public void ListAsTask(string aName, string aGroup, string aTaskName, string aTitle, bool aOnDemand, TaskSchedule aSchedule = null)
		{
			lock (_lock)
			{
				string key = KeyOf(aName, aGroup);
				TaskInfo task;
				if (!_tasks.TryGetValue(key, out task))
				{
					task = new TaskInfo { Id = _tasks.Count + 1, Key = key };
					_tasks.Add(key, task);
				}
				task.TaskName = aTaskName;
				task.Name = aTitle;
				task.OnDemand = aOnDemand;
				task.Schedule = aSchedule;
			}
		}

		/// <summary>the listed tasks whose job is there, by name as Sonarr's</summary>
		public IList<ScheduledTask> Tasks()
		{
			var tasks = new List<ScheduledTask>();
			var schedules = new List<Tuple<ScheduledTask, TaskSchedule, TimeSpan>>();
			lock (_lock)
			{
				foreach (TaskInfo task in _tasks.Values)
				{
					Job job;
					if (!_jobs.TryGetValue(task.Key, out job) || job.Interval == null)
					{
						continue;
					}
					var copy = new ScheduledTask
					{
						Id = task.Id,
						TaskName = task.TaskName,
						Name = task.Name,
						Interval = job.Interval.Value,
						LastStartUtc = task.LastStartUtc,
						LastEndUtc = task.LastEndUtc,
						NextRunUtc = job.NextRunUtc,
						OnDemand = task.OnDemand,
						Running = task.Current != null
					};
					tasks.Add(copy);
					if (task.Schedule != null)
					{
						schedules.Add(Tuple.Create(copy, task.Schedule, job.Interval.Value));
					}
				}
			}
			// outside the lock: the backup's asks the folder
			foreach (var schedule in schedules)
			{
				Apply(schedule.Item1, schedule.Item2, schedule.Item3);
			}
			return tasks.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
		}

		static void Apply(ScheduledTask aTask, TaskSchedule aSchedule, TimeSpan aCheck)
		{
			try
			{
				if (aSchedule.Interval != null)
				{
					aTask.Interval = aSchedule.Interval();
				}
				DateTime? due = aSchedule.DueUtc != null ? aSchedule.DueUtc() : null;
				DateTime? next = aTask.NextRunUtc;
				if (due.HasValue && next.HasValue && due.Value > next.Value && aCheck > TimeSpan.Zero)
				{
					// the first check at or after it
					long checks = (long)Math.Ceiling((due.Value - next.Value).Ticks / (double)aCheck.Ticks);
					aTask.NextRunUtc = next.Value + TimeSpan.FromTicks(aCheck.Ticks * checks);
				}
			}
			catch (Exception ex)
			{
				Log.Warn("Tasks() " + aTask.TaskName + " has no schedule of its own: " + ex.Message);
			}
		}

		public ScheduledTask Task(int aId)
		{
			return Tasks().FirstOrDefault(t => t.Id == aId);
		}

		/// <summary>the queue as Sonarr's: the runs going, then the queued, then the ended, each newest first</summary>
		public IList<TaskCommand> Commands()
		{
			lock (_lock)
			{
				return _commands
					.OrderBy(c => c.Status == CommandStatus.Started ? 0 : c.Status == CommandStatus.Queued ? 1 : 2)
					.ThenByDescending(c => c.Id)
					.Select(c => c.Copy())
					.ToList();
			}
		}

		public TaskCommand Command(int aId)
		{
			lock (_lock)
			{
				// also a run going that the queue does not hold
				var command = _commands.FirstOrDefault(c => c.Id == aId)
					?? _tasks.Values.Select(t => t.Current).FirstOrDefault(c => c != null && c.Id == aId);
				return command != null ? command.Copy() : null;
			}
		}

		/// <summary>
		/// Runs the task of aTaskName now, in the background, and answers at once; aCommand is its run
		/// in the queue, or the run going when there is one: a second run is not started.
		/// </summary>
		public RunNowResult RunNow(string aTaskName, out TaskCommand aCommand)
		{
			aCommand = null;
			Job job;
			TaskInfo task;
			TaskCommand command;
			lock (_lock)
			{
				task = _tasks.Values.FirstOrDefault(t => string.Equals(t.TaskName, aTaskName, StringComparison.OrdinalIgnoreCase));
				if (task == null || !_jobs.TryGetValue(task.Key, out job) || job.Interval == null)
				{
					return RunNowResult.Unknown;
				}
				if (!task.OnDemand)
				{
					return RunNowResult.NotOnDemand;
				}
				if (task.Current != null)
				{
					// a scheduled run the queue does not hold: asked for, it is shown there now
					if (!_commands.Contains(task.Current))
					{
						_commands.Add(task.Current);
						Trim();
					}
					aCommand = task.Current.Copy();
					return RunNowResult.AlreadyRunning;
				}
				if (!_started || IsShutdown)
				{
					return RunNowResult.Unavailable;
				}
				command = Begin(task, CommandTrigger.Manual, true);
				aCommand = command.Copy();
			}
			ThreadPool.QueueUserWorkItem(_ => RunOnDemand(job, task, command));
			return RunNowResult.Started;
		}

		void RunOnDemand(Job aJob, TaskInfo aTask, TaskCommand aCommand)
		{
			lock (_lock)
			{
				aCommand.Status = CommandStatus.Started;
				aCommand.StartedUtc = DateTime.UtcNow;
			}
			bool executed;
			Exception error = Run(aJob, true, out executed);
			lock (_lock)
			{
				End(aTask, aCommand, error, true);
				// as Sonarr's: the next run an interval after this one
				Job current;
				if (aJob.Timer != null && _jobs.TryGetValue(aJob.Key, out current) && current == aJob)
				{
					aJob.Timer.Change(aJob.Interval.Value, aJob.Interval.Value);
					aJob.NextRunUtc = DateTime.UtcNow + aJob.Interval.Value;
				}
			}
		}

		// under _lock; a manual run is queued until its thread starts it
		TaskCommand Begin(TaskInfo aTask, CommandTrigger aTrigger, bool aQueue)
		{
			DateTime now = DateTime.UtcNow;
			var command = new TaskCommand
			{
				// every run has its id, also one the queue does not hold
				Id = ++_lastCommandId,
				TaskName = aTask.TaskName,
				Name = aTask.Name,
				Trigger = aTrigger,
				Status = aTrigger == CommandTrigger.Manual ? CommandStatus.Queued : CommandStatus.Started,
				QueuedUtc = now,
				StartedUtc = aTrigger == CommandTrigger.Manual ? (DateTime?)null : now
			};
			aTask.Current = command;
			if (aQueue)
			{
				_commands.Add(command);
			}
			return command;
		}

		// under _lock; the oldest that ended go, the runs going stay. Only once a run that ended is
		// known to stay: a check that found nothing due must push nothing out
		void Trim()
		{
			while (_commands.Count > CommandsKept)
			{
				var ended = _commands.FirstOrDefault(c => c.Status == CommandStatus.Completed || c.Status == CommandStatus.Failed);
				if (ended == null)
				{
					break;
				}
				_commands.Remove(ended);
			}
		}

		// under _lock; as Sonarr's, the last start and end are those of the last run that ended
		void End(TaskInfo aTask, TaskCommand aCommand, Exception aError, bool aExecuted)
		{
			aCommand.EndedUtc = DateTime.UtcNow;
			aCommand.Status = aError == null ? CommandStatus.Completed : CommandStatus.Failed;
			aCommand.Message = aError == null ? "Completed" : aError.Message;
			if (aTask.Current == aCommand)
			{
				aTask.Current = null;
			}
			if (aExecuted || aError != null)
			{
				aTask.LastStartUtc = aCommand.StartedUtc;
				aTask.LastEndUtc = aCommand.EndedUtc;
			}
			else
			{
				// a check that found nothing due is no run of the task
				_commands.Remove(aCommand);
			}
			Trim();
		}

		#endregion
	}
}
