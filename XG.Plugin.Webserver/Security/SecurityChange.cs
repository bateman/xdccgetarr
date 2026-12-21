//
//  SecurityChange.cs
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
using System.Net;
using System.Text;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// What a change of the security settings does to the one who makes it: whatever could lock them
	/// out or opens XG wider. The web API saves such a change only once it is confirmed.
	/// </summary>
	public static class SecurityChange
	{
		/// <summary>
		/// One line for each consequence the caller must confirm; none for a change that needs no confirmation.
		/// </summary>
		/// <param name="aPeer">the TCP peer of the request that makes the change</param>
		/// <param name="aForwardedFor">its X-Forwarded-For, null without one</param>
		/// <param name="aHost">its Host header, null without one</param>
		public static List<string> Warnings(NetworkPolicy aCurrent, NetworkPolicy aNext, IPAddress aPeer, string aForwardedFor, string aHost = null)
		{
			var warnings = new List<string>();
			var now = aCurrent.Resolve(aPeer, aForwardedFor);
			var next = aNext.Resolve(aPeer, aForwardedFor);

			if (!aNext.IsAllowed(next))
			{
				warnings.Add("Your address " + next + " is not in the new Allowed Networks: XG will refuse everything it asks (403), this page included. Only editing xg.config undoes it.");
			}
			if (!aNext.AllowedHosts.SequenceEqual(aCurrent.AllowedHosts) && !aNext.IsAllowedHost(aHost))
			{
				string host = AllowedHosts.OfHost(aHost);
				warnings.Add("The host this page was opened under" + (host != null ? " (" + host + ")" : "") +
					" is not in the new Allowed Hosts: XG will answer 400 to everything under it, this page included. Only editing xg.config undoes it.");
			}
			if (aNext.Method != aCurrent.Method)
			{
				if (aNext.Method == AuthenticationMethod.External)
				{
					warnings.Add("Authentication becomes External: XG asks nobody for a password. Only safe behind a proxy that does the login, with XG reachable through that proxy only.");
				}
				else if (aNext.Method == AuthenticationMethod.Basic)
				{
					warnings.Add("Authentication becomes Basic: the browser asks for the web password in a window of its own (any user name), and there is no logout.");
				}
			}
			if (aNext.Method != AuthenticationMethod.External && aNext.Required == AuthenticationRequired.DisabledForTrustedNetworks)
			{
				if (aCurrent.Required != AuthenticationRequired.DisabledForTrustedNetworks || aCurrent.Method == AuthenticationMethod.External)
				{
					warnings.Add("Authentication is no longer required from the Trusted Networks: anyone in " + List(aNext.TrustedNetworks) + " uses XG without a password.");
					if (aNext.TrustedHostNames.Count > 0)
					{
						warnings.Add(HostNamesWarning(aNext.TrustedHostNames));
					}
				}
				else
				{
					var added = aNext.TrustedNetworks.Where(n => !aCurrent.TrustedNetworks.Contains(n)).ToList();
					if (added.Count > 0)
					{
						warnings.Add("These networks get in without a password too: " + List(added) + ".");
					}
					var addedNames = aNext.TrustedHostNames.Where(n => !aCurrent.TrustedHostNames.Contains(n)).ToList();
					if (addedNames.Count > 0)
					{
						warnings.Add(HostNamesWarning(addedNames));
					}
				}
			}
			if (aNext.IsAllowed(next) && aCurrent.LoginBypassed(now) && !aNext.LoginBypassed(next))
			{
				warnings.Add("Your address " + next + " will need the web password.");
			}
			return warnings;
		}

		static string HostNamesWarning(IEnumerable<string> aNames)
		{
			return "The login is no longer asked from the Trusted Networks under " + string.Join(", ", aNames) +
				" either: a page of any site that gets such a name pointed at XG gets in without a password from there. List only names whose DNS you control.";
		}

		static string List(IEnumerable<IpNetwork> aNetworks)
		{
			var names = aNetworks.Select(n => n.ToString()).ToList();
			return names.Count == 0 ? "no network" : string.Join(", ", names);
		}
	}

	/// <summary>
	/// The password of an Authorization: Basic header; XG has no user names, any is taken.
	/// </summary>
	public static class BasicCredentials
	{
		public const string Realm = "XDCCGetarr";

		/// <summary>the WWW-Authenticate header of a 401 in Basic mode</summary>
		public static readonly string Challenge = "Basic realm=\"" + Realm + "\"";

		/// <summary>
		/// The password, null without an Authorization header of the Basic scheme or for one that is broken.
		/// </summary>
		public static string Password(string aAuthorization)
		{
			string header = (aAuthorization ?? "").Trim();
			if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			try
			{
				string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Substring(6).Trim()));
				int colon = decoded.IndexOf(':');
				return colon < 0 ? null : decoded.Substring(colon + 1);
			}
			catch (FormatException)
			{
				return null;
			}
		}
	}
}
