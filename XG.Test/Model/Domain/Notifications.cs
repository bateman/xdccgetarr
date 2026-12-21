//
//  Notifications.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
//
//  Copyright (c) 2012 Lars Formella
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

using System.Linq;
using NUnit.Framework;
using XG.Model.Domain;

namespace XG.Test.Model.Domain
{
	[TestFixture]
	public class Notifications
	{
		[Test]
		public void KeepsTheNewestEventsTest()
		{
			var notifications = new XG.Model.Domain.Notifications();
			var removed = 0;
			notifications.OnRemoved += (s, e) => removed++;
			var all = Enumerable.Range(0, 1000 + 5).Select(i => new Notification(Notification.Types.PacketRequested, new Packet { Id = i })).ToList();
			foreach (var notification in all)
			{
				Assert.IsTrue(notifications.Add(notification));
			}

			Assert.AreEqual(1000, notifications.ChildCount);
			Assert.AreEqual(5, removed);
			CollectionAssert.AreEquivalent(all.Skip(5), notifications.All);
		}
	}
}
