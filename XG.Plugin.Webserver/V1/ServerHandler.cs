//
//  ServerHandler.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System;
using System.Collections.Generic;
using System.Linq;
using XG.Model.Domain;
using XG.Plugin.Webserver.Http;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The servers, their channels and the bots in them.
	/// </summary>
	public class ServerHandler : V1Handler
	{
		public ServerHandler(WebState aState) : base(aState) {}

		#region SERVERS

		public HttpResponseData ListServers(HttpRequestData aRequest)
		{
			return Ok(State.Servers.All.OrderBy(s => s.Name).Select(Map.Server).ToList());
		}

		public HttpResponseData AddServer(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var reader = new BodyReader(body, errors);
			string name = reader.String("name", 255);
			int? port = reader.Int("port", 1, 65535);
			if (errors.Count == 0 && (name == null || name.Trim().Length == 0 || name.Trim().Any(char.IsWhiteSpace)))
			{
				errors.Add("name is required, without spaces");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}

			name = name.Trim();
			// like the old web interface: ircs:// means TLS, on 6697 unless a port is given
			int defaultPort = name.StartsWith("ircs://", StringComparison.OrdinalIgnoreCase) ? 6697 : 6667;
			if (!State.Servers.Add(name, port ?? defaultPort))
			{
				return Error(HttpStatus.BadRequest, "There is a server with this name already");
			}
			var server = State.Servers.Server(name);
			return Ok(Map.Server(server), HttpStatus.Created);
		}

		public HttpResponseData UpdateServer(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var server = Find(aRequest.RouteValue("guid"), FindServer, out error);
			if (server == null)
			{
				return error;
			}
			bool? enabled;
			if (!ReadEnabled(aRequest, out enabled, out error))
			{
				return error;
			}
			server.Enabled = enabled.Value;
			return Ok(Map.Server(server));
		}

		public HttpResponseData DeleteServer(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var server = Find(aRequest.RouteValue("guid"), FindServer, out error);
			if (server == null)
			{
				return error;
			}
			State.Servers.Remove(server);
			return NoContent();
		}

		#endregion

		#region CHANNELS

		public HttpResponseData ListChannels(HttpRequestData aRequest)
		{
			IEnumerable<Server> servers = State.Servers.All;
			string serverGuid = Param(aRequest, "server");
			if (!string.IsNullOrWhiteSpace(serverGuid))
			{
				HttpResponseData error;
				var server = Find(serverGuid, FindServer, out error);
				if (server == null)
				{
					return error;
				}
				servers = new[] { server };
			}
			return Ok((from server in servers.OrderBy(s => s.Name)
			           from channel in server.Channels.OrderBy(c => c.Name)
			           select Map.Channel(channel)).ToList());
		}

		public HttpResponseData AddChannel(HttpRequestData aRequest)
		{
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var reader = new BodyReader(body, errors);
			var serverGuid = reader.ReadGuid("serverGuid");
			string name = reader.String("name", 200);
			bool hasMessage;
			string message = ChannelMessage.Read(body, errors, out hasMessage);
			if (errors.Count == 0 && serverGuid == null)
			{
				errors.Add("serverGuid is required");
			}
			if (errors.Count == 0 && (name == null || name.Trim().TrimStart('#').Length == 0 || name.Trim().Any(char.IsWhiteSpace)))
			{
				errors.Add("name is required, without spaces");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}

			var server = FindServer(serverGuid.Value);
			if (server == null)
			{
				return Error(HttpStatus.NotFound, "Unknown server");
			}
			name = name.Trim();
			if (!name.StartsWith("#", StringComparison.Ordinal))
			{
				name = "#" + name;
			}
			// like the old web interface
			var channel = new Channel { Name = name, Enabled = true, MessageAfterConnect = message };
			if (!server.AddChannel(channel))
			{
				return Error(HttpStatus.BadRequest, "The server has this channel already");
			}
			return Ok(Map.Channel(channel), HttpStatus.Created);
		}

		public HttpResponseData UpdateChannel(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var channel = Find(aRequest.RouteValue("guid"), FindChannel, out error);
			if (channel == null)
			{
				return error;
			}
			var errors = new List<string>();
			var body = ReadBody(aRequest, errors);
			var reader = new BodyReader(body, errors);
			bool? enabled = reader.Bool("enabled");
			bool? askForVersion = reader.Bool("askForVersion");
			bool hasMessage;
			string message = ChannelMessage.Read(body, errors, out hasMessage);
			if (errors.Count == 0 && enabled == null && askForVersion == null && !hasMessage)
			{
				errors.Add("enabled, askForVersion or messageAfterConnect is required");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}

			if (askForVersion.HasValue)
			{
				channel.AskForVersion = askForVersion.Value;
			}
			if (hasMessage)
			{
				// sent the next time XG joins the channel
				channel.MessageAfterConnect = message;
			}
			channel.Commit();
			if (enabled.HasValue)
			{
				channel.Enabled = enabled.Value;
			}
			return Ok(Map.Channel(channel));
		}

		public HttpResponseData DeleteChannel(HttpRequestData aRequest)
		{
			HttpResponseData error;
			var channel = Find(aRequest.RouteValue("guid"), FindChannel, out error);
			if (channel == null)
			{
				return error;
			}
			channel.Parent.RemoveChannel(channel);
			return NoContent();
		}

		#endregion

		#region BOTS

		public HttpResponseData ListBots(HttpRequestData aRequest)
		{
			IEnumerable<Channel> channels = State.Servers.All.SelectMany(s => s.Channels);
			string channelGuid = Param(aRequest, "channel");
			if (!string.IsNullOrWhiteSpace(channelGuid))
			{
				HttpResponseData error;
				var channel = Find(channelGuid, FindChannel, out error);
				if (channel == null)
				{
					return error;
				}
				channels = new[] { channel };
			}
			var files = State.Files.All.ToList();
			return Ok((from channel in channels
			           from bot in channel.Bots
			           orderby bot.Name
			           select Map.Bot(bot, files)).ToList());
		}

		#endregion
	}
}
