// 
//  Plugin.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//  
//  Author:
//       Lars Formella <ich@larsformella.de>
// 
//  Copyright (c) 2012 Lars Formella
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
using System.Net;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.Extensions;
using XG.Model.Domain;
using XG.Plugin;
using log4net;

namespace XG.Plugin.Irc
{
	public class Plugin : APlugin, ILiveSearchProvider
	{
		#region VARIABLES

		static readonly ILog _log = LogManager.GetLogger(typeof(Plugin));

		// the live search of each network definition, by server name; filled before the first connection
		readonly Dictionary<string, Networks.BotSearch> _botSearches = new Dictionary<string, Networks.BotSearch>(StringComparer.OrdinalIgnoreCase);
		readonly Dictionary<string, Networks.NetworkDefinition> _networks = new Dictionary<string, Networks.NetworkDefinition>(StringComparer.OrdinalIgnoreCase);
		readonly Dictionary<string, List<Networks.Showcase>> _showcases = new Dictionary<string, List<Networks.Showcase>>(StringComparer.OrdinalIgnoreCase);
		readonly Networks.XdccEuSearch _xdccEu = new Networks.XdccEuSearch();
		readonly Parser.Types.Info.Packet _xdccEuPackets = new Parser.Types.Info.Packet();

		// IRC event threads, download threads and web requests change these: only under _sync
		readonly object _sync = new object();
		readonly HashSet<IrcConnection> _connections = new HashSet<IrcConnection>();
		readonly HashSet<BotDownload> _botDownloads = new HashSet<BotDownload>();

		// failed DCC connections per packet; some bots only accept connections on part of their ports
		readonly Dictionary<Guid, int> _connectFailures = new Dictionary<Guid, int>();
		public const int MaxConnectAttempts = 3;
		readonly HashSet<Download> _xdccListDownloads = new HashSet<Download>();

		IrcConnection[] Connections()
		{
			lock (_sync)
			{
				return _connections.ToArray();
			}
		}

		IrcConnection Connection(Server aServer)
		{
			lock (_sync)
			{
				return _connections.SingleOrDefault(c => c.Server == aServer);
			}
		}

		BotDownload FindBotDownload(Func<BotDownload, bool> aPredicate)
		{
			lock (_sync)
			{
				return _botDownloads.SingleOrDefault(aPredicate);
			}
		}

		readonly Parser.Parser _parser = new Parser.Parser();

		// bots whose offer came while every download slot or passive port was taken, oldest first
		readonly List<Bot> _waitingForSlot = new List<Bot>();

		#endregion

		#region AWorker

