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

using System.Collections.Generic;
using System.Linq;

namespace XG.Model.Domain
{
	public class Notifications : AObjects
	{
		public IEnumerable<Notification> All
		{
			get { return base.Children.Cast<Notification>(); }
		}

		/// <summary>
		/// The events kept: each holds its packet or bot, and with it the bot's packets, in memory.
		/// </summary>
		public const int Max = 1000;

		/// <summary>
		/// Adds an event and removes the oldest ones beyond <see cref="Max"/>.
		/// </summary>
		public bool Add(Notification aObject)
		{
			bool result = base.Add(aObject);
			while (ChildCount > Max)
			{
				// children are kept in the order they were added
				if (!base.Remove(FindChild(child => true)))
				{
					break;
				}
			}
			return result;
		}

		public bool Remove(Notification aObject)
		{
			return base.Remove(aObject);
		}

		protected override bool DuplicateChildExists(AObject aObject)
		{
			return false;
		}
	}
}
