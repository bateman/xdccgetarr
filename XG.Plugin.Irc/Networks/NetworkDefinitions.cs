//
//  NetworkDefinitions.cs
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
using System.IO;
using System.Linq;
using log4net;
using XG.Model.Domain;

namespace XG.Plugin.Irc.Networks
{
	/// <summary>
	/// Reads the network definitions (*.json in the networks folder) and makes sure XG has
	/// their servers and channels.
	/// </summary>
	public static class NetworkDefinitions
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(NetworkDefinitions));

		/// <summary>
		/// The usable definitions of the folder; broken, duplicate and disabled ones are logged and left out.
		/// </summary>
		public static List<NetworkDefinition> Load(string aFolder)
		{
			var definitions = new List<NetworkDefinition>();
			if (!Directory.Exists(aFolder))
			{
				return definitions;
			}
			foreach (string file in Directory.GetFiles(aFolder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
			{
				string name = Path.GetFileName(file);
				NetworkDefinition definition;
				try
				{
					definition = NetworkDefinition.FromJson(System.IO.File.ReadAllText(file));
				}
				catch (Exception ex)
				{
					Log.Error("network definition " + name + " can not be read: " + ex.Message);
					continue;
				}
				var errors = definition.Validate();
				if (errors.Count > 0)
				{
					Log.Error("network definition " + name + " is not used: " + string.Join("; ", errors));
					continue;
				}
				if (!definition.Enabled)
				{
					Log.Info("network definition " + name + " is disabled");
					continue;
				}
				if (definitions.Any(d => d.Id == definition.Id || HostName(d) == HostName(definition)))
				{
					Log.Error("network definition " + name + " is not used: another file already defines " + definition.Id + " or " + HostName(definition));
					continue;
				}
				Log.Info("network definition " + name + " loaded: " + definition.Id + " on " + HostName(definition) + ":" + definition.Server.Port);
				if (definition.Showcases != null && definition.Showcases.Count > 0 && definition.Search == null && definition.XdccEu == null)
				{
					Log.Info("network definition " + name + " has showcases but no search or xdccEu: an item can only be grabbed when a bot announces its pack");
				}
				definition.FileName = name;
				definitions.Add(definition);
			}
			return definitions;
		}

		/// <summary>
		/// Like Apply, and a definition that now names another host takes away the server it
		/// added before: kept, it would connect to the same network a second time, with the same
		/// nick. aStateFile holds the host of each definition at the last start ("id host" per
		/// line); a server no definition added stays, and so does the line of a definition not
		/// loaded now (disabled or broken), for the start that loads it again.
		/// </summary>
		public static void Apply(Servers aServers, IEnumerable<NetworkDefinition> aDefinitions, string aStateFile)
		{
			var definitions = aDefinitions.ToList();
			var hosts = new HashSet<string>(definitions.Select(HostName));
			var state = ReadHosts(aStateFile);
			foreach (var applied in state)
			{
				var definition = definitions.FirstOrDefault(d => d.Id == applied.Key);
				if (definition == null || hosts.Contains(applied.Value))
				{
					continue;
				}
				var old = aServers.Server(applied.Value);
				if (old != null)
				{
					aServers.Remove(old);
					Log.Info("network definition " + definition.Id + " moved from " + applied.Value + " to " + HostName(definition) + ", removed server " + applied.Value);
				}
			}
			Apply(aServers, definitions);
			try
			{
				var lines = definitions.Select(d => d.Id + " " + HostName(d))
					.Concat(state.Where(s => definitions.All(d => d.Id != s.Key)).Select(s => s.Key + " " + s.Value));
				System.IO.File.WriteAllLines(aStateFile, lines.ToArray());
			}
			catch (Exception ex)
			{
				Log.Warn("network definition hosts can not be saved in " + aStateFile + ": " + ex.Message);
			}
		}

		static Dictionary<string, string> ReadHosts(string aStateFile)
		{
			var hosts = new Dictionary<string, string>();
			try
			{
				if (!System.IO.File.Exists(aStateFile))
				{
					return hosts;
				}
				foreach (string line in System.IO.File.ReadAllLines(aStateFile))
				{
					var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
					if (parts.Length == 2)
					{
						hosts[parts[0]] = parts[1].ToLower();
					}
				}
			}
			catch (Exception ex)
			{
				Log.Warn("network definition hosts can not be read from " + aStateFile + ": " + ex.Message);
			}
			return hosts;
		}

		/// <summary>
		/// Adds the servers and channels XG does not have yet. Servers and channels the user
		/// disabled stay disabled; asking every bot for its version is turned off in the
		/// channels of a definition, it looks like a flood.
		/// </summary>
		public static void Apply(Servers aServers, IEnumerable<NetworkDefinition> aDefinitions)
		{
			foreach (var definition in aDefinitions)
			{
				string host = HostName(definition);
				var server = aServers.Server(host);
				if (server == null)
				{
					aServers.Add(host, definition.Server.Port);
					server = aServers.Server(host);
					Log.Info("network definition " + definition.Id + " added server " + host + ":" + definition.Server.Port);
				}
				else if (server.Port != definition.Server.Port)
				{
					Log.Info("network definition " + definition.Id + " changed the port of " + host + " from " + server.Port + " to " + definition.Server.Port);
					server.Port = definition.Server.Port;
				}
				foreach (string name in definition.Channels)
				{
					var channel = server.Channel(name);
					if (channel == null)
					{
						server.AddChannel(name);
						channel = server.Channel(name);
						channel.Enabled = true;
						Log.Info("network definition " + definition.Id + " added channel " + name);
					}
					channel.AskForVersion = false;
					channel.Commit();
				}
				server.Commit();
			}
		}

		public static string HostName(NetworkDefinition aDefinition)
		{
			return aDefinition.Server.Host.Trim().ToLower();
		}
	}
}
