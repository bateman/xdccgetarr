//
//  SavedSearchesTest.cs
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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Model.Domain;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class SavedSearchesTest
	{
		static List<string> Read(string aJson, bool aNameRequired, out string aName, out Int64? aSize)
		{
			var errors = new List<string>();
			SavedSearches.Read((JObject)Json.Parse(aJson), aNameRequired, errors, out aName, out aSize);
			return errors;
		}

		[Test]
		public void ReadsTermAndSize()
		{
			string name;
			Int64? size;
			CollectionAssert.IsEmpty(Read("{\"name\":\" alice 1080p \",\"size\":734003200}", true, out name, out size));
			Assert.AreEqual("alice 1080p", name);
			Assert.AreEqual(734003200, size);

			// a PUT may change one of them only
			CollectionAssert.IsEmpty(Read("{\"size\":0}", false, out name, out size));
			Assert.IsNull(name);
			Assert.AreEqual(0, size);
			CollectionAssert.IsEmpty(Read("{\"name\":\"alice\"}", false, out name, out size));
			Assert.IsNull(size);
		}

		[Test]
		public void RefusesWhatIsWrong()
		{
			string name;
			Int64? size;
			foreach (var body in new[]
			{
				"{}",
				"{\"name\":\"\"}",
				"{\"name\":\"   \"}",
				"{\"name\":5}",
				"{\"name\":\"alice\\r\\nQUIT\"}",
				"{\"name\":\"" + new string('a', SavedSearches.MaxNameLength + 1) + "\"}",
				"{\"name\":\"alice\",\"size\":-1}",
				"{\"name\":\"alice\",\"size\":\"1\"}",
				"{\"name\":\"alice\",\"size\":1.5}"
			})
			{
				Assert.IsNotEmpty(Read(body, true, out name, out size), body);
			}
			Assert.AreEqual(new[] { "name or size is required" }, Read("{}", false, out name, out size).ToArray());
			Assert.AreEqual(new[] { "name must not be empty" }, Read("{\"name\":\" \"}", false, out name, out size).ToArray());
		}

		[Test]
		public void AddsASearchOnce()
		{
			var searches = new Searches();
			bool created;
			var search = SavedSearches.Add(searches, "alice", 100, out created);
			Assert.IsTrue(created);
			Assert.AreEqual("alice", search.Name);
			Assert.AreEqual(100, search.Size);

			Assert.AreSame(search, SavedSearches.Add(searches, "alice", 100, out created));
			Assert.IsFalse(created);
			// another size is another search
			Assert.AreNotSame(search, SavedSearches.Add(searches, "alice", 0, out created));
			Assert.IsTrue(created);
			Assert.AreEqual(2, searches.All.Count());
		}

		[Test]
		public void UpdatesTermAndSize()
		{
			var searches = new Searches();
			bool created;
			var alice = SavedSearches.Add(searches, "alice", 0, out created);
			var bob = SavedSearches.Add(searches, "bob", 0, out created);
			var changed = new List<string>();
			alice.OnChanged += (sender, e) => changed.AddRange(e.Value2);

			Assert.IsNull(SavedSearches.Update(searches, alice, "alice 1080p", null));
			Assert.AreEqual("alice 1080p", alice.Name);
			Assert.AreEqual(0, alice.Size);
			// committed: the messages hub tells the clients
			CollectionAssert.Contains(changed, "Name");

			Assert.IsNull(SavedSearches.Update(searches, alice, null, 500));
			Assert.AreEqual("alice 1080p", alice.Name);
			Assert.AreEqual(500, alice.Size);
			// unchanged is no error
			Assert.IsNull(SavedSearches.Update(searches, alice, "alice 1080p", 500));

			// not into another one
			Assert.AreEqual("There is a saved search with this term and size already", SavedSearches.Update(searches, bob, "alice 1080p", 500));
			Assert.AreEqual("bob", bob.Name);
			Assert.AreEqual(0, bob.Size);
		}
	}
}
