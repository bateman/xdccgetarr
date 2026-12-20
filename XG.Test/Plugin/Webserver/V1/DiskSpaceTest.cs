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

			Assert.AreEqual("Not set", DiskSpace.Measure("", "Download Folder").Error);
			Assert.AreEqual("Not set", DiskSpace.Measure(null, "Download Folder").Error);
			// a path the system refuses
			Assert.IsNotNull(DiskSpace.Measure("bad\0path", "Download Folder").Error);
		}

		// Mono lists no tmpfs mount among its drives: a folder there must get its own numbers, not
		// those of the disk below it (statvfs of the folder, see DiskSpace)
		[Test]
		public void AMountMonoDoesNotList()
		{
			if (Type.GetType("Mono.Runtime") == null || !Directory.Exists("/dev/shm"))
			{
				Assert.Ignore("Mono on Linux only");
			}
			var shm = DiskSpace.Measure("/dev/shm", "Temporary Folder");
			var root = DiskSpace.Measure("/", "Download Folder");
			Assert.IsNull(shm.Error);
			Assert.IsNull(root.Error);
			Assert.AreNotEqual(root.TotalSpace, shm.TotalSpace);
		}
	}
}
