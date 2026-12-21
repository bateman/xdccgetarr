//
//  NetworkPolicy.cs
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
using System.Net.Sockets;

namespace XG.Plugin.Webserver.Security
{
	/// <summary>
	/// How a browser logs in, as in Sonarr: the login page (Forms), the browser's own password
	/// prompt (Basic), or not at all, because a proxy in front of XG does it (External).
	/// </summary>
	public enum AuthenticationMethod
	{
		Forms,
		Basic,
		External
	}

	/// <summary>
	/// Which requests need the login, as in Sonarr: all, all but those from a local address, or all
	/// but those from the host itself.
	/// </summary>
	public enum AuthenticationRequired
	{
		Enabled,
		DisabledForLocalAddresses,
		DisabledForLocalhost
	}

	/// <summary>
	/// What a request asks for.
	/// </summary>
	public enum RouteKind
	{
		/// <summary>the pages and files of the web interface</summary>
		Ui,
		/// <summary>the web API v1 below /api/v1</summary>
		V1,
		/// <summary>the messages hub below /signalr</summary>
		Hub,
		/// <summary>the SABnzbd and Newznab APIs, which take their API key only</summary>
		Compat
	}

	public enum Verdict
	{
		/// <summary>401 with WWW-Authenticate Basic: no credentials yet</summary>
		Challenge,
		/// <summary>401 with WWW-Authenticate Basic, after the delay of a wrong password</summary>
		WrongPassword,
		/// <summary>no login needed: a local address when it is not required there, External, or the right Basic password</summary>
		Authenticated,
		/// <summary>the route's own check decides: the cookie (v1, hub), none (the UI's files), the API key (compat)</summary>
		Login
	}

	/// <summary>
	/// Who sent a request: the TCP peer, and the client XG decides for, which is the peer itself
	/// unless trusted proxies named it in X-Forwarded-For.
	/// </summary>
	public sealed class Caller
	{
		public Caller(IPAddress aPeer, IPAddress aClient, bool aForwarded, bool aKnown, string aClientText)
		{
			Peer = aPeer;
			Client = aClient;
			Forwarded = aForwarded;
			Known = aKnown;
			ClientText = aClientText ?? (aClient != null ? aClient.ToString() : "unknown");
		}

		public static Caller Direct(IPAddress aPeer)
		{
			var peer = IpNetwork.Normalize(aPeer);
			return new Caller(peer, peer, false, peer != null, null);
		}

		/// <summary>the address of the TCP connection; null when the host does not know it</summary>
		public IPAddress Peer { get; private set; }

		/// <summary>the client the decision is for: the peer, or the left-most address the trusted proxies vouched for</summary>
		public IPAddress Client { get; private set; }

		/// <summary>whether the client is from X-Forwarded-For</summary>
		public bool Forwarded { get; private set; }

		/// <summary>
		/// Whether XG knows the client for sure: no entry of X-Forwarded-For is left that no trusted
		/// proxy vouched for. Only then may the login be skipped for a local address (Sonarr's
		/// IsClientAddressKnown).
		/// </summary>
		public bool Known { get; private set; }

		/// <summary>the client as the log and the interface show it</summary>
		public string ClientText { get; private set; }

		public override string ToString()
		{
			return Forwarded ? ClientText + " via " + Peer : ClientText;
		}
	}

	/// <summary>
	/// Who may skip XG's login, as Sonarr decides it. The client is found as ASP.NET's
	/// ForwardedHeaders middleware does: from the TCP peer, each entry of X-Forwarded-For from the
	/// right is taken while the address before it is a known proxy (the host itself, or one of the
	/// Trusted Networks); the client is known when every entry was taken. A known client of a local
	/// address (or of the host itself) skips the login when it is not required there. Without the
	/// web server, to be testable. Immutable: a change of the settings makes a new one.
	/// </summary>
	public sealed class NetworkPolicy
	{
		public const string ForwardedForHeader = "X-Forwarded-For";

