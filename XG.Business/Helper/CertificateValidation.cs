//
//  CertificateValidation.cs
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
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using log4net;

namespace XG.Business.Helper
{
	/// <summary>
	/// How strict the certificates of the servers XG connects to over TLS are checked, as Sonarr's
	/// Certificate Validation: all of them, all but those of servers on local addresses only, or none.
	/// </summary>
	public enum CertificateValidationType
	{
		Enabled,
		DisabledForLocalAddresses,
		Disabled
	}

	/// <summary>
	/// Sonarr's X509CertificateValidationService, for every TLS connection XG makes: xdcc.eu, the IP
	/// lookup of passive DCC, the webhooks of Settings › Connect and IRC on TLS. As in Sonarr, a valid
	/// certificate always passes, and so does any of "localhost" and "127.0.0.1" (those two names, not
	/// all of loopback). Unlike Sonarr: IRC is covered, and checks the address it connected to rather
	/// than what the name resolves to now; the setting lives in xg.config and is in effect at once; a
	/// connection whose host is unknown, a name that does not resolve or resolves to nothing count as
	/// not local (Sonarr lets an unknown sender through and fails on a DNS error); a failure is logged
	/// once an hour for each host and error, and a certificate let through by the setting once a run.
	/// Around it, also unlike Sonarr: lowering it asks for a confirmation (SecurityChange), the page's
	/// help names IRC and warns while it is Disabled, a webhook refused for its certificate says so
	/// (ConnectService), and SmartIrc4net cleans up after a refused certificate as after any failure.
	/// </summary>
	public static class CertificateValidation
	{
		static readonly ILog Log = LogManager.GetLogger(typeof(CertificateValidation));

		static readonly TimeSpan FailureLogInterval = TimeSpan.FromHours(1);

		static volatile CertificateValidationType _mode = CertificateValidationType.Enabled;

		static readonly object _lock = new object();
		static readonly Dictionary<string, DateTime> _failuresLogged = new Dictionary<string, DateTime>();
		static readonly HashSet<string> _acceptedLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>the setting in effect, for the next TLS handshake</summary>
		public static CertificateValidationType Mode
		{
			get { return _mode; }
			set { _mode = value; }
		}

		/// <summary>resolves a host name to its addresses; the tests set their own</summary>
		public static Func<string, IPAddress[]> Resolver = Dns.GetHostAddresses;

		/// <summary>the setting as the interface names it</summary>
		public static string Label(CertificateValidationType aMode)
		{
			switch (aMode)
			{
				case CertificateValidationType.DisabledForLocalAddresses:
					return "Disabled for Local Addresses";
				case CertificateValidationType.Disabled:
					return "Disabled";
				default:
					return "Enabled";
			}
		}

		/// <summary>only the names, in any case: Enum.TryParse would take "1" too</summary>
		public static bool TryParse(string aText, out CertificateValidationType aMode)
		{
			string text = (aText ?? "").Trim();
			foreach (CertificateValidationType mode in Enum.GetValues(typeof(CertificateValidationType)))
			{
				if (string.Equals(mode.ToString(), text, StringComparison.OrdinalIgnoreCase))
				{
					aMode = mode;
					return true;
				}
			}
			aMode = CertificateValidationType.Enabled;
			return false;
		}

		/// <summary>
		/// Takes the setting of xg.config; one that is none of the names is Enabled, as a mistake in
		/// xg.config never opens more.
		/// </summary>
		public static void Load(string aSetting)
		{
			CertificateValidationType mode;
			if (!TryParse(aSetting, out mode))
			{
				Log.Error("Load() CertificateValidation '" + aSetting + "' is not Enabled, DisabledForLocalAddresses or Disabled: Enabled");
			}
			Mode = mode;
			if (mode != CertificateValidationType.Enabled)
			{
				Log.Warn("Load() Certificate Validation is " + Label(mode) + " (Settings › General › Security): " +
					(mode == CertificateValidationType.Disabled ? "no certificate is checked" : "certificates of servers on local addresses are not checked"));
			}
		}

		/// <summary>
		/// For HttpWebRequest.ServerCertificateValidationCallback, whose sender is the request: the
		/// host of its URL.
		/// </summary>
		public static RemoteCertificateValidationCallback For(string aHost)
		{
			return (sender, certificate, chain, errors) => Validate(aHost, null, certificate, chain, errors);
		}