		protected override void StartRun()
		{
			_parser.OnAddDownload += BotConnect;
			_parser.OnNoFreeSlot += (aSender, aEventArgs) => WaitForSlot(aEventArgs.Value1);
			_parser.OnDownloadXdccList += DownloadXdccList;
			_parser.OnNotificationAdded += AddNotification;
			_parser.OnRemoveDownload += (aSender, aEventArgs) => BotDisconnect(aEventArgs.Value1);
			_parser.FindSearch = FindSearch;
			_parser.FindShowcases = FindShowcases;
			_parser.Initialize();
			FreeSpace.OnResumed += FreeSpaceResumed;
			FreeSpace.OnReleased += FreeSpaceReleased;
			// Settings › Downloads under XG_PASSIVE_DCC_*, read once; then the public address,
			// known before the first passive offer arrives
			PassiveDcc.Load(PassiveDcc.SavedIn(Settings.Default));
			PassiveDcc.Prepare();

			var definitions = Networks.NetworkDefinitions.Load(Settings.Default.GetAppDataPath() + "networks");
			foreach (var definition in definitions)
			{
				string host = Networks.NetworkDefinitions.HostName(definition);
				_networks[host] = definition;
				if (definition.Search != null)
				{
					_botSearches[host] = new Networks.BotSearch(definition);
				}
				if (definition.Showcases != null && definition.Showcases.Count > 0)
				{
					_showcases[host] = definition.Showcases.Select(s => new Networks.Showcase(definition, s)).ToList();
				}
			}
			if (_showcases.Count > 0)
			{
				Showcases.Current = new Showcases(Settings.Default.GetAppDataPath() + Showcases.FileName, Showcases.DaysFrom(Environment.GetEnvironmentVariable(Showcases.DaysVariable)));
			}
			Networks.NetworkDefinitions.Apply(Servers, definitions, Settings.Default.GetAppDataPath() + "networks.hosts");
			LoadedNetworks.All = definitions.Select(d => new NetworkSummary
			{
				Id = d.Id,
				File = d.FileName,
				Name = d.Name,
				Host = Networks.NetworkDefinitions.HostName(d),
				Port = d.Server.Port,
				Channels = d.Channels.ToList(),
				XdccEu = d.XdccEu != null,
				Search = d.Search != null,
				Showcases = (d.Showcases ?? new List<Networks.ShowcaseDefinition>()).Select(s => s.Channel + " " + s.Nick).ToList()
			}).ToList();
			LiveSearch.Provider = this;

			foreach (Server server in Servers.All)
			{
				// a server a network definition just added is connected already
				if (server.Enabled && Connection(server) == null)
				{
					ServerConnect(server);
				}
			}

			AddRepeatingJob(typeof(Job.TimerTrigger), "Trigger", "IrcPlugin", Settings.Default.RunLoopTime,
				new JobItem("Plugin", this));
			// not on demand: it runs every few seconds, and what it sends keeps to its timers
			Scheduler.ListAsTask("Trigger", "IrcPlugin", "ProcessIrcQueues", "Process IRC Queues", false);
		}

		protected override void StopRun()
		{
			if (LiveSearch.Provider == this)
			{
				LiveSearch.Provider = null;
			}
			foreach (var search in _botSearches.Values)
			{
				search.Stop();
			}

			_parser.DeInitialize();
			var showcases = Showcases.Current;
			if (showcases != null)
			{
				Showcases.Current = null;
				showcases.Save();
			}
			FreeSpace.OnResumed -= FreeSpaceResumed;
			FreeSpace.OnReleased -= FreeSpaceReleased;
			FreeSpace.Forget();

			foreach (var connection in Connections())
			{
				connection.Stop();
			}

			BotDownload[] downloads;
			lock (_sync)
			{
				downloads = _botDownloads.ToArray();
			}
			foreach (var download in downloads)
			{
				download.Stop();
			}
		}

		#endregion

		#region LIVE SEARCH

		Networks.BotSearch FindSearch(Server aServer)
		{
			Networks.BotSearch search;
			return aServer != null && _botSearches.TryGetValue(aServer.Name, out search) ? search : null;
		}

		List<Networks.Showcase> FindShowcases(Server aServer)
		{
			List<Networks.Showcase> showcases;
			return aServer != null && _showcases.TryGetValue(aServer.Name, out showcases) ? showcases : null;
		}

		Networks.NetworkDefinition FindNetwork(Server aServer)
		{
			Networks.NetworkDefinition network;
			return aServer != null && _networks.TryGetValue(aServer.Name, out network) ? network : null;
		}