		// ASP.NET's KnownProxies and KnownNetworks, which Sonarr adds the Trusted Networks to
		static readonly IpNetwork[] DefaultProxies = { IpNetwork.Parse("127.0.0.0/8"), IpNetwork.Parse("::1/128") };

		static readonly IpNetwork Cgnat = IpNetwork.Parse("100.64.0.0/10");

		/// <summary>Forms login, required for every request, no proxy trusted, any host</summary>
		public static readonly NetworkPolicy Default = new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, new IpNetwork[0]);

		/// <param name="aTrusted">the networks of the reverse proxies whose X-Forwarded-For is believed</param>
		/// <param name="aAllowedHosts">hosts as AllowedHosts.Normalize makes them</param>
		public NetworkPolicy(AuthenticationMethod aMethod, AuthenticationRequired aRequired, IEnumerable<IpNetwork> aTrusted,
			IEnumerable<string> aAllowedHosts = null, bool aTrustCgnat = false)
		{
			Method = aMethod;
			Required = aRequired;
			TrustedNetworks = (aTrusted ?? new IpNetwork[0]).ToList().AsReadOnly();
			AllowedHosts = (aAllowedHosts ?? new string[0]).ToList().AsReadOnly();
			TrustCgnatIpAddresses = aTrustCgnat;
		}

		public AuthenticationMethod Method { get; private set; }
		public AuthenticationRequired Required { get; private set; }

		/// <summary>the networks of the reverse proxies whose X-Forwarded-For is believed</summary>
		public IList<IpNetwork> TrustedNetworks { get; private set; }

		/// <summary>the hosts XG answers under, as AllowedHosts.Normalize makes them; empty or * for any host</summary>
		public IList<string> AllowedHosts { get; private set; }

		/// <summary>whether 100.64.0.0/10 counts as a local address too</summary>
		public bool TrustCgnatIpAddresses { get; private set; }

		/// <summary>whether XG answers a request with this Host header</summary>
		public bool IsAllowedHost(string aHost)
		{
			return Security.AllowedHosts.Allows(AllowedHosts, aHost);
		}

		/// <summary>whether X-Forwarded-For from aAddress is believed: the host itself, or a Trusted Network</summary>
		public bool IsKnownProxy(IPAddress aAddress)
		{
			var address = IpNetwork.Normalize(aAddress);
			return address != null && (DefaultProxies.Any(n => n.Contains(address)) || TrustedNetworks.Any(n => n.Contains(address)));
		}

		/// <summary>
		/// Servarr's IsLocalAddress: loopback, 10/8, 172.16/12, 192.168/16, 169.254/16; for IPv6
		/// loopback, link-local, unique-local and site-local.
		/// </summary>
		public static bool IsLocalAddress(IPAddress aAddress)
		{
			var address = IpNetwork.Normalize(aAddress);
			if (address == null)
			{
				return false;
			}
			if (IPAddress.IsLoopback(address))
			{
				return true;
			}
			if (address.AddressFamily == AddressFamily.InterNetwork)
			{
				byte[] b = address.GetAddressBytes();
				return (b[0] == 169 && b[1] == 254) || b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
			}
			return address.AddressFamily == AddressFamily.InterNetworkV6 &&
				(address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal);
		}

		public static bool IsCgnatAddress(IPAddress aAddress)
		{
			var address = IpNetwork.Normalize(aAddress);
			return address != null && Cgnat.Contains(address);
		}

		/// <summary>
		/// The caller of a request from aPeer with the X-Forwarded-For header aForwardedFor (all of its
		/// values, joined by commas; null without one), as ASP.NET's ForwardedHeaders middleware
		/// without a forward limit finds it.
		/// </summary>
		public Caller Resolve(IPAddress aPeer, string aForwardedFor)
		{
			var peer = IpNetwork.Normalize(aPeer);
			var entries = (aForwardedFor ?? "").Split(',').Select(e => e.Trim()).Where(e => e.Length > 0).ToList();
			if (entries.Count == 0)
			{
				return Caller.Direct(peer);
			}
			IPAddress current = peer;
			int taken = 0;
			string unknown = null;
			// each proxy appends whom it got the request from: from the right, while the address
			// before an entry is a proxy XG believes
			for (int i = entries.Count - 1; i >= 0; i--)
			{
				if (!IsKnownProxy(current))
				{
					break;
				}
				IPAddress address;
				if (!TryParseForwarded(entries[i], out address))
				{
					unknown = Clip(entries[i]);
					break;
				}
				current = IpNetwork.Normalize(address);
				taken++;
			}
			bool known = taken == entries.Count;
			// what is left was written by someone XG does not believe: the client named there is unknown
			string text = known ? null : (unknown != null ? "unknown (" + unknown + ")" : "unknown (" + Clip(entries[entries.Count - taken - 1]) + ")") + ", from " + current;
			return new Caller(peer, current, taken > 0, known, text);
		}

