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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.SignalR.Hub;
using XG.Plugin.Webserver.SignalR.Hub.Model;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// What the hubs push after a password change: SignalR checks the cookie only on a connect and on
	/// a call, so a connection of the old password must not get any more (a new API key, for one).
	/// </summary>
	[TestFixture]
	public class HubAudienceTest
	{
		class Recorder : MessageForwarder
		{
			public readonly List<string> Sent = new List<string>();
			public string Hash;

			protected override string PasswordHash
			{
				get { return Hash; }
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
		public void AnOldHubClientOfAnOldPasswordGetsNothing()
		{
			var before = new Client { ConnectionId = "1", Hash = "old" };
			var after = new Client { ConnectionId = "2", Hash = "new" };
			var none = new Client { ConnectionId = "3" };

			CollectionAssert.AreEqual(new[] { before }, HubAudience.Current(new[] { before, after, none }, "old"));
			CollectionAssert.AreEqual(new[] { after }, HubAudience.Current(new[] { before, after, none }, "new"));
			CollectionAssert.IsEmpty(HubAudience.Current(new[] { none }, null));
		}

		[Test]
		public void TheMessagesGoToTheConnectionsOfThePasswordXgHasNow()
		{
			var forwarder = new Recorder();
			MessagesHub.Cookies["before"] = "old";
			MessagesHub.Cookies["none"] = null;
			try
			{
				forwarder.Hash = "old";
				forwarder.SendApiKey();
				// the password changed: the connection of the old one gets nothing, until one logs in again
				forwarder.Hash = "new";
				forwarder.SendApiKey();
				MessagesHub.Cookies["after"] = "new";
				forwarder.SendApiKey();

				CollectionAssert.AreEqual(new[] { "before", "after" }, forwarder.Sent);
			}
			finally
			{
				string cookie;
				foreach (string id in new[] { "before", "none", "after" })
				{
					MessagesHub.Cookies.TryRemove(id, out cookie);
				}
			}
		}
	}
}
