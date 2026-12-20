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

using NUnit.Framework;
using XG.Plugin.Webserver.SignalR.Hub;
using XG.Plugin.Webserver.SignalR.Hub.Model;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// What the old hubs push after a password change.
	/// </summary>
	[TestFixture]
	public class HubAudienceTest
	{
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
	}
}