		/// <summary>
		/// For SslClientAuthenticationOptions.RemoteCertificateValidationCallback, whose sender is the
		/// SslStream; another sender is checked strictly.
		/// </summary>
		public static bool OfSslStream(object aSender, X509Certificate aCertificate, X509Chain aChain, SslPolicyErrors aErrors)
		{
			var stream = aSender as SslStream;
			return Validate(stream != null ? stream.TargetHostName : null, null, aCertificate, aChain, aErrors);
		}

		/// <summary>
		/// Whether the certificate of aHost is taken.
		/// </summary>
		/// <param name="aConnected">the address the connection goes to when it is known (IRC), else null</param>
		public static bool Validate(string aHost, IPAddress aConnected, X509Certificate aCertificate, X509Chain aChain, SslPolicyErrors aErrors)
		{
			if (aErrors == SslPolicyErrors.None)
			{
				return true;
			}
			string host = aHost ?? "";
			// Sonarr's: these two names, as written
			if (host == "localhost" || host == "127.0.0.1")
			{
				return true;
			}
			var mode = Mode;
			IPAddress[] addresses = null;
			if (host.Length > 0)
			{
				if (mode == CertificateValidationType.Disabled)
				{
					Accepted(host, mode);
					return true;
				}
				if (mode == CertificateValidationType.DisabledForLocalAddresses)
				{
					addresses = AddressesOf(host, aConnected);
					if (addresses.Length > 0 && addresses.All(IpAddresses.IsLocalAddress))
					{
						Accepted(host, mode);
						return true;
					}
				}
			}
			Failed(host.Length > 0 ? host : "an unknown host", aConnected != null ? new[] { aConnected } : addresses, aErrors, mode);
			return false;
		}

		// the connected address when known, else the literal, else what the name resolves to; nothing on a failure
		static IPAddress[] AddressesOf(string aHost, IPAddress aConnected)
		{
			if (aConnected != null)
			{
				return new[] { aConnected };
			}
			IPAddress literal;
			if (IPAddress.TryParse(aHost.Trim('[', ']'), out literal))
			{
				return new[] { literal };
			}
			try
			{
				return Resolver(aHost) ?? new IPAddress[0];
			}
			catch (Exception ex)
			{
				Log.Debug("Validate() can not resolve " + aHost + ": " + ex.Message);
				return new IPAddress[0];
			}
		}

		static void Accepted(string aHost, CertificateValidationType aMode)
		{
			lock (_lock)
			{
				if (!_acceptedLogged.Add(aHost))
				{
					return;
				}
			}
			Log.Info("Validate() the certificate of " + aHost + " is not valid; taken, as Certificate Validation is " + Label(aMode) + " (Settings › General › Security)");
		}

		static void Failed(string aHost, IPAddress[] aAddresses, SslPolicyErrors aErrors, CertificateValidationType aMode)
		{
			string message = "Certificate validation for " + aHost +
				(aAddresses != null && aAddresses.Length > 0 ? " (" + string.Join(", ", aAddresses.Select(a => a.ToString())) + ")" : "") +
				" failed: " + aErrors + "; Certificate Validation is " + Label(aMode) + " (Settings › General › Security)";
			string key = aHost + "|" + aErrors;
			var now = DateTime.UtcNow;
			bool error;
			lock (_lock)
			{
				DateTime last;
				error = !_failuresLogged.TryGetValue(key, out last) || now - last >= FailureLogInterval;
				if (error)
				{
					_failuresLogged[key] = now;
				}
			}
			if (error)
			{
				Log.Error("Validate() " + message);
			}
			else
			{
				Log.Debug("Validate() " + message);
			}
		}
	}

	/// <summary>
	/// Servarr's IsLocalAddress, for the login (NetworkPolicy) and Certificate Validation.
	/// </summary>
	public static class IpAddresses
	{
		/// <summary>
		/// Loopback, 10/8, 172.16/12, 192.168/16, 169.254/16; for IPv6 loopback, link-local,
		/// unique-local and site-local. An IPv4 address mapped to IPv6 as itself.
		/// </summary>
		public static bool IsLocalAddress(IPAddress aAddress)
		{
			if (aAddress == null)
			{
				return false;
			}
			var address = aAddress.IsIPv4MappedToIPv6 ? aAddress.MapToIPv4() : aAddress;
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
	}
}
