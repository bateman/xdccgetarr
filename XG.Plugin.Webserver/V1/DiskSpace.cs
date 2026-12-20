//
//  DiskSpace.cs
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

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The free and total space of the folders XG writes to (GET /diskspace).
	/// </summary>
	public static class DiskSpace
	{
		/// <summary>
		/// The space of the file system a folder is on; an error instead when the folder is missing,
		/// does not answer within FolderProbe.Timeout or the system does not tell. Never throws.
		/// </summary>
		/// <param name="aPath">the folder, as in the settings</param>
		/// <param name="aLabel">what it is, like Temporary Folder</param>
		public static DiskSpaceResource Measure(string aPath, string aLabel)
		{
			DiskSpaceResource space;
			if (!FolderProbe.TryLook("diskspace:" + aPath, () => Look(aPath, aLabel), out space))
			{
				space = new DiskSpaceResource { Path = aPath, Label = aLabel, Error = FolderProbe.NoAnswer };
			}
			return space;
		}

		static DiskSpaceResource Look(string aPath, string aLabel)
		{
			var space = new DiskSpaceResource { Path = aPath, Label = aLabel };
			try
			{
				string path = System.IO.Path.GetFullPath(aPath);
				if (!Directory.Exists(path))
				{
					space.Error = "The folder does not exist";
					return space;
				}
				// on Linux and macOS .NET's DriveInfo of any path is statvfs of that path: the file system
				// the folder is on, also a ZFS dataset, an nfs4 or a tmpfs mount; on Windows its drive
				var drive = new DriveInfo(path);
				space.FreeSpace = drive.AvailableFreeSpace;
				space.TotalSpace = drive.TotalSize;
			}
			catch (Exception ex)
			{
				space.FreeSpace = null;
				space.TotalSpace = null;
				space.Error = ex.Message;
			}
			return space;
		}
	}
}