		static string Clip(string aText)
		{
			string text = new string(aText.Where(c => !char.IsControl(c)).ToArray());
			return text.Length > 64 ? text.Substring(0, 64) + "…" : text;
		}

		/// <summary>
		/// An entry of X-Forwarded-For: an address, IPv4 with a port (1.2.3.4:80), IPv6 in brackets
		/// with or without one ([::1]:80) or without brackets (::1).
		/// </summary>
		public static bool TryParseForwarded(string aEntry, out IPAddress aAddress)
		{
			aAddress = null;
			string entry = (aEntry ?? "").Trim();
			if (entry.StartsWith("[", StringComparison.Ordinal))
			{
				int close = entry.IndexOf(']');
				if (close < 0)
				{
					return false;
				}
				string rest = entry.Substring(close + 1);
				if (rest.Length > 0 && !IsPort(rest))
				{
					return false;
				}
				entry = entry.Substring(1, close - 1);
				return entry.Contains(":") && IpNetwork.TryParseAddress(entry, out aAddress);
			}
			int colon = entry.IndexOf(':');
			if (colon >= 0 && colon == entry.LastIndexOf(':'))
			{
				// IPv4 with a port
				if (!IsPort(entry.Substring(colon)))
				{
					return false;
				}
				entry = entry.Substring(0, colon);
			}
			return IpNetwork.TryParseAddress(entry, out aAddress);
		}

		static bool IsPort(string aText)
		{
			return aText.Length >= 2 && aText.Length <= 6 && aText[0] == ':' && aText.Skip(1).All(c => c >= '0' && c <= '9');
		}

		/// <summary>
		/// Whether the caller needs no login: External always; a known client of a local address
		/// (100.64.0.0/10 too when trusted), or of the host itself, when the login is not required there.
		/// </summary>
		public bool LoginBypassed(Caller aCaller)
		{
			if (Method == AuthenticationMethod.External)
			{
				return true;
			}
			if (aCaller == null || !aCaller.Known || aCaller.Client == null)
			{
				return false;
			}
			switch (Required)
			{
				case AuthenticationRequired.DisabledForLocalAddresses:
					return IsLocalAddress(aCaller.Client) || (TrustCgnatIpAddresses && IsCgnatAddress(aCaller.Client));
				case AuthenticationRequired.DisabledForLocalhost:
					return IPAddress.IsLoopback(aCaller.Client);
				default:
					return false;
			}
		}

		/// <summary>
		/// What a request of aKind from aCaller gets.
		/// </summary>
		/// <param name="aBasicPasswordOk">for Basic: whether the password of its Authorization header is right, null without one</param>
		public Verdict Decide(RouteKind aKind, Caller aCaller, bool? aBasicPasswordOk)
		{
			// Prowlarr, Sonarr and Radarr: their API key, from anywhere, whatever the login
			if (aKind == RouteKind.Compat)
			{
				return Verdict.Login;
			}
			if (LoginBypassed(aCaller))
			{
				return Verdict.Authenticated;
			}
			if (Method == AuthenticationMethod.Basic)
			{
				if (aBasicPasswordOk == null)
				{
					return Verdict.Challenge;
				}
				return aBasicPasswordOk.Value ? Verdict.Authenticated : Verdict.WrongPassword;
			}
			return Verdict.Login;
		}
	}
}
