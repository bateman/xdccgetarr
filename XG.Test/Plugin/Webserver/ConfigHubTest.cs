//
//  ConfigHubTest.cs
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

using NUnit.Framework;
using XG.Config.Properties;
using XG.Plugin.Webserver.SignalR.Hub;

namespace XG.Test.Plugin.Webserver
{
	/// <summary>
	/// The old interface's config hub: a cookie alone must not read the passwords, and then
	/// change the web password with the current one.
	/// </summary>
	[TestFixture]
	public class ConfigHubTest
	{
		[Test]
		public void LoadSendsNoPassword()
		{
			string password = Settings.Default.Password, ircPassword = Settings.Default.IrcPasswort;
			try
			{
				Settings.Default.Password = "web secret";
				Settings.Default.IrcPasswort = "nickserv secret";

				var config = new ConfigHub().Load();

				Assert.IsNull(config.Password);
				Assert.IsNull(config.IrcPasswort);
			}
			finally
			{
				Settings.Default.Password = password;
				Settings.Default.IrcPasswort = ircPassword;
			}
		}

		[Test]
		public void SavingWhatLoadSentKeepsThePasswords()
		{
			// the old dialog sends back what Load gave it, without the passwords: they stay as they are
			// (the settings applied, not written: the test has no settings folder)
			string password = Settings.Default.Password, ircPassword = Settings.Default.IrcPasswort;
			string ready = Settings.Default.ReadyPath, temp = Settings.Default.TempPath;
			try
			{
				Settings.Default.Password = "web secret";
				Settings.Default.IrcPasswort = "nickserv secret";

				ConfigHub.Apply(new ConfigHub().Load());

				Assert.AreEqual("web secret", Settings.Default.Password);
				Assert.AreEqual("nickserv secret", Settings.Default.IrcPasswort);
			}
			finally
			{
				Settings.Default.Password = password;
				Settings.Default.IrcPasswort = ircPassword;
				Settings.Default.ReadyPath = ready;
				Settings.Default.TempPath = temp;
			}
		}
	}
}
