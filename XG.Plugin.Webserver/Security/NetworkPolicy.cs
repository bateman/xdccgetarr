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
	/// Whether a client in the trusted networks needs the login.
	/// </summary>
	public enum AuthenticationRequired
	{
		Enabled,
		DisabledForTrustedNetworks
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
		/// <summary>403: the client is not in the allowed networks</summary>
		Forbidden,
		/// <summary>401 with WWW-Authenticate Basic: no credentials yet</summary>
		Challenge,
		/// <summary>401 with WWW-Authenticate Basic, after the delay of a wrong password</summary>
		WrongPassword,
		/// <summary>no login needed: a trusted network, External, or the right Basic password</summary>
		Authenticated,
		/// <summary>the route's own check decides: the cookie (v1, hub), none (the UI's files), the API key (compat)</summary>
		Login
	}

	/// <summary>
	/// Who sent a request: the TCP peer, and the client XG decides for, which is the peer itself
	/// unless the peer is a trusted proxy that named the client in X-Forwarded-For.
	/// </summary>
	public sealed class Caller
	{
		public Caller(IPAddress aPeer, IPAddress aClient, bool aForwarded, string aClientText)
		{
			Peer = aPeer;
			Client = aClient;
			Forwarded = aForwarded;
			ClientText = aClientText ?? (aClient != null ? aClient.ToString() : "unknown");
		}

		public static Caller Direct(IPAddress aPeer)
		{
			var peer = IpNetwork.Normalize(aPeer);
			return new Caller(peer, peer, false, null);
		}

		/// <summary>the address of the TCP connection; null when the host does not know it</summary>
		public IPAddress Peer { get; private set; }

		/// <summary>
		/// Whether the request named XG by an address, localhost, a name without dots or one of the
		/// Trusted Host Names (its Host header). A page of any site can have its own name point at XG
		/// (DNS rebinding): it is then of the same origin as itself, sends X-Requested-With and passes
		/// the hub's origin check, so only the login stops it. The trusted networks skip the login for
		/// such names only.
		/// </summary>
		public bool LocalHostName { get; set; } = true;

		/// <summary>
		/// Whether aHost (a Host header, with or without a port) is an IP address, localhost or a name
		/// without dots.
		/// </summary>
		public static bool IsLocalHostName(string aHost)
		{
			if (string.IsNullOrWhiteSpace(aHost))
			{
				return false;
			}
			string host = aHost.Trim();
			if (host.StartsWith("[", StringComparison.Ordinal))
			{
				int end = host.IndexOf(']');
				IPAddress v6;
				return end > 0 && IPAddress.TryParse(host.Substring(1, end - 1), out v6);
			}
			int colon = host.LastIndexOf(':');
			if (colon >= 0)
			{
				host = host.Substring(0, colon);
			}
			host = host.TrimEnd('.');
			if (host.Length == 0)
			{
				return false;
			}
			IPAddress address;
			if (IpNetwork.TryParseAddress(host, out address))
			{
				return true;
			}
			return host.IndexOf('.') < 0 || host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
				host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>the client the decision is for; null for an entry of X-Forwarded-For that is no address</summary>
		public IPAddress Client { get; private set; }

		/// <summary>whether the client is from X-Forwarded-For</summary>
		public bool Forwarded { get; private set; }

		/// <summary>the client as the log and the interface show it</summary>
		public string ClientText { get; private set; }

		public override string ToString()
		{
			return Forwarded ? ClientText + " via " + Peer : ClientText;
		}
	}

	/// <summary>
	/// What XG's web server lets a request do, by the networks it comes from: the allowed networks
	/// (empty for all) get an answer at all, the trusted ones may skip the login. Decided by the TCP
	/// peer; X-Forwarded-For is read only when the peer itself is trusted, and then the client is the
	/// right-most address of it that is not trusted (the left-most when all are): what is left of
	/// that the client wrote itself. Without the web server, to be testable. Immutable: a change of
	/// the settings makes a new one.
	/// </summary>
	public sealed class NetworkPolicy
	{
		public const string ForwardedForHeader = "X-Forwarded-For";

		public static readonly string[] DefaultTrustedNetworks =
		{
			"10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8", "::1/128", "fc00::/7", "fe80::/10"
		};

		/// <summary>Forms login, required everywhere, the private networks trusted, every network allowed</summary>
		public static readonly NetworkPolicy Default = new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled,
			DefaultTrustedNetworks.Select(IpNetwork.Parse), new IpNetwork[0]);

		/// <param name="aTrustedHostNames">names as HostName.Normalize makes them</param>
		public NetworkPolicy(AuthenticationMethod aMethod, AuthenticationRequired aRequired, IEnumerable<IpNetwork> aTrusted, IEnumerable<IpNetwork> aAllowed,
			IEnumerable<string> aTrustedHostNames = null, IEnumerable<string> aAllowedHosts = null)
		{
			Method = aMethod;
			Required = aRequired;
			TrustedNetworks = (aTrusted ?? new IpNetwork[0]).ToList().AsReadOnly();
			AllowedNetworks = (aAllowed ?? new IpNetwork[0]).ToList().AsReadOnly();
			TrustedHostNames = (aTrustedHostNames ?? new string[0]).ToList().AsReadOnly();
			AllowedHosts = (aAllowedHosts ?? new string[0]).ToList().AsReadOnly();
		}

		public AuthenticationMethod Method { get; private set; }
		public AuthenticationRequired Required { get; private set; }
		public IList<IpNetwork> TrustedNetworks { get; private set; }

		/// <summary>empty: every network</summary>
		public IList<IpNetwork> AllowedNetworks { get; private set; }

		/// <summary>the names besides addresses, localhost and names without dots that the trusted networks skip the login for</summary>
		public IList<string> TrustedHostNames { get; private set; }

		/// <summary>the hosts XG answers under, as AllowedHosts.Normalize makes them; empty: any host</summary>
		public IList<string> AllowedHosts { get; private set; }

		/// <summary>whether XG answers a request with this Host header</summary>
		public bool IsAllowedHost(string aHost)
		{
			return Security.AllowedHosts.Allows(AllowedHosts, aHost);
		}

		/// <summary>
		/// Whether aHost (a Host header, with or without a port) is one of the Trusted Host Names:
		/// the same name in any case, with or without a trailing dot.
		/// </summary>
		public bool IsTrustedHostName(string aHost)
		{
			string name = HostName.OfHost(aHost);
			return name != null && TrustedHostNames.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>
		/// Whether the trusted networks may skip the login under aHost: Caller.LocalHostName.
		/// </summary>
		public bool IsLocalHostName(string aHost)
		{
			return Caller.IsLocalHostName(aHost) || IsTrustedHostName(aHost);
		}

		public bool IsTrusted(IPAddress aAddress)
		{
			return aAddress != null && TrustedNetworks.Any(n => n.Contains(aAddress));
		}

		bool InAllowed(IPAddress aAddress)
		{
			return aAddress != null && AllowedNetworks.Any(n => n.Contains(aAddress));
		}

		/// <summary>
		/// The caller of a request from aPeer with the X-Forwarded-For header aForwardedFor (all of its
		/// values, joined by commas; null without one).
		/// </summary>
		public Caller Resolve(IPAddress aPeer, string aForwardedFor)
		{
			var peer = IpNetwork.Normalize(aPeer);
			// a client that is not trusted could write anything in the header
			if (!IsTrusted(peer) || string.IsNullOrWhiteSpace(aForwardedFor))
			{
				return Caller.Direct(peer);
			}
			var entries = aForwardedFor.Split(',').Select(e => e.Trim()).Where(e => e.Length > 0).ToList();
			if (entries.Count == 0)
			{
				return Caller.Direct(peer);
			}
			IPAddress client = null;
			// each proxy appends whom it got the request from: from the right, the entries the
			// trusted proxies wrote, until the first that is not one of them
			for (int i = entries.Count - 1; i >= 0; i--)
			{
				IPAddress address;
				if (!TryParseForwarded(entries[i], out address))
				{
					// no address: a client nobody knows, neither trusted nor allowed
					return new Caller(peer, null, true, "unknown (" + Clip(entries[i]) + ")");
				}
				client = address;
				if (!IsTrusted(address))
				{
					break;
				}
			}
			return new Caller(peer, client, true, null);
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
		/// Whether the caller may get any answer: every network when the list is empty, else the
		/// peer and the client must both be in it (a trusted host that is not allowed can not get
		/// in by naming an allowed client).
		/// </summary>
		public bool IsAllowed(Caller aCaller)
		{
			if (AllowedNetworks.Count == 0)
			{
				return true;
			}
			return InAllowed(aCaller.Peer) && InAllowed(aCaller.Client);
		}

		/// <summary>
		/// Whether the caller needs no login: External always, a client of the trusted networks
		/// when the login is not required there.
		/// </summary>
		public bool LoginBypassed(Caller aCaller)
		{
			return Method == AuthenticationMethod.External ||
				(Required == AuthenticationRequired.DisabledForTrustedNetworks && aCaller.LocalHostName && IsTrusted(aCaller.Peer) && IsTrusted(aCaller.Client));
		}

		/// <summary>
		/// What a request of aKind from aCaller gets.
		/// </summary>
		/// <param name="aBasicPasswordOk">for Basic: whether the password of its Authorization header is right, null without one</param>
		public Verdict Decide(RouteKind aKind, Caller aCaller, bool? aBasicPasswordOk)
		{
			if (!IsAllowed(aCaller))
			{
				return Verdict.Forbidden;
			}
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
