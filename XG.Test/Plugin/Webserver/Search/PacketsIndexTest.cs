//
//  PacketsIndexTest.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//
//  This program is free software; you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation; either version 2 of the License, or
//  (at your option) any later version.
//

using System.Linq;
using System.Reflection;
using Lucene.Net.Index;
using XG.Model.Domain;
using NUnit.Framework;

namespace XG.Test.Plugin.Webserver.Search
{
	/// <summary>
	/// How the index behaves as packets come and go; each test starts from a fresh index, apart from the totals of Packets.
	/// </summary>
	[TestFixture]
	public class PacketsIndexTest
	{
		Bot bot1;
		Bot bot2;

		[SetUp]
		public void SetUp()
		{
			var servers = new Servers();
			var server = new Server { Name = "test.bitpir.at" };
			servers.Add(server);
			var channel = new Channel { Name = "#test" };
			server.AddChannel(channel);

			bot1 = new Bot { Name = "[XG]TestBot1", Connected = true };
			bot2 = new Bot { Name = "[XG]TestBot2", Connected = true };
			channel.AddBot(bot1);
			channel.AddBot(bot2);

			for (int i = 1; i <= 4; i++)
			{
				bot1.AddPacket(CreatePacket(i, "Under.the.Dome.s01e0" + i + ".mkv", 100 + i));
			}
			for (int i = 1; i <= 5; i++)
			{
				bot2.AddPacket(CreatePacket(i, "Under.the.Dome.s01e0" + i + ".mkv", 200 + i));
			}

			XG.Plugin.Webserver.Search.Packets.Servers = servers;
			XG.Plugin.Webserver.Search.Packets.Initialize();
		}

		static Packet CreatePacket(int aId, string aName, int aSize)
		{
			return new Packet { Name = aName, Id = aId, Enabled = true, Size = aSize };
		}

		static XG.Plugin.Webserver.Search.Results Search(string aTerm, string aSort)
		{
			return XG.Plugin.Webserver.Search.Packets.GetResults(new XG.Model.Domain.Search { Name = aTerm, Size = 0 }, true, 0, 10, aSort, false);
		}

		[Test]
		public void HugeNameTest()
		{
			// Lucene 4 throws on a word over 32,766 UTF-8 bytes, and the sort field is the whole name as one word:
			// such a packet must not stop the index from starting
			bot1.AddPacket(CreatePacket(9, "Big.Name." + new string('a', 40000), 109));
			XG.Plugin.Webserver.Search.Packets.Initialize();

			Assert.AreEqual(1, Search("big", "Name").Total);
		}

		[TestCase("Bad\ufffeName.S01E04.mkv")]
		[TestCase(null)]
		public void OnePacketDoesNotStopTheIndexTest(string aName)
		{
			// the name of a DCC SEND is kept as the bot sent it: at every start XG would fail on it again
			var packet = CreatePacket(9, "Good.Name.S01E04.mkv", 109);
			bot1.AddPacket(packet);
			if (aName != null)
			{
				packet.RealName = aName;
			}
			else
			{
				packet.Name = null;
			}
			Assert.DoesNotThrow(() => packet.Commit());
			Assert.DoesNotThrow(XG.Plugin.Webserver.Search.Packets.Initialize);
			Assert.AreEqual(9, Search("dome", "Name").Total);
			Assert.AreEqual(aName != null ? 1 : 0, Search("s01e04 -dome", "Name").Total);
		}

		[Test]
		public void SameSortValueKeepsTheIndexOrderTest()
		{
			// bot1 is indexed again and grows, then the segments are merged: a merge policy that joins
			// segments out of order (Lucene 4's default) would put bot1's s01e01 before bot2's
			bot1.Connected = false;
			bot1.Commit();
			for (int i = 5; i <= 8; i++)
			{
				bot1.AddPacket(CreatePacket(i, "Other.Show.s02e0" + i + ".mkv", 100 + i));
			}
			XG.Plugin.Webserver.Search.Packets.Save();
			// Save leaves the merges to the writer, which does them when segments pile up: merge them now
			var writer = (IndexWriter) typeof(XG.Plugin.Webserver.Search.Packets)
				.GetField("_writer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
			writer.ForceMerge(1);

			var result = Search("s01e01", "Name");
			Assert.AreEqual(2, result.Total);
			CollectionAssert.AreEqual(new long[] { 201, 101 }, result.Packets.First().Value.Select(p => p.Size));
		}
	}
}
