//
//  MessagesHub.cs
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
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using log4net;
using Microsoft.AspNetCore.SignalR;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XG.Extensions;
using XG.Model.Domain;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The hub of the new web interface at /signalr/messages. It has no methods: it only sends
	/// receiveMessage(message), message = { name, body: { action, resource } }, to every logged in
	/// client (see MessageForwarder). XG remembers the login each connection connected with
	/// (OnConnectedAsync) and sends to the connections of the password and the security settings
	/// it has now, so a password change leaves the old ones without messages. The login is
	/// HubAuthorize's.
	/// </summary>
	public class MessagesHub : Hub
	{
		public const string Path = "/signalr/messages";

		/// <summary>the login of each connection, by its id</summary>
		public static readonly ConcurrentDictionary<string, HubLogin> Logins = new ConcurrentDictionary<string, HubLogin>();

		/// <summary>each connection, by its id: to close one whose login ended</summary>
		public static readonly ConcurrentDictionary<string, HubCallerContext> Connections = new ConcurrentDictionary<string, HubCallerContext>();

		public override Task OnConnectedAsync()
		{
			// the connection first: a check that finds its login ended in between can close it
			Connections[Context.ConnectionId] = Context;
			Logins[Context.ConnectionId] = HubLogin.Of(Context.GetHttpContext());
			return base.OnConnectedAsync();
		}

		public override Task OnDisconnectedAsync(Exception aException)
		{
			HubLogin login;
			Logins.TryRemove(Context.ConnectionId, out login);
			HubCallerContext context;
			Connections.TryRemove(Context.ConnectionId, out context);
			return base.OnDisconnectedAsync(aException);
		}
	}

	/// <summary>
	/// Sends the changes of XG's objects to the messages hub, as the resources of the web API v1.
	/// The event threads of XG only queue them; one thread of its own builds and sends the messages,
	/// so a slow or broken client never holds up XG. Updates of an object go at most once a second,
	/// the last one always; packets only while they are downloaded, a bot's change is one bot message.
	/// </summary>
	public class MessageForwarder : APlugin
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);
		const int MaxQueued = 10000;

		protected class Message
		{
			public string Name;
			public string Action;
			public AObject Object;
			public JObject Resource;
		}

		readonly Throttle<Message> _throttle = new Throttle<Message>(UpdateInterval, () => DateTime.UtcNow);
		readonly ConcurrentQueue<Message> _queue = new ConcurrentQueue<Message>();
		readonly AutoResetEvent _wake = new AutoResetEvent(false);
		/// <summary>
		/// The hub's clients, from the web server once it runs.
		/// </summary>
		public IHubContext<MessagesHub> Hub { get; set; }
		DateTime _lastOverflowLog = DateTime.MinValue;

		#region SENDING

		/// <summary>how often the connections whose login ended are closed, without a message to send</summary>
		public static readonly TimeSpan CloseInterval = TimeSpan.FromMinutes(1);

		protected override void StartRun()
		{
			var closed = DateTime.UtcNow;
			while (AllowRunning)
			{
				_wake.WaitOne(200);
				try
				{
					if (DateTime.UtcNow - closed >= CloseInterval)
					{
						closed = DateTime.UtcNow;
						Audience();
					}
					Message message;
					while (_queue.TryDequeue(out message))
					{
						Send(message);
					}
					foreach (var due in _throttle.Due())
					{
						Send(due);
					}
				}
				catch (Exception ex)
				{
					Log.Error("StartRun()", ex);
				}
			}
		}

		protected override void StopRun()
		{
			_wake.Set();
		}

		protected void Send(Message aMessage)
		{
			try
			{
				var resource = aMessage.Resource ?? Resource(aMessage.Name, aMessage.Object);
				if (resource == null)
				{
					return;
				}
				var message = new JObject
				{
					{ "name", aMessage.Name },
					{ "body", new JObject { { "action", aMessage.Action }, { "resource", resource } } }
				};
				// the connections of the password XG has now, none of an old one, and none the security settings no longer let in
				var connections = Audience();
				if (connections.Count > 0)
				{
					Deliver(connections, aMessage.Name, message);
				}
			}
			catch (Exception ex)
			{
				Log.Warn("Send() " + aMessage.Name + " " + aMessage.Action + " failed", ex);
			}
		}

		/// <summary>
		/// The connections XG lets in now; the others (an expired ticket or one of an old password, a logout,
		/// security settings that no longer let them in) are closed: the page connects again, or logs in.
		/// </summary>
		protected List<string> Audience()
		{
			var logins = MessagesHub.Logins.ToList();
			var connections = HubAudience.Current(logins, IsLoggedIn, Policy);
			var ended = logins.Select(l => l.Key).Except(connections).ToList();
			if (ended.Count > 0)
			{
				Close(ended);
			}
			return connections;
		}

		protected virtual void Close(IList<string> aConnectionIds)
		{
			foreach (string id in aConnectionIds)
			{
				HubCallerContext context;
				if (MessagesHub.Connections.TryGetValue(id, out context))
				{
					context.Abort();
				}
				// gone from the audience at once; OnDisconnectedAsync follows
				HubLogin login;
				MessagesHub.Logins.TryRemove(id, out login);
			}
		}

		/// <summary>whether a cookie is a valid ticket of the username and password XG has now</summary>
		protected virtual bool IsLoggedIn(string aCookie)
		{
			return WebState.Current.IsLoggedIn(aCookie);
		}

		/// <summary>the security settings XG has now</summary>
		protected virtual Security.NetworkPolicy Policy
		{
			get { return WebState.Current.Security; }
		}

		protected virtual void Deliver(IList<string> aConnectionIds, string aName, JObject aMessage)
		{
			var hub = Hub;
			if (hub == null)
			{
				return;
			}
			Task task = hub.Clients.Clients(aConnectionIds.ToList()).SendAsync("receiveMessage", HubJson.ToElement(aMessage));
			task.ContinueWith(t => Log.Warn("Send() " + aName + " failed: " + t.Exception.GetBaseException().Message), TaskContinuationOptions.OnlyOnFaulted);
		}

		/// <summary>
		/// The resource as it is now: an update kept for a second sends the state at its end.
		/// </summary>
		JObject Resource(string aName, AObject aObject)
		{
			object resource;
			switch (aName)
			{
				case "server":
					resource = Map.Server((Server)aObject);
					break;
				case "channel":
					resource = Map.Channel((Channel)aObject);
					break;
				case "bot":
					resource = Map.Bot((Bot)aObject, Files != null ? Files.All : null);
					break;
				case "packet":
					resource = Map.Packet((Packet)aObject);
					break;
				case "file":
					var tracker = WebState.Current.CompatJobTracker;
					resource = Map.File((File)aObject, tracker != null ? tracker.Active() : null);
					break;
				case "search":
					resource = Map.Search((XG.Model.Domain.Search)aObject);
					break;
				case "apikey":
					resource = Map.ApiKey((ApiKey)aObject);
					break;
				case "notification":
					resource = Map.Notification((Notification)aObject);
					break;
				default:
					return null;
			}
			return Json.ToJObject(resource);
		}

		#endregion

		#region QUEUEING

		/// <summary>
		/// The message name of an object; null for those the hub does not send.
		/// </summary>
		public static string NameOf(AObject aObject)
		{
			if (aObject is Server) return "server";
			if (aObject is Channel) return "channel";
			if (aObject is Bot) return "bot";
			if (aObject is Packet) return "packet";
			if (aObject is File) return "file";
			if (aObject is XG.Model.Domain.Search) return "search";
			if (aObject is ApiKey) return "apikey";
			if (aObject is Notification) return "notification";
			return null;
		}

		static string Key(string aName, AObject aObject)
		{
			return aName + ":" + aObject.Guid.ToString("N");
		}

		void Added(AObject aObject)
		{
			string name = NameOf(aObject);
			if (name != null)
			{
				Enqueue(new Message { Name = name, Action = "added", Object = aObject });
			}
		}

		void Deleted(AObject aObject)
		{
			string name = NameOf(aObject);
			if (name != null)
			{
				// an update still kept would come after the delete
				_throttle.Forget(Key(name, aObject));
				// an api key goes by its id: its guid is the key
				var resource = aObject is ApiKey
					? new JObject { { "id", Map.ApiKeyId(aObject.Guid) } }
					: new JObject { { "guid", aObject.Guid.ToString("D") } };
				Enqueue(new Message { Name = name, Action = "deleted", Resource = resource });
			}
		}

		void Updated(AObject aObject)
		{
			string name = aObject != null ? NameOf(aObject) : null;
			if (name == null)
			{
				return;
			}
			var message = new Message { Name = name, Action = "updated", Object = aObject };
			if (_throttle.Offer(Key(name, aObject), message))
			{
				Enqueue(message);
			}
		}

		/// <summary>
		/// Virtual for the tests, which look at what is queued.
		/// </summary>
		protected virtual void Enqueue(Message aMessage)
		{
			if (!AllowRunning)
			{
				return;
			}
			if (_queue.Count >= MaxQueued)
			{
				// nobody takes them: never let the queue eat XG's memory
				if (DateTime.UtcNow - _lastOverflowLog > TimeSpan.FromMinutes(1))
				{
					_lastOverflowLog = DateTime.UtcNow;
					Log.Warn("Enqueue() more than " + MaxQueued + " messages waiting, dropping " + aMessage.Name + " " + aMessage.Action);
				}
				return;
			}
			_queue.Enqueue(aMessage);
			_wake.Set();
		}

		/// <summary>
		/// An event of XG must never fail because of the hub.
		/// </summary>
		void Safely(Action aAction)
		{
			try
			{
				aAction();
			}
			catch (Exception ex)
			{
				Log.Error("event failed", ex);
			}
		}

		#endregion

		#region REPOSITORY EVENTS

		protected override void ObjectAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() =>
			{
				// packets are announced by the thousand: their bot's packet count changes, that is all
				if (!(aEventArgs.Value2 is Packet))
				{
					Added(aEventArgs.Value2);
				}
				// the parent's channel, bot or packet count changed
				Updated(aEventArgs.Value1);
			});
		}

		protected override void ObjectRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() =>
			{
				if (!(aEventArgs.Value2 is Packet))
				{
					Deleted(aEventArgs.Value2);
				}
				Updated(aEventArgs.Value1);
			});
		}

		protected override void ObjectChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			Safely(() =>
			{
				var packet = aEventArgs.Value1 as Packet;
				// bots change their packets all the time, the interface only follows the downloads
				if (packet == null || packet.File != null)
				{
					Updated(aEventArgs.Value1);
				}
			});
		}

		protected override void ObjectEnabledChanged(object aSender, EventArgs<AObject> aEventArgs)
		{
			// also a packet: a download was asked for or cancelled, by a person or an *Arr
			Safely(() => Updated(aEventArgs.Value1));
		}

		protected override void FileAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() => Added(aEventArgs.Value2));
		}

		protected override void FileRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() => Deleted(aEventArgs.Value2));
		}

		protected override void FileChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			Safely(() =>
			{
				Updated(aEventArgs.Value1);
				// the progress of its packet
				var file = aEventArgs.Value1 as File;
				if (file != null && file.Packet != null)
				{
					Updated(file.Packet);
				}
			});
		}

		protected override void SearchAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() => Added(aEventArgs.Value2));
		}

		protected override void SearchRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() => Deleted(aEventArgs.Value2));
		}

		protected override void SearchChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			Safely(() => Updated(aEventArgs.Value1));
		}

		protected override void ApiKeyAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() => Added(aEventArgs.Value2));
		}

		protected override void ApiKeyRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			Safely(() => Deleted(aEventArgs.Value2));
		}

		protected override void ApiKeyChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			Safely(() => Updated(aEventArgs.Value1));
		}

		protected override void ApiKeyEnabledChanged(object aSender, EventArgs<AObject> aEventArgs)
		{
			Safely(() => Updated(aEventArgs.Value1));
		}

		protected override void NotificationAdded(object aSender, EventArgs<Notification> aEventArgs)
		{
			Safely(() => Added(aEventArgs.Value1));
		}

		#endregion
	}
}
