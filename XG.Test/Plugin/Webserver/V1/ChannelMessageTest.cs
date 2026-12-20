//
//  ChannelMessageTest.cs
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
using XG.Model.Domain;
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class ChannelMessageTest
	{
		static string Read(string aJson, List<string> aErrors, out bool aHas)
		{
			return ChannelMessage.Read((JObject)Json.Parse(aJson), aErrors, out aHas);
		}

		[Test]
		public void ReadsTheMessageAsItIs()
		{
			var errors = new List<string>();
			bool has;
			Assert.AreEqual("!list  please", Read("{\"messageAfterConnect\":\"!list  please\"}", errors, out has));
			Assert.IsTrue(has);
			// accents and emoji count in bytes
			Assert.AreEqual("ciao à tutti", Read("{\"messageAfterConnect\":\"ciao à tutti\"}", errors, out has));
			CollectionAssert.IsEmpty(errors);

			// empty clears it
			Assert.IsNull(Read("{\"messageAfterConnect\":\"\"}", errors, out has));
			Assert.IsTrue(has);
			Assert.IsNull(Read("{\"messageAfterConnect\":\"   \"}", errors, out has));
			Assert.IsTrue(has);
			// missing or null keeps it
			Assert.IsNull(Read("{}", errors, out has));
			Assert.IsFalse(has);
			Assert.IsNull(Read("{\"messageAfterConnect\":null}", errors, out has));
			Assert.IsFalse(has);
			CollectionAssert.IsEmpty(errors);
		}

		[Test]
		public void RefusesALineBreakControlCharactersAndALongLine()
		{
			foreach (string body in new[]
			{
				"{\"messageAfterConnect\":\"hi\\r\\nPRIVMSG NickServ :IDENTIFY secret\"}",
				"{\"messageAfterConnect\":\"hi\\nQUIT\"}",
				"{\"messageAfterConnect\":\"hi\\rQUIT\"}",
				// CTCP and the colours of mIRC
				"{\"messageAfterConnect\":\"\\u0001VERSION\\u0001\"}",
				"{\"messageAfterConnect\":\"\\u0003" + "4red\"}",
				"{\"messageAfterConnect\":\"\\u0085next line\"}",
				"{\"messageAfterConnect\":5}",
				"{\"messageAfterConnect\":\"" + new string('a', ChannelMessage.MaxBytes + 1) + "\"}",
				// 200 characters, 400 bytes and one more
				"{\"messageAfterConnect\":\"" + new string('à', ChannelMessage.MaxBytes / 2) + "a\"}"
			})
			{
				var errors = new List<string>();
				bool has;
				Assert.IsNull(Read(body, errors, out has), body);
				Assert.IsNotEmpty(errors, body);
			}

			var ok = new List<string>();
			bool present;
			Assert.IsNotNull(Read("{\"messageAfterConnect\":\"" + new string('a', ChannelMessage.MaxBytes) + "\"}", ok, out present));
			Assert.IsNotNull(Read("{\"messageAfterConnect\":\"" + new string('à', ChannelMessage.MaxBytes / 2) + "\"}", ok, out present));
			CollectionAssert.IsEmpty(ok);
		}

		[Test]
		public void TheChannelResourceHasIt()
		{
			var channel = new Channel { Name = "#test", MessageAfterConnect = "!list" };
			Assert.AreEqual("!list", Map.Channel(channel).MessageAfterConnect);
			StringAssert.Contains("\"messageAfterConnect\":\"!list\"", Json.Serialize(Map.Channel(channel)));
			channel.MessageAfterConnect = " ";
			Assert.IsNull(Map.Channel(channel).MessageAfterConnect);
		}
	}
}
