//
//  ConnectService.cs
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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using log4net;
using XG.Business.Helper;

namespace XG.Plugin.Webserver.Connect
{
	/// <summary>
	/// Sends the events of Settings › Connect, as Sonarr's NotificationService: each connection that
	/// wants an event gets it once, never retried. Sending runs on its own thread, so neither IRC nor
	/// a download nor a request waits for a slow webhook; a full queue drops with a WARN.
	/// </summary>
	public sealed class ConnectService : IDisposable
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
		const int MaxQueued = 500;

		// a failure of the same packet within this time is the same failure (the job and the bot both report it)
		static readonly TimeSpan SameFailure = TimeSpan.FromMinutes(10);

		readonly HttpClient _http;
		readonly Func<ConnectContext> _context;
		readonly BlockingCollection<Tuple<Connection, ConnectEvent>> _queue = new BlockingCollection<Tuple<Connection, ConnectEvent>>(MaxQueued);
		readonly Thread _worker;
		readonly object _lock = new object();
		readonly Dictionary<Guid, DateTime> _failures = new Dictionary<Guid, DateTime>();
		Dictionary<string, Tuple<string, string>> _health;
		volatile List<Connection> _connections = new List<Connection>();

		/// <param name="aContext">the instance name and Application URL, read for each message: a change is in effect at once</param>
		/// <param name="aHandler">the HTTP handler: a fake one in the tests</param>
		public ConnectService(Func<ConnectContext> aContext, HttpMessageHandler aHandler = null)
		{
			_context = aContext;
			var handler = aHandler ?? NewHandler();
			_http = new HttpClient(handler) { Timeout = Timeout };
			_worker = new Thread(Work) { IsBackground = true, Name = "ConnectService" };
			_worker.Start();
		}

		/// <summary>
		/// The handler of the webhooks: no redirects, as a webhook answers where it is told to; the
		/// certificates checked as Settings › General › Security › Certificate Validation says, which
		/// an open connection follows once it is renewed, within a minute.
		/// </summary>
		public static SocketsHttpHandler NewHandler()
		{
			return new SocketsHttpHandler
			{
				AllowAutoRedirect = false,
				PooledConnectionLifetime = TimeSpan.FromMinutes(1),
				PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
				SslOptions = { RemoteCertificateValidationCallback = CertificateValidation.OfSslStream }
			};
		}

		public IList<Connection> Connections
		{
			get { return _connections; }
		}

		public void SetConnections(IEnumerable<Connection> aConnections)
		{
			var connections = aConnections.ToList();
			_connections = connections;
			// the webhook tokens and passwords never reach the log files
			LogSecrets.Set("connect", connections.SelectMany(c =>
			{
				var provider = ConnectProvider.Of(c.Implementation);
				return provider != null ? provider.Secrets(c) : Enumerable.Empty<string>();
			}).ToList());
		}

		/// <summary>queues the event for every connection that wants it; returns at once</summary>
		public void Publish(ConnectEvent aEvent)
		{
			if (aEvent.Type == ConnectEventType.Failure && aEvent.PacketGuid != Guid.Empty)
			{
				lock (_lock)
				{
					DateTime last;
					var now = DateTime.UtcNow;
					if (_failures.TryGetValue(aEvent.PacketGuid, out last) && now - last < SameFailure)
					{
						return;
					}
					_failures[aEvent.PacketGuid] = now;
					foreach (var old in _failures.Where(f => now - f.Value >= SameFailure).Select(f => f.Key).ToList())
					{
						_failures.Remove(old);
					}
				}
			}
			foreach (var connection in _connections.Where(c => c.Wants(aEvent)))
			{
				Interlocked.Increment(ref _pending);
				bool added;
				try
				{
					added = _queue.TryAdd(Tuple.Create(connection, aEvent));
				}
				catch (InvalidOperationException)
				{
					// stopping (also disposed): nothing more is sent, and the IRC or download thread that raised it goes on
					Interlocked.Decrement(ref _pending);
					return;
				}
				if (!added)
				{
					Interlocked.Decrement(ref _pending);
					Log.Warn("Publish() " + aEvent.Type + " not sent to '" + connection.Name + "': too many messages waiting");
				}
			}
		}

