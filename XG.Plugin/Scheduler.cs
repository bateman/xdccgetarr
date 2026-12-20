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
		}

		readonly object _lock = new object();
		readonly Dictionary<string, Job> _jobs = new Dictionary<string, Job>();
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
			}
			Run(job);
		}

		static void Run(Job aJob)
		{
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
				instance.Execute();
			}
			catch (Exception ex)
			{
				Log.Error("Run(" + aJob.Key + ")", ex);
			}
		}
	}
}