		/// <summary>
		/// Asks the networks which are ready, and waits for their answers at most aMaxWait.
		/// </summary>
		public bool Search(string aTitle, int? aSeason, ICollection<string> aCategories, TimeSpan aMaxWait, ICollection<string> aNetworks = null)
		{
			// only a grab of a showcase item names its networks
			bool forGrab = aNetworks != null;
			IrcConnection[] connections = Connections().Where(c => c.Network != null && (aNetworks == null || aNetworks.Contains(c.Network.Id))).ToArray();
			// a network that is not connected can not answer
			bool answered = aNetworks == null || aNetworks.All(n => connections.Any(c => c.Network.Id == n));

			DateTime deadline = DateTime.Now + aMaxWait;
			var requests = new List<Networks.SearchRequest>();
			var indexed = new List<IrcConnection>();
			foreach (var connection in connections)
			{
				if (!connection.SearchReady)
				{
					answered = answered && connection.BotSearch == null && connection.Network.XdccEu == null;
					continue;
				}
				var search = connection.BotSearch;
				if (search != null)
				{
					var asked = search.Request(aTitle, aCategories, aSeason, forGrab);
					// asked before, over a limit, or no group of the category
					answered = answered && asked.Count > 0;
					requests.AddRange(asked);
				}
				else if (connection.Network.XdccEu != null)
				{
					indexed.Add(connection);
				}
			}
			// the bots answer at the pace of their queues meanwhile
			answered &= SearchXdccEu(indexed, aTitle, aSeason, deadline, forGrab);
			if (requests.Count == 0)
			{
				return answered;
			}

			_log.Info("Search('" + aTitle + "') waits for " + string.Join(", ", requests.Select(r => r.ToString())));
			foreach (var request in requests)
			{
				TimeSpan left = deadline - DateTime.Now;
				if (left <= TimeSpan.Zero || !request.Done.WaitOne(left))
				{
					_log.Info("Search('" + aTitle + "') answers with what is known, " + request + " is not complete yet");
					return false;
				}
				answered &= request.Answered;
			}
			return answered;
		}

		/// <summary>
		/// One request to xdcc.eu for all networks searched there with the same words, their
		/// packs go into the model.
		/// </summary>
		/// <returns>false when xdcc.eu was not asked for one of them, or did not answer</returns>
		bool SearchXdccEu(IEnumerable<IrcConnection> aConnections, string aTitle, int? aSeason, DateTime aDeadline, bool aForGrab)
		{
			var searches = aConnections
				.Select(c => new { Connection = c, Url = c.Network.XdccEu.Url, Query = Networks.BotSearch.FormatQuery(c.Network.SearchTitle(aTitle, aSeason), " ") })
				.Where(s => s.Query.Length > 0)
				.GroupBy(s => new { s.Url, s.Query });
			bool answered = true;
			foreach (var search in searches)
			{
				var connections = search.Select(s => s.Connection).ToList();
				// Radarr writes L'esorcista as "lesorcista", the bots L.Esorcista: nothing found, the words apart
				int added = AskXdccEu(search.Key.Url, search.Key.Query, connections, aDeadline, aForGrab);
				string apart = added == 0 ? Elision.StripAll(search.Key.Query) : null;
				if (apart != null)
				{
					added = AskXdccEu(search.Key.Url, apart, connections, aDeadline, aForGrab);
				}
				answered &= added >= 0;
			}
			return answered;
		}

		/// <summary>
		/// Asks xdcc.eu once, the packs it names for these networks go into the model.
		/// </summary>
		/// <returns>how many, -1 when xdcc.eu was not asked (see XdccEu.Search)</returns>
		int AskXdccEu(string aUrl, string aQuery, List<IrcConnection> aConnections, DateTime aDeadline, bool aForGrab)
		{
			var rows = _xdccEu.Search(aUrl, aQuery, aDeadline - DateTime.Now, aForGrab);
			if (rows == null)
			{
				return -1;
			}
			int total = 0;
			var added = new List<string>();
			foreach (var connection in aConnections)
			{
				var absent = new List<string>();
				int count = Networks.XdccEuSearch.AddPacks(rows, connection.Network, connection.Server, connection.ChannelUsers, _xdccEuPackets, absent);
				total += count;
				// a server.host xdcc.eu writes differently keeps every row out
				var other = count == 0 ? Networks.XdccEuSearch.OtherHosts(rows, connection.Network) : new List<string>();
				string hosts = other.Count > 0 ? " (xdcc.eu names " + string.Join(", ", other) + " in its channels)" : "";
				// xdcc.eu keeps bots that left for days: without their names a listed pack looks lost
				var bots = absent.Distinct().ToList();
				string gone = count == 0 && bots.Count > 0
					? " (" + absent.Count + " from bots not in the channel now: " + string.Join(", ", bots.Take(3)) + (bots.Count > 3 ? ", ..." : "") + ")"
					: "";
				added.Add(count + " for " + connection.Network.Id + hosts + gone);
			}
			_log.Info("xdcc.eu '" + aQuery + "': " + rows.Count + " packs, " + string.Join(", ", added) + "; the others are on other networks or channels, or their bot is not there");
			return total;
		}

