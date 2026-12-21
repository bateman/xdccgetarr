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
using XG.Business.Helper;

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
					warnings.Add("Authentication becomes Basic: the browser asks for the username and the web password in a window of its own, and there is no logout.");
				}
			}
			if (aNext.Method != AuthenticationMethod.External && aNext.Required != aCurrent.Required && aNext.Required != AuthenticationRequired.Enabled &&
				(aCurrent.Required == AuthenticationRequired.Enabled || aNext.Required == AuthenticationRequired.DisabledForLocalAddresses))
			{
				warnings.Add(aNext.Required == AuthenticationRequired.DisabledForLocalAddresses
					? "Authentication is no longer required from local addresses: anyone in 10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, 169.254.0.0/16 or a local IPv6 network" +
						(aNext.TrustCgnatIpAddresses ? ", or 100.64.0.0/10," : "") + " uses XG without a password, and so does whoever a trusted proxy names as one."
					: "Authentication is no longer required from this host itself: whatever runs on it uses XG without a password.");
			}
			if (aNext.Method != AuthenticationMethod.External && aNext.Required != AuthenticationRequired.Enabled)
			{
				var added = aNext.TrustedNetworks.Where(n => !aCurrent.TrustedNetworks.Contains(n)).ToList();
				if (added.Count > 0)
				{
					warnings.Add("XG believes X-Forwarded-For from " + List(added) + " too: whoever is there can name a local address and skip the login. Add only your reverse proxy.");
				}
			}
			if (OpenToRebinding(aNext) && !OpenToRebinding(aCurrent))
			{
				warnings.Add("Any host is allowed while the login is skipped for " +
					(aNext.Required == AuthenticationRequired.DisabledForLocalhost ? "this host itself" : "local addresses") +
					": any site a browser on your network opens can point a name of its own at XG and use it without a password (DNS rebinding). Set Allowed Hosts to the names you open XG under.");
			}
			if (aCurrent.LoginBypassed(now) && !aNext.LoginBypassed(next))
			{
				warnings.Add("Your address " + next + " will need the web password.");
			}
			return warnings;
		}

		/// <summary>
		/// What lowering Certificate Validation does; raising it needs no confirmation.
		/// </summary>
		public static List<string> CertificateWarnings(CertificateValidationType aCurrent, CertificateValidationType aNext)
		{
			var warnings = new List<string>();
			if (aNext > aCurrent)
			{
				warnings.Add(aNext == CertificateValidationType.Disabled
					? "Certificate Validation becomes Disabled: no certificate is checked, so anyone between XG and xdcc.eu, an IRC server on TLS, the IP lookup or a webhook can read and change what XG sends, the NickServ password and webhook tokens included."
					: "Certificate Validation becomes Disabled for Local Addresses: certificates of servers that resolve to local addresses only are no longer checked, so anyone on your network who poses as such a server, or makes a server's name resolve to a local address, can read and change what XG sends it, the NickServ password and webhook tokens included.");
			}
			return warnings;
		}

		// the login skipped for some browsers, under any Host: only Allowed Hosts stop a page that
		// points its own name at XG
		static bool OpenToRebinding(NetworkPolicy aPolicy)
		{
			return aPolicy.Method != AuthenticationMethod.External && aPolicy.Required != AuthenticationRequired.Enabled &&
				AllowedHosts.AllowsAny(aPolicy.AllowedHosts);
		}

		static string List(IEnumerable<IpNetwork> aNetworks)
		{
			var names = aNetworks.Select(n => n.ToString()).ToList();
			return names.Count == 0 ? "no network" : string.Join(", ", names);
		}
	}

	/// <summary>
	/// The username and password of an Authorization: Basic header (RFC 7617: the first ':' ends the username).
	/// </summary>
	public static class BasicCredentials
	{
		public const string Realm = "XDCCGetarr";

		/// <summary>the WWW-Authenticate header of a 401 in Basic mode</summary>
		public static readonly string Challenge = "Basic realm=\"" + Realm + "\"";

		/// <summary>
		/// False without an Authorization header of the Basic scheme or for one that is broken.
		/// </summary>
		public static bool TryParse(string aAuthorization, out string aUsername, out string aPassword)
		{
			aUsername = aPassword = null;
			string header = (aAuthorization ?? "").Trim();
			if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			try
			{
				string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Substring(6).Trim()));
				int colon = decoded.IndexOf(':');
				if (colon < 0)
				{
					return false;
				}
				aUsername = decoded.Substring(0, colon);
				aPassword = decoded.Substring(colon + 1);
				return true;
			}
			catch (FormatException)
			{
				return false;
			}
		}
	}
}
