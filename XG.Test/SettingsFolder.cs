//
//  SettingsFolder.cs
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

/// <summary>
/// The tests' own settings folder: tests that save the settings write xg.config there, not into the
/// user's ~/.config/XG (a developer's own XG) nor into a folder that is not there (CI). Set before
/// any test reads the settings; .NET reads XDG_CONFIG_HOME at every call.
/// </summary>
[SetUpFixture]
public class SettingsFolder
{
	string _folder;
	string _previous;

	[OneTimeSetUp]
	public void UseOwnFolder()
	{
		_previous = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		_folder = Path.Combine(Path.GetTempPath(), "xg-test-config-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(_folder, "XG"));
		Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _folder);
	}

	[OneTimeTearDown]
	public void RemoveOwnFolder()
	{
		Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _previous);
		try
		{
			Directory.Delete(_folder, true);
		}
		catch (IOException) {}
	}
}

/// <summary>
/// The tests' xg.config, kept by a test that writes it and put back afterwards for the next test's
/// new Settings(), in one move (a file next to it, then replaced). Only ever the one of
/// SettingsFolder, never the user's own.
/// </summary>
public sealed class XgConfigSnapshot : IDisposable
{
	public readonly string File;
	readonly string _kept;

	public XgConfigSnapshot()
	{
		File = Path.Combine(new XG.Config.XgSettingsProvider().GetAppPath(), "xg.config");
		string folder = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? "";
		if (!Path.GetFileName(folder).StartsWith("xg-test-config-", StringComparison.Ordinal) || !File.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
		{
			throw new InvalidOperationException("not the tests' own xg.config: " + File);
		}
		_kept = System.IO.File.Exists(File) ? System.IO.File.ReadAllText(File) : null;
	}

	public void Dispose()
	{
		if (_kept == null)
		{
			System.IO.File.Delete(File);
			return;
		}
		string next = File + ".test";
		System.IO.File.WriteAllText(next, _kept);
		System.IO.File.Move(next, File, true);
	}
}