		#endregion

		#region EVENTHANDLER

		protected override void ObjectAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			if (aEventArgs.Value2 is Server && aEventArgs.Value2.Enabled)
			{
				var aServer = aEventArgs.Value2 as Server;
				ServerConnect(aServer);
			}
		}

		protected override void ObjectRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			if (aEventArgs.Value2 is Server)
			{
				var aServer = aEventArgs.Value2 as Server;
				aServer.Enabled = false;
				// a server removed at start, or a disabled one, has no connection to close
				if (Connection(aServer) != null)
				{
					ServerDisconnect(aServer);
				}
			}
		}

		protected override void ObjectEnabledChanged(object aSender, EventArgs<AObject> aEventArgs)
		{
			// a newly enabled packet gets all connection attempts again
			var packet = aEventArgs.Value1 as Packet;
			if (packet != null && packet.Enabled)
			{
				lock (_connectFailures)
				{
					_connectFailures.Remove(packet.Guid);
				}
			}

			if (aEventArgs.Value1 is Server)
			{
				var aServer = aEventArgs.Value1 as Server;

				if (aEventArgs.Value1.Enabled)
				{
					ServerConnect(aServer);
				}
				else
				{
					ServerDisconnect(aServer);
				}
			}
		}

		#endregion

		#region IRC CONNECTION

		void ServerConnect(Server aServer)
		{
			if (!aServer.Enabled)
			{
				_log.Error("ServerConnect(" + aServer + ") is not enabled");
				return;
			}

			IrcConnection connection = null;
			lock (_sync)
			{
				if (_connections.All(c => c.Server != aServer))
				{
					connection = new IrcConnection
					{
						Server = aServer,
						Parser = _parser,
						Scheduler = Scheduler,
						Network = FindNetwork(aServer),
						BotSearch = FindSearch(aServer)
					};
					_connections.Add(connection);
				}
			}
			if (connection != null)
			{
				_log.Info("ServerConnect(" + aServer + ")");

				connection.OnDisconnected += ServerDisconnected;
				connection.OnNotificationAdded += AddNotification;
				connection.Start(aServer.ToString());
			}
			else
			{
				_log.Error("ServerConnect(" + aServer + ") is already in the list");
			}
		}

		public void TryServerConnect(Server aServer)
		{
			ServerConnect(aServer);
		}

		void ServerDisconnect(Server aServer)
		{
			IrcConnection connection = Connection(aServer);
			if (connection != null)
			{
				_log.Info("ServerDisconnect(" + aServer + ")");
				connection.Disconnect();
			}
			else
			{
				_log.Error("ServerDisconnect(" + aServer + ") is not in the list");
			}
		}

		void ServerDisconnected(object aSender, EventArgs<Server> aEventArgs)
		{
			IrcConnection connection;
			lock (_sync)
			{
				connection = _connections.SingleOrDefault(c => c.Server == aEventArgs.Value1);
				if (connection != null)
				{
					_connections.Remove(connection);
				}
			}
			if (connection != null)
			{
				_log.Info("ServerDisconnected(" + aEventArgs.Value1 + ")");

				connection.OnDisconnected -= ServerDisconnected;
				connection.OnNotificationAdded -= AddNotification;

				connection.Server = null;
				connection.Parser = null;

				if (AllowRunning && aEventArgs.Value1.Enabled)
				{
					// if the lifetime of a connection was to low, we should sleep some time before try connecting again
					if (connection.TimeConnected < 10)
					{
						_log.Info("ServerReconnect(" + aEventArgs.Value1 + ") in " + Settings.Default.CommandWaitTime + " seconds");
						AddFutureJob(typeof(Job.ServerConnect), "ServerConnect." + aEventArgs.Value1, "IrcPlugin", Settings.Default.CommandWaitTime, 
							new JobItem("Server", aEventArgs.Value1),
							new JobItem("Plugin", this));
					}
					else
					{
						_log.Info("ServerReconnect(" + aEventArgs.Value1 + ")");
						ServerConnect(aEventArgs.Value1);
					}
				}
			}
			else
			{
				_log.Error("ServerDisconnected(" + aEventArgs.Value1 + ") is not in the list");
			}
		}

		#endregion

		#region BOT CONNECTION

		void BotConnect(object aSender, EventArgs<Packet, Int64, IPAddress, int> aEventArgs)
		{
			// the listening port of a passive offer, reserved by the parser
			var passive = PassiveDcc.Claim(aEventArgs.Value1.Guid);

			int currentDownloadCount = (from file in Files.All where file.Connected select file).Count();
			if (Settings.Default.MaxDownloads > 0 && currentDownloadCount >= Settings.Default.MaxDownloads)
			{
				_log.Error("BotConnect(" + aEventArgs.Value1 + ") skipping, because already " + Settings.Default.MaxDownloads + " packets are downloading");
				PassiveDcc.Release(passive);
				FreeSpace.Unreserve(aEventArgs.Value1);
				WaitForSlot(aEventArgs.Value1.Parent);

				IrcConnection connection = Connection(aEventArgs.Value1.Parent.Parent.Parent);
				if (connection != null)
				{
					connection.AddBotToQueue(aEventArgs.Value1.Parent, Settings.Default.BotWaitTime);
				}
				return;
			}

			BotDownload download = null;
			lock (_sync)
			{
				if (_botDownloads.All(c => c.Packet != aEventArgs.Value1))
				{
					download = new BotDownload
					{
						Files = Files,
						Packet = aEventArgs.Value1,
						StartSize = aEventArgs.Value2,
						IP = aEventArgs.Value3,
						Port = aEventArgs.Value4,
						Passive = passive,
						MaxData = aEventArgs.Value1.RealSize - aEventArgs.Value2,
						Scheduler = Scheduler
					};

					download.OnDisconnected += BotDisconnected;
					download.OnNotificationAdded += AddNotification;

					_botDownloads.Add(download);
				}
			}
			if (download != null)
			{
				download.Start(aEventArgs.Value3 + ":" + aEventArgs.Value4);
			}
			else
			{
				// uhh - that should not happen
				_log.Error("BotConnect(" + aEventArgs.Value1 + ") is already downloading");
				PassiveDcc.Release(passive);
			}
		}

		void WaitForSlot(Bot aBot)
		{
			lock (_waitingForSlot)
			{
				if (!_waitingForSlot.Contains(aBot))
				{
					_log.Info("WaitForSlot(" + aBot + ") asking again when a download is finished");
					_waitingForSlot.Add(aBot);
				}
			}
		}

		/// <summary>
		/// A download ended, so its slot (and its passive port) is free: ask the bots which had to wait,
		/// instead of letting them wait for the long "no answer" timer of their request.
		/// </summary>
		void WakeWaitingBots()
		{
			int free = Settings.Default.MaxDownloads > 0
				? Settings.Default.MaxDownloads - (from file in Files.All where file.Connected select file).Count()
				: int.MaxValue;
			var wake = new List<Bot>();
			lock (_waitingForSlot)
			{
				while (free-- > 0 && _waitingForSlot.Count > 0)
				{
					wake.Add(_waitingForSlot[0]);
					_waitingForSlot.RemoveAt(0);
				}
			}
			foreach (var bot in wake)
			{
				var connection = Connection(bot.Parent.Parent);
				if (connection != null)
				{
					_log.Info("WakeWaitingBots() asking " + bot + " again");
					connection.RescheduleBot(bot, 2);
				}
			}
		}

		void BotDisconnect(Bot aBot)
		{
			var download = FindBotDownload(c => c.Packet != null && c.Packet.Parent == aBot);
			if (download != null)
			{
				download.Stop();
			}
		}

		void BotDisconnected(object aSender, EventArgs<Packet> aEventArgs)
		{
			BotDownload download;
			lock (_sync)
			{
				download = _botDownloads.SingleOrDefault(c => c.Packet == aEventArgs.Value1);
				if (download != null)
				{
					_botDownloads.Remove(download);
					download.Packet = null;
				}
			}
			if (download != null)
			{
				download.OnDisconnected -= BotDisconnected;
				download.OnNotificationAdded -= AddNotification;
				// connected, failed or stopped: its own file counts, or nothing
				FreeSpace.Unreserve(aEventArgs.Value1);

				if (!AllowRunning)
				{
					return;
				}

				try
				{
					// if the connection never connected, there will be no file
					// and if we manually stopped the packet there will be file also
					// the missing size is negative?!
					if (download.File != null && download.File.MissingSize <= 0)
					{
						// do this here because the bothandler sets the file state
						FileActions.FinishFile(download.File);
					}
				}
				catch (Exception ex)
				{
					_log.Fatal("BotDisconnected()", ex);
				}

				try
				{
					IrcConnection connection = Connection(aEventArgs.Value1.Parent.Parent.Parent);
					if (download.ConnectFailed)
					{
						ConnectFailed(aEventArgs.Value1, connection, download.ConnectError);
					}
					else
					{
						lock (_connectFailures)
						{
							_connectFailures.Remove(aEventArgs.Value1.Guid);
						}
					}
					if (connection != null)
					{
						// the bot answered, so the "no answer" timer of the request is obsolete and would delay the next packet up to BotWaitTime
						connection.RescheduleBot(aEventArgs.Value1.Parent, Settings.Default.CommandWaitTime);
					}
					WakeWaitingBots();
				}
				catch (Exception ex)
				{
					_log.Fatal("BotDisconnected() request", ex);
				}
			}
		}

		#endregion

		#region XDCC List Download

		void DownloadXdccList(object aSender, EventArgs<Server, string, Int64, IPAddress, int> aEventArgs)
		{
			var connection = Connection(aEventArgs.Value1);
			if (connection == null || !connection.AskedForXdccList(aEventArgs.Value2))
			{
				_log.Warn("DownloadXdccList(" + aEventArgs.Value2 + ") ignoring a pack list XG did not ask for, from " + aEventArgs.Value4 + ":" + aEventArgs.Value5);
				return;
			}

			Download download = null;
			lock (_sync)
			{
				if (_xdccListDownloads.All(c => c.Bot != aEventArgs.Value2))
				{
					download = new Download
					{
						Server = aEventArgs.Value1,
						Bot = aEventArgs.Value2,
						Size = aEventArgs.Value3,
						IP = aEventArgs.Value4,
						Port = aEventArgs.Value5,
						FileName = CalculateXdccListFileName(aEventArgs.Value1, aEventArgs.Value2)
					};

					download.OnDisconnected += DownloadXdccDisconnected;
					download.OnReady += DownloadXdccReady;

					_xdccListDownloads.Add(download);
				}
			}
			if (download != null)
			{
				download.Start(aEventArgs.Value4 + ":" + aEventArgs.Value5);
			}
			else
			{
				// uhh - that should not happen
				_log.Error("DownloadXdccList(" + aEventArgs.Value2 + ") is already downloading");
			}
		}

		void DownloadXdccDisconnected(object aSender, EventArgs<Server, string> aEventArgs)
		{
			Download download;
			lock (_sync)
			{
				download = _xdccListDownloads.SingleOrDefault(c => c.Bot == aEventArgs.Value2);
				if (download != null)
				{
					_xdccListDownloads.Remove(download);
				}
			}
			if (download != null)
			{
				download.OnDisconnected -= DownloadXdccDisconnected;
				download.OnReady -= DownloadXdccReady;
			}
		}

		void DownloadXdccReady(object aSender, EventArgs<Server, string> aEventArgs)
		{
			string file = CalculateXdccListFileName(aEventArgs.Value1, aEventArgs.Value2);
			var lines = System.IO.File.ReadAllLines(file);
			FileSystem.DeleteFile(file);

			var connection = Connection(aEventArgs.Value1);
			if (connection != null)
			{
				connection.ParseXdccFile(aEventArgs.Value2, lines);
			}
			else
			{
				_log.Error(".DownloadXdccReady(" + aEventArgs.Value2 + ") cant find connection");
			}
		}

		string CalculateXdccListFileName(Server aServer, string aBot)
		{
			return Settings.Default.TempPath + Helper.RemoveBadCharsFromFileName(aServer.Name + "." + aBot);
		}

		#endregion

		#region Functions

		// the bots held back while paused are asked now, not at the next run
		void FreeSpaceResumed(object aSender, EventArgs aEventArgs)
		{
			TriggerTimer();
		}

		// a packet held for free space fits now: its bot is asked at once
		void FreeSpaceReleased(object aSender, EventArgs<Packet> aEventArgs)
		{
			var bot = aEventArgs.Value1.Parent;
			var connection = bot != null && bot.Parent != null ? Connection(bot.Parent.Parent) : null;
			if (connection != null)
			{
				connection.RescheduleBot(bot, 0);
				connection.TriggerTimerRun();
			}
		}

		internal void TriggerTimer()
		{
			foreach (var connection in Connections())
			{
				connection.TriggerTimerRun();
			}
		}

		/// <summary>
		/// The bot offered a port that could not be connected. Bots keep such an offer pending
		/// and re-send it when asked again, so cancel it; the next request gets a new port.
		/// Only after several failed attempts the packet is given up.
		/// </summary>
		/// <param name="aError">why this attempt failed, as the download logged it</param>
		void ConnectFailed(Packet aPacket, IrcConnection aConnection, string aError)
		{
			int failures;
			lock (_connectFailures)
			{
				_connectFailures.TryGetValue(aPacket.Guid, out failures);
				failures++;
				if (failures < MaxConnectAttempts)
				{
					_connectFailures[aPacket.Guid] = failures;
				}
				else
				{
					_connectFailures.Remove(aPacket.Guid);
				}
			}

			if (aConnection != null)
			{
				aConnection.CancelOffer(aPacket.Parent);
				// ask again (or for the bot's next packet) soon, instead of waiting for the
				// long "did the bot hear us" timer of the original request
				aConnection.RescheduleBot(aPacket.Parent, Settings.Default.CommandWaitTime);
			}

			if (failures < MaxConnectAttempts)
			{
				_log.Warn("ConnectFailed(" + aPacket + ") attempt " + failures + " of " + MaxConnectAttempts + " failed, requesting again");
			}
			else
			{
				string reason = "attempt " + failures + " of " + MaxConnectAttempts + " failed" + (aError != null ? " (" + aError + ")" : "") + ", disabling packet";
				_log.Error("ConnectFailed(" + aPacket + ") " + reason);
				aPacket.Enabled = false;
				aPacket.Commit();
				AddNotification(this, new EventArgs<Notification>(new Notification(Notification.Types.BotConnectFailed, aPacket, null, reason)));
			}
		}

		void AddNotification(object aSender, EventArgs<Notification> aEventArgs)
		{
			Notifications.Add(aEventArgs.Value1);
		}

		#endregion
	}
}
