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
using System.Reflection;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The free and total space of the folders XG writes to (GET /diskspace).
	/// </summary>
	public static class DiskSpace
	{
		// Mono's DriveInfo for a path picks the longest mount point it lists that starts the path, but
		// it does not list every mount: a ZFS dataset, an nfs4 or a tmpfs mount is left out, and a
		// download folder there would get the numbers of the disk below it. Its private constructor
		// takes any path, and its sizes are then statvfs of that path: the file system the folder
		// is on, whatever it is. Without it (.NET on Windows) the drive of the path.
		static readonly ConstructorInfo MonoDrive = Type.GetType("Mono.Runtime") == null
			? null
			: typeof(DriveInfo).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(string), typeof(string) }, null);

		/// <summary>
		/// The space of the file system a folder is on; an error instead when the folder is missing
		/// or the system does not tell. Never throws.
		/// </summary>
		/// <param name="aPath">the folder, as in the settings</param>
		/// <param name="aLabel">what it is, like Temporary Folder</param>
		public static DiskSpaceResource Measure(string aPath, string aLabel)
		{
			var space = new DiskSpaceResource { Path = aPath, Label = aLabel };
			try
			{
				if (string.IsNullOrWhiteSpace(aPath))
				{
					space.Error = "Not set";
					return space;
				}
				string path = System.IO.Path.GetFullPath(aPath);
				if (!Directory.Exists(path))
				{
					space.Error = "The folder does not exist";
					return space;
				}
				var drive = MonoDrive != null ? (DriveInfo)MonoDrive.Invoke(new object[] { path, null }) : new DriveInfo(path);
				space.FreeSpace = drive.AvailableFreeSpace;
				space.TotalSpace = drive.TotalSize;
			}
			catch (Exception ex)
			{
				var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
				space.FreeSpace = null;
				space.TotalSpace = null;
				space.Error = inner.Message;
			}
			return space;
		}
	}
}
