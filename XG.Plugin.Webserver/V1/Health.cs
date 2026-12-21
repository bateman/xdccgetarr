//
//  Health.cs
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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using XG.Model.Domain;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The problems GET /health lists, as Sonarr's health checks: what keeps XG from searching
	/// or downloading. Only what XG already knows, so it is cheap to ask often; a folder that hangs
	/// gets FolderProbe.Timeout.
	/// </summary>
	public static class Health
	{
		/// <summary>Sonarr's levels: a notice says something worth knowing, and no connection is told of it</summary>
		public const string Notice = "notice";
		public const string Warning = "warning";
		public const string Error = "error";

		public const string ServerCheck = "ServerCheck";
		public const string ChannelCheck = "ChannelCheck";
		public const string ApiKeyCheck = "ApiKeyCheck";
		public const string FolderCheck = "FolderCheck";
		public const string AllowedHostsCheck = "AllowedHostsCheck";
		public const string PasswordResetTokenCheck = "PasswordResetTokenCheck";
		public const string FreeSpaceCheck = "FreeSpaceCheck";

		/// <param name="aServers">the servers, with their channels</param>
		/// <param name="aApiKeys">the API keys</param>
		/// <param name="aFolders">the folders XG writes to, by their name (Temporary Folder) and path</param>
		/// <param name="aSecurity">the security settings in effect, null not to check them</param>
		/// <param name="aResetToken">what XG__AUTH__RESETTOKEN was at the start</param>
		public static List<HealthResource> Check(IEnumerable<Server> aServers, IEnumerable<ApiKey> aApiKeys, IEnumerable<KeyValuePair<string, string>> aFolders,
			Security.NetworkPolicy aSecurity = null, Security.PasswordReset.Configured aResetToken = Security.PasswordReset.Configured.None)
		{
			var problems = new List<HealthResource>();
			var servers = aServers.ToList();
			var enabled = servers.Where(s => s.Enabled).ToList();
			var notConnected = enabled.Where(s => !s.Connected).ToList();

			if (enabled.Count == 0)
			{
				problems.Add(Problem(ServerCheck, Warning, "No server is enabled: XG neither searches nor downloads"));
			}
			else if (notConnected.Count == enabled.Count)
			{
				problems.Add(Problem(ServerCheck, Error, "No server is connected: " + Names(notConnected)));
			}
			else if (notConnected.Count > 0)
			{
				problems.Add(Problem(ServerCheck, Warning, "Servers not connected: " + Names(notConnected)));
			}

			// a channel is joined again after a while; until then its bots are out of reach
			var refused = (from server in enabled
			               from channel in server.Channels
			               where channel.Enabled && !channel.Connected && channel.ErrorCode != 0
			               select channel.Name + " on " + server.Name + " (" + JoinError(channel.ErrorCode) + ")").ToList();
			if (refused.Count > 0)
			{
				problems.Add(Problem(ChannelCheck, Warning, "Channels that refused the join: " + string.Join(", ", refused)));
			}

			if (!aApiKeys.Any(k => k.Enabled))
			{
				problems.Add(Problem(ApiKeyCheck, Warning, "No API key is enabled: Prowlarr, Sonarr and Radarr cannot log in"));
			}

			// Sonarr's AllowedHostsCheck: any host, and some requests skip the login
			if (aSecurity != null && aSecurity.Required != Security.AuthenticationRequired.Enabled && Security.AllowedHosts.AllowsAny(aSecurity.AllowedHosts))
			{
				problems.Add(Problem(AllowedHostsCheck, Warning, "Allowed Hosts is not configured, XG will accept requests for any hostname or IP address. " +
					"Set Allowed Hosts in General settings to restrict which hostnames can be used to reach XG."));
			}

			// Sonarr's PasswordResetTokenCheck
			if (aResetToken == Security.PasswordReset.Configured.TooShort)
			{
				problems.Add(Problem(PasswordResetTokenCheck, Warning, "The configured password reset token is shorter than " +
					Security.PasswordReset.MinimumConfiguredTokenLength + " characters and is being ignored"));
			}
			else if (aResetToken == Security.PasswordReset.Configured.Set)
			{
				problems.Add(Problem(PasswordResetTokenCheck, Notice, "A password reset token is configured. Remove the " +
					Security.PasswordReset.TokenVariable + " environment variable once you no longer need it"));
			}

			foreach (var folder in aFolders)
			{
				string name = folder.Key.ToLowerInvariant();
				// XG fills both folders at start and never takes an empty one
				string path = folder.Value;
				bool exists;
				if (!FolderProbe.TryLook("health:" + path, () => Directory.Exists(path), out exists))
				{
					problems.Add(Problem(FolderCheck, Error, "The " + name + " " + path + " does not answer"));
				}
				else if (!exists)
				{
					problems.Add(Problem(FolderCheck, Error, "The " + name + " " + path + " does not exist"));
				}
			}

			// Minimum Free Space, as the last check found it: the message stays the same while paused,
			// so Connect tells it once
			string paused = XG.Business.Helper.FreeSpace.PausedMessage;
			if (paused != null)
			{
				problems.Add(Problem(FreeSpaceCheck, Warning, paused));
			}

			return problems;
		}

		static HealthResource Problem(string aSource, string aType, string aMessage)
		{
			return new HealthResource { Source = aSource, Type = aType, Message = aMessage };
		}

		static string Names(IEnumerable<Server> aServers)
		{
			return string.Join(", ", aServers.Select(s => s.ErrorCode == SocketErrorCode.None ? s.Name : s.Name + " (" + CamelCase(s.ErrorCode.ToString()) + ")"));
		}

		static string CamelCase(string aName)
		{
			return aName.Length == 0 ? aName : char.ToLowerInvariant(aName[0]) + aName.Substring(1);
		}

		/// <summary>
		/// The IRC numerics a server refuses a join with, in words.
		/// </summary>
		/// <summary>
		/// What a connection is told: one item per check, as Sonarr's, with its level and messages. A
		/// notice is no issue to tell a connection of, as in Sonarr.
		/// </summary>
		public static List<KeyValuePair<string, System.Tuple<string, string>>> ForConnect(IEnumerable<HealthResource> aProblems)
		{
			return aProblems.Where(p => p.Type != Notice).GroupBy(p => p.Source).Select(g => new KeyValuePair<string, System.Tuple<string, string>>(g.Key,
				System.Tuple.Create(g.Any(p => p.Type == Error) ? Connect.HealthLevels.Error : Connect.HealthLevels.Warning, string.Join(" ", g.Select(p => p.Message))))).ToList();
		}

		public static string JoinError(int aReplyCode)
		{
			switch (aReplyCode)
			{
				// the codes XdccClient keeps as a channel's error
				case 405: return "too many channels";
				case 451: return "not registered yet";
				case 471: return "the channel is full";
				case 473: return "invite only";
				case 474: return "banned";
				case 477: return "needs a registered nick";
				case 485: return "needs special rights";
				default: return "IRC error " + aReplyCode;
			}
		}
	}
}
