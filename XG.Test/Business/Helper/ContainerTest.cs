//
//  ContainerTest.cs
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


using System.Collections.Generic;
using NUnit.Framework;
using XG.Business.Helper;

namespace XG.Test.Business.Helper
{
	[TestFixture]
	public class ContainerTest
	{
		// a machine of these files and variables
		static bool Docker(Dictionary<string, string> aFiles)
		{
			return Container.Docker(aFiles.ContainsKey, f => aFiles[f]);
		}

		static bool Containerized(Dictionary<string, string> aFiles, Dictionary<string, string> aVariables)
		{
			return Container.Containerized(aFiles.ContainsKey, f => aFiles[f], v => aVariables.TryGetValue(v, out string value) ? value : null);
		}

		static readonly Dictionary<string, string> None = new Dictionary<string, string>();

		[Test]
		public void DockerTest()
		{
			Assert.IsTrue(Docker(new Dictionary<string, string> { { "/.dockerenv", "" } }));
			Assert.IsTrue(Docker(new Dictionary<string, string> { { "/proc/1/cgroup", "12:pids:/docker/0123abcd\n" } }));
			Assert.IsFalse(Docker(new Dictionary<string, string> { { "/proc/1/cgroup", "0::/init.scope\n" } }));
			// a cgroup that can not be read is no Docker, and throws nothing
			Assert.IsFalse(Container.Docker(f => f == "/proc/1/cgroup", f => throw new System.UnauthorizedAccessException()));
			Assert.IsFalse(Docker(None));
		}

		[Test]
		public void PodmanTest()
		{
			Assert.IsTrue(Container.Podman(f => f == "/run/.containerenv", v => null));
			Assert.IsTrue(Container.Podman(f => false, v => v == "container" ? "podman" : null));
			Assert.IsFalse(Container.Podman(f => false, v => null));
		}

		[Test]
		public void ContainerizedTest()
		{
			Assert.IsTrue(Containerized(new Dictionary<string, string> { { "/.dockerenv", "" } }, None));
			Assert.IsTrue(Containerized(new Dictionary<string, string> { { "/run/.containerenv", "" } }, None));
			Assert.IsTrue(Containerized(None, new Dictionary<string, string> { { "container", "oci" } }));
			Assert.IsTrue(Containerized(None, new Dictionary<string, string> { { "DOTNET_RUNNING_IN_CONTAINER", "true" } }));
			Assert.IsTrue(Containerized(None, new Dictionary<string, string> { { "DOTNET_RUNNING_IN_CONTAINER", "1" } }));
			Assert.IsFalse(Containerized(None, new Dictionary<string, string> { { "DOTNET_RUNNING_IN_CONTAINER", "false" } }));
			Assert.IsFalse(Containerized(None, None));
		}
	}
}
