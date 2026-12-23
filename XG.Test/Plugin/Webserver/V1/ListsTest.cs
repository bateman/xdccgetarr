//
//  ListsTest.cs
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


using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class ListsTest
	{
		[Test]
		public void ParseChoice()
		{
			string choice;
			Assert.IsNull(Paging.ParseChoice("sortKey", null, "completed", Lists.HistorySortKeys, out choice));
			Assert.AreEqual("completed", choice);
			Assert.IsNull(Paging.ParseChoice("sortKey", " size ", "completed", Lists.HistorySortKeys, out choice));
			Assert.AreEqual("size", choice);
			Assert.IsNull(Paging.ParseChoice("sortDirection", "ascending", Paging.Descending, Lists.SortDirections, out choice));
			Assert.AreEqual("ascending", choice);

			Assert.AreEqual("sortKey must be one of completed, name, client, bot, network, size, duration", Paging.ParseChoice("sortKey", "time", "completed", Lists.HistorySortKeys, out choice));
			Assert.AreEqual("sortDirection must be one of ascending, descending", Paging.ParseChoice("sortDirection", "up", Paging.Descending, Lists.SortDirections, out choice));
			Assert.AreEqual("filter must be one of all, completed, failed, manual", Paging.ParseChoice("filter", "active", Lists.All, Lists.HistoryFilters, out choice));
			Assert.AreEqual("level must be one of all, info, warning, error", Paging.ParseChoice("level", "debug", Lists.All, Lists.NotificationLevels, out choice));
			// the words are the API's, in its case
			Assert.IsNotNull(Paging.ParseChoice("filter", "Failed", Lists.All, Lists.HistoryFilters, out choice));
		}

		[Test]
		public void EveryTypeHasALevel()
		{
			foreach (Notification.Types type in Enum.GetValues(typeof(Notification.Types)))
			{
				CollectionAssert.Contains(new[] { Lists.Info, Lists.Warning, Lists.Error, Lists.Debug }, Lists.Level(type), type.ToString());
			}
			Assert.AreEqual(Lists.Info, Lists.Level(Notification.Types.PacketCompleted));
			Assert.AreEqual(Lists.Warning, Lists.Level(Notification.Types.PacketIncomplete));
			Assert.AreEqual(Lists.Error, Lists.Level(Notification.Types.ChannelBanned));
			Assert.AreEqual(Lists.Debug, Lists.Level(Notification.Types.ChannelParted));
			Assert.AreEqual("error", Map.Notification(new Notification(Notification.Types.BotConnectFailed, null)).Level);
		}

		[Test]
		public void NotificationsByLevelAndTime()
		{
			var completed = new Notification(Notification.Types.PacketCompleted, null);
			var parted = new Notification(Notification.Types.ChannelParted, null);
			var banned = new Notification(Notification.Types.ChannelBanned, null);
			var removed = new Notification(Notification.Types.PacketRemoved, null);
			var all = new[] { completed, parted, banned, removed };

			CollectionAssert.AreEqual(new[] { completed }, Lists.Notifications(all, true, Lists.Info).ToArray());
			CollectionAssert.AreEqual(new[] { removed }, Lists.Notifications(all, true, Lists.Warning).ToArray());
			CollectionAssert.AreEqual(new[] { banned }, Lists.Notifications(all, true, Lists.Error).ToArray());
			// a debug event only under all
			Assert.AreEqual(4, Lists.Notifications(all, true, Lists.All).Count());
			Assert.AreEqual(4, Lists.Notifications(all, true, null).Count());

			var times = Lists.Notifications(all, false, Lists.All).Select(n => n.Time).ToList();
			CollectionAssert.IsOrdered(times);
			times = Lists.Notifications(all, true, Lists.All).Select(n => n.Time).ToList();
			times.Reverse();
			CollectionAssert.IsOrdered(times);
		}

		[Test]
		public void ClearRemovesEveryNotification()
		{
			var notifications = new Notifications();
			notifications.Add(new Notification(Notification.Types.PacketCompleted, null));
			notifications.Add(new Notification(Notification.Types.ChannelBanned, null));
			Assert.AreEqual(2, Lists.Clear(notifications));
			CollectionAssert.IsEmpty(notifications.All);
			Assert.AreEqual(0, Lists.Clear(notifications));
			Assert.AreEqual(0, Lists.Clear(null));
		}
	}
}
