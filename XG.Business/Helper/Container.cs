//
//  Container.cs
//  This file is part of XDCCGetarr, a fork of XG - XDCC Grabscher
//  https://github.com/bateman/xdccgetarr
//
//  This program is free software: you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation, either version 3 of the License, or
//  (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
//
//  You should have received a copy of the GNU General Public License
//  along with this program. If not, see <https://www.gnu.org/licenses/>.
//

using System;
using System.IO;

namespace XG.Business.Helper
{
	/// <summary>
	/// Whether XG runs in a container, by the rules of Sonarr's OsInfo: Docker leaves /.dockerenv
	/// or names itself in the cgroup of process 1, Podman leaves /run/.containerenv or sets
	/// $container, and the .NET images set $DOTNET_RUNNING_IN_CONTAINER. Linux only, looked at once.
	/// </summary>
	public static class Container
	{
		static readonly Lazy<bool> docker = new Lazy<bool>(() => OperatingSystem.IsLinux() && Docker(File.Exists, File.ReadAllText));
		static readonly Lazy<bool> containerized = new Lazy<bool>(() => OperatingSystem.IsLinux() && Containerized(File.Exists, File.ReadAllText, Environment.GetEnvironmentVariable));

		public static bool IsDocker { get { return docker.Value; } }

		public static bool IsContainerized { get { return containerized.Value; } }

		public static bool Docker(Func<string, bool> aExists, Func<string, string> aRead)
		{
			if (aExists("/.dockerenv"))
			{
				return true;
			}
			try
			{
				return aExists("/proc/1/cgroup") && aRead("/proc/1/cgroup").Contains("/docker/");
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				// a cgroup that can not be read (AppArmor, SELinux) is no Docker, not a broken status
				return false;
			}
		}

		public static bool Podman(Func<string, bool> aExists, Func<string, string> aVariable)
		{
			return aExists("/run/.containerenv") || aVariable("container") != null;
		}

		public static bool Containerized(Func<string, bool> aExists, Func<string, string> aRead, Func<string, string> aVariable)
		{
			string dotnet = aVariable("DOTNET_RUNNING_IN_CONTAINER");
			return Docker(aExists, aRead) || Podman(aExists, aVariable) || dotnet == "true" || dotnet == "1";
		}
	}
}
