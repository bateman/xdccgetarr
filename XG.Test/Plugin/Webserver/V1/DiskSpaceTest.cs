//
//  DiskSpaceTest.cs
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
using XG.Plugin.Webserver.V1;

namespace XG.Test.Plugin.Webserver.V1
{
	[TestFixture]
	public class DiskSpaceTest
	{
		[Test]
		public void AFolderThatExists()
		{
			var space = DiskSpace.Measure(Path.GetTempPath(), "Temporary Folder");
			Assert.IsNull(space.Error);
			Assert.AreEqual(Path.GetTempPath(), space.Path);
			Assert.AreEqual("Temporary Folder", space.Label);
			Assert.Greater(space.TotalSpace.Value, 0L);
			Assert.GreaterOrEqual(space.FreeSpace.Value, 0L);
			Assert.LessOrEqual(space.FreeSpace.Value, space.TotalSpace.Value);
		}

		[Test]
		public void AnErrorInsteadOfAnException()
		{
			var missing = DiskSpace.Measure(Path.Combine(Path.GetTempPath(), "xg-diskspace-test-missing"), "Download Folder");
			Assert.AreEqual("The folder does not exist", missing.Error);
			Assert.IsNull(missing.FreeSpace);
			Assert.IsNull(missing.TotalSpace);

			// paths the system refuses
			Assert.IsNotNull(DiskSpace.Measure("", "Download Folder").Error);
			Assert.IsNotNull(DiskSpace.Measure(null, "Download Folder").Error);
			Assert.IsNotNull(DiskSpace.Measure("bad\0path", "Download Folder").Error);
		}

		// a folder on a mount of its own (tmpfs) gets the numbers of that mount, not those of the
		// disk below it (statvfs of the folder, see DiskSpace)
		[Test]
		public void AMountOfItsOwn()
		{
			if (!Directory.Exists("/dev/shm"))
			{
				Assert.Ignore("Linux only");
			}
			var shm = DiskSpace.Measure("/dev/shm", "Temporary Folder");
			var root = DiskSpace.Measure("/", "Download Folder");
			Assert.IsNull(shm.Error);
			Assert.IsNull(root.Error);
			Assert.AreNotEqual(root.TotalSpace, shm.TotalSpace);
		}

		[Test]
		public void AFolderThatHangs()
		{
			int result;
			var hang = new System.Threading.ManualResetEventSlim();
			try
			{
				var watch = System.Diagnostics.Stopwatch.StartNew();
				Assert.IsFalse(FolderProbe.TryLook("test:hang", () => { hang.Wait(); return 1; }, TimeSpan.FromMilliseconds(100), out result));
				// the look still hangs: no second one, no wait
				Assert.IsFalse(FolderProbe.TryLook("test:hang", () => 2, TimeSpan.FromSeconds(10), out result));
				Assert.Less(watch.Elapsed, TimeSpan.FromSeconds(5));
				// another folder is not held up
				Assert.IsTrue(FolderProbe.TryLook("test:other", () => 3, TimeSpan.FromSeconds(10), out result));
				Assert.AreEqual(3, result);
			}
			finally
			{
				hang.Set();
			}
			// once it answered, the folder is looked at again
			for (int i = 0; i < 100 && !FolderProbe.TryLook("test:hang", () => 4, TimeSpan.FromSeconds(10), out result); i++)
			{
				System.Threading.Thread.Sleep(50);
			}
			Assert.AreEqual(4, result);
		}
	}
}
