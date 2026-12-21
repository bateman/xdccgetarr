//
//  HubAudienceTest.cs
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
using System.Net;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.Security;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// What the messages hub pushes after a password change: SignalR checks the cookie only on a connect
	/// and on a call, so a connection of the old password must not get any more (a new API key, for one).
	/// </summary>
	[TestFixture]
	public class HubAudienceTest
	{
		class Recorder : MessageForwarder
		{
			public readonly List<string> Sent = new List<string>();
			public readonly List<string> Closed = new List<string>();
			public string Hash;

			public List<string> Check()
			{
				return Audience();
			}

			protected override void Close(IList<string> aConnectionIds)
			{
				Closed.AddRange(aConnectionIds);
				base.Close(aConnectionIds);
			}

			protected override bool IsLoggedIn(string aCookie)
			{
				return aCookie != null && aCookie == Hash;
			}

			public void SendApiKey()
			{
				Send(new Message { Name = "apikey", Action = "added", Resource = new JObject { { "key", "secret" } } });
			}

			protected override void Deliver(IList<string> aConnectionIds, string aName, JObject aMessage)
			{
				Sent.Add(string.Join(",", aConnectionIds));
			}
		}

		[Test]
		public void TheMessagesGoToTheConnectionsOfThePasswordXgHasNow()
		{
			var forwarder = new Recorder();
			MessagesHub.Logins["before"] = new HubLogin("old", null);
			MessagesHub.Logins["none"] = new HubLogin(null, null);
			try
			{
				forwarder.Hash = "old";
				forwarder.SendApiKey();
				// the password changed: the connection of the old one gets nothing, until one logs in again
				forwarder.Hash = "new";
				forwarder.SendApiKey();
				MessagesHub.Logins["after"] = new HubLogin("new", null);
				forwarder.SendApiKey();

				CollectionAssert.AreEqual(new[] { "before", "after" }, forwarder.Sent);
			}
			finally
			{
				HubLogin login;
				foreach (string id in new[] { "before", "none", "after" })
				{
					MessagesHub.Logins.TryRemove(id, out login);
				}
			}
		}

		[Test]
		public void AConnectionWhoseTicketEndedIsClosed()
		{
			// a ticket expired, logged out or of an old password: the connection is closed, and the
			// client connects again, with the cookie it has now
			var forwarder = new Recorder { Hash = "ticket" };
			MessagesHub.Logins["going-on"] = new HubLogin("ticket", null);
			MessagesHub.Logins["ended"] = new HubLogin("expired", null);
			try
			{
				CollectionAssert.AreEqual(new[] { "going-on" }, forwarder.Check());
				CollectionAssert.AreEqual(new[] { "ended" }, forwarder.Closed);
				Assert.IsFalse(MessagesHub.Logins.ContainsKey("ended"), "closed once");
				Assert.IsTrue(MessagesHub.Logins.ContainsKey("going-on"));
				forwarder.Check();
				CollectionAssert.AreEqual(new[] { "ended" }, forwarder.Closed);
			}
			finally
			{
				HubLogin login;
				foreach (string id in new[] { "going-on", "ended" })
				{
					MessagesHub.Logins.TryRemove(id, out login);
				}
			}
		}

		static KeyValuePair<string, HubLogin> Connection(string aId, string aCookie, string aPeer, string aForwardedFor = null)
		{
			return new KeyValuePair<string, HubLogin>(aId, new HubLogin(aCookie, IPAddress.Parse(aPeer), aForwardedFor));
		}

		[Test]
		public void AProxyTakenOutOfTheTrustedNetworksNoLongerVouchesForAnOpenConnection()
		{
			// connected through the proxy while it was trusted, without a cookie
			var connections = new[] { Connection("proxied", null, "172.18.0.2", "192.168.1.9") };
			var trusted = new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, new[] { IpNetwork.Parse("172.18.0.0/16") });
			CollectionAssert.AreEqual(new[] { "proxied" }, HubAudience.Current(connections, aCookie => aCookie == "hash", trusted));
			var untrusted = new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, null);
			CollectionAssert.IsEmpty(HubAudience.Current(connections, aCookie => aCookie == "hash", untrusted));
		}

		[Test]
		public void TheMessagesFollowTheSecuritySettingsXgHasNow()
		{
			var connections = new[]
			{
				Connection("lan-cookie", "hash", "192.168.1.5"),
				Connection("lan-bypass", null, "192.168.1.6"),
				Connection("remote-cookie", "hash", "203.0.113.5"),
				Connection("remote-none", null, "203.0.113.6")
			};
			var required = new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.Enabled, null);
			CollectionAssert.AreEqual(new[] { "lan-cookie", "remote-cookie" }, HubAudience.Current(connections, aCookie => aCookie == "hash", required));

			// no login from local addresses: their connections without a cookie too
			var bypass = new NetworkPolicy(AuthenticationMethod.Forms, AuthenticationRequired.DisabledForLocalAddresses, null);
			CollectionAssert.AreEqual(new[] { "lan-cookie", "lan-bypass", "remote-cookie" }, HubAudience.Current(connections, aCookie => aCookie == "hash", bypass));

			// External: everyone allowed
			var external = new NetworkPolicy(AuthenticationMethod.External, AuthenticationRequired.Enabled, null);
			Assert.AreEqual(4, HubAudience.Current(connections, aCookie => aCookie == "other", external).Count);
		}
	}
}