		/// <summary>
		/// The health problems of a check, as Sonarr's: a problem that is new, or whose message
		/// changed, is a Health event; one that is gone, HealthRestored. The first check after the
		/// start only remembers.
		/// </summary>
		public void Health(IEnumerable<KeyValuePair<string, Tuple<string, string>>> aProblems)
		{
			var now = aProblems.ToDictionary(p => p.Key, p => p.Value);
			Dictionary<string, Tuple<string, string>> before;
			lock (_lock)
			{
				before = _health;
				_health = now;
			}
			if (before == null)
			{
				return;
			}
			foreach (var problem in now)
			{
				Tuple<string, string> old;
				if (!before.TryGetValue(problem.Key, out old) || old.Item2 != problem.Value.Item2)
				{
					Publish(new ConnectEvent { Type = ConnectEventType.Health, Title = problem.Key, Level = problem.Value.Item1, Message = problem.Value.Item2 });
				}
			}
			foreach (var gone in before.Where(b => !now.ContainsKey(b.Key)))
			{
				Publish(new ConnectEvent { Type = ConnectEventType.HealthRestored, Title = gone.Key, Level = gone.Value.Item1, Message = gone.Value.Item2 });
			}
		}

		/// <summary>sends a test message at once; null when it went through, else why not</summary>
		public string Test(Connection aConnection)
		{
			return Send(aConnection, new ConnectEvent { Type = ConnectEventType.Test, Title = "Test" });
		}

		string Send(Connection aConnection, ConnectEvent aEvent)
		{
			var provider = ConnectProvider.Of(aConnection.Implementation);
			if (provider == null)
			{
				return "Unknown implementation " + aConnection.Implementation;
			}
			// the host only, never the URL: it holds a token
			string host = null;
			try
			{
				using (var request = provider.Build(aConnection, aEvent, _context()))
				using (var timeout = new CancellationTokenSource(Timeout))
				{
					host = request.RequestUri != null ? request.RequestUri.Host : null;
					// the status is all it needs: the body of the answer is never read
					using (var response = _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).GetAwaiter().GetResult())
					{
						if (!response.IsSuccessStatusCode)
						{
							return "The server answered " + (int) response.StatusCode + " " + response.ReasonPhrase;
						}
						return null;
					}
				}
			}
			catch (OperationCanceledException)
			{
				return "No answer within " + Timeout.TotalSeconds + " seconds";
			}
			catch (HttpRequestException ex) when (ex.InnerException is AuthenticationException && host != null)
			{
				return "The certificate of " + host + " is not valid (Settings › General › Security › Certificate Validation): " + LogSecrets.Redact(ex.InnerException.Message);
			}
			catch (HttpRequestException ex)
			{
				return "Could not reach the server: " + LogSecrets.Redact(ex.Message);
			}
			catch (Exception ex)
			{
				return LogSecrets.Redact(ex.Message);
			}
		}

		void Work()
		{
			foreach (var item in _queue.GetConsumingEnumerable())
			{
				try
				{
					string error = Send(item.Item1, item.Item2);
					if (error != null)
					{
						// the name, never the URL: it holds a token
						Log.Warn("Send() " + item.Item2.Type + " to '" + item.Item1.Name + "' failed: " + error);
					}
				}
				catch (Exception ex)
				{
					Log.Error("Send() " + item.Item2.Type + " to '" + item.Item1.Name + "'", ex);
				}
				finally
				{
					Interlocked.Decrement(ref _pending);
				}
			}
		}

		/// <summary>waits for the queue to be sent, for the tests</summary>
		public bool WaitIdle(TimeSpan aTimeout)
		{
			var until = DateTime.UtcNow + aTimeout;
			while (Interlocked.CompareExchange(ref _pending, 0, 0) > 0)
			{
				if (DateTime.UtcNow > until)
				{
					return false;
				}
				Thread.Sleep(10);
			}
			return true;
		}

		int _pending;

		public void Dispose()
		{
			_queue.CompleteAdding();
			_worker.Join(TimeSpan.FromSeconds(2));
			_http.Dispose();
		}
	}
}
