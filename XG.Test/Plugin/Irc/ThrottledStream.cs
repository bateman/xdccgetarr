//
//  ThrottledStream.cs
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
using System.IO;
using NUnit.Framework;

namespace XG.Test.Plugin.Irc
{
	[TestFixture]
	public class ThrottledStream
	{
		/// <summary>
		/// A clock that moves 1 ms a read of the stream below and when the throttle sleeps.
		/// </summary>
		class Clock
		{
			public long Now;
			public long Slept;
		}

		/// <summary>
		/// Endless data, at most 8 KB a read, as a TCP socket hands it over.
		/// </summary>
		class ShortReadStream : Stream
		{
			readonly Clock _clock;
			public ShortReadStream(Clock aClock) { _clock = aClock; }
			public override bool CanRead => true;
			public override bool CanSeek => false;
			public override bool CanWrite => false;
			public override long Length => throw new NotSupportedException();
			public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
			public override void Flush() {}
			public override int Read(byte[] buffer, int offset, int count) { _clock.Now++; return Math.Min(count, 8192); }
			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
			public override void SetLength(long value) => throw new NotSupportedException();
			public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
		}

		class FakeTimeThrottledStream : XG.Plugin.Irc.ThrottledStream
		{
			readonly Clock _clock;
			public FakeTimeThrottledStream(Stream aStream, long aLimit, Clock aClock) : base(aStream, aLimit) { _clock = aClock; }
			protected override long CurrentMilliseconds => _clock == null ? 0 : _clock.Now;
			protected override void Sleep(int aMilliseconds) { _clock.Now += aMilliseconds; _clock.Slept += aMilliseconds; }
		}

		[Test]
		public void ThrottleCountsTheBytesReceivedTest()
		{
			// 800 KB at 1,000,000 bytes a second, read as the download does: in 100 KB blocks
			var clock = new Clock();
			var reader = new BinaryReader(new FakeTimeThrottledStream(new ShortReadStream(clock), 1000000, clock));
			for (int i = 0; i < 8; i++)
			{
				Assert.AreEqual(102400, reader.ReadBytes(102400).Length);
			}

			// 819,200 bytes take about 819 ms, of which 100 reading
			Assert.That(clock.Now, Is.InRange(700, 1000), "slept " + clock.Slept + " ms");
		}

		[Test]
		public void BytesPerSecondTest()
		{
			Assert.AreEqual(0, XG.Plugin.Irc.ThrottledStream.BytesPerSecond(0));
			Assert.AreEqual(2147484000L, XG.Plugin.Irc.ThrottledStream.BytesPerSecond(2147484));
			Assert.AreEqual(2147483647000L, XG.Plugin.Irc.ThrottledStream.BytesPerSecond(int.MaxValue));
			// the stream of a download with the highest limit the settings take
			Assert.DoesNotThrow(() => new XG.Plugin.Irc.ThrottledStream(new MemoryStream(), XG.Plugin.Irc.ThrottledStream.BytesPerSecond(int.MaxValue)));
		}
	}
}
