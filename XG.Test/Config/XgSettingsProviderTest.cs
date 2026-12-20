//
//  XgSettingsProviderTest.cs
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
using System.Configuration;
using System.IO;
using NUnit.Framework;
using XG.Config;

namespace XG.Test.Config
{
	/// <summary>
	/// A settings file that can not be written: Settings.Save() used to say nothing, so a changed
	/// password was answered as saved and came back at the next start.
	/// </summary>
	[TestFixture]
	public class XgSettingsProviderTest
	{
		class InFolder : XgSettingsProvider
		{
			public string Folder;

			public override string GetAppPath()
			{
				return Folder;
			}
		}

		static readonly SettingsProperty Password = new SettingsProperty("Password")
		{
			PropertyType = typeof(string),
			SerializeAs = SettingsSerializeAs.String,
			DefaultValue = ""
		};

		static SettingsPropertyValueCollection Values(string aPassword)
		{
			var values = new SettingsPropertyValueCollection();
			values.Add(new SettingsPropertyValue(Password) { PropertyValue = aPassword });
			return values;
		}

		static object Read(XgSettingsProvider aProvider)
		{
			var properties = new SettingsPropertyCollection();
			properties.Add(Password);
			return aProvider.GetPropertyValues(null, properties)["Password"].SerializedValue;
		}

		string _folder;

		[SetUp]
		public void SetUp()
		{
			_folder = Path.Combine(Path.GetTempPath(), "xg-settings-test-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(_folder);
		}

		[TearDown]
		public void TearDown()
		{
			Directory.Delete(_folder, true);
		}

		[Test]
		public void AWriteThatFailsIsThrownAndForgotten()
		{
			var provider = new InFolder { Folder = _folder };
			provider.SetPropertyValues(null, Values("old"));
			Assert.AreEqual("old", Read(provider));

			provider.Folder = Path.Combine(_folder, "missing");
			Assert.Catch(() => provider.SetPropertyValues(null, Values("new")));

			// what was not written is not read either
			provider.Folder = _folder;
			Assert.AreEqual("old", Read(provider));
		}

		[Test]
		public void AWriteThatFailsLeavesTheFileWhole()
		{
			var provider = new InFolder { Folder = _folder };
			provider.SetPropertyValues(null, Values("old"));
			string file = Path.Combine(_folder, provider.GetSettingsFilename());
			string written = File.ReadAllText(file);

			// the write fails where the new file goes (as on a full disk): the settings file is untouched
			Directory.CreateDirectory(file + ".tmp");
			Assert.Catch(() => provider.SetPropertyValues(null, Values("new")));
			Assert.AreEqual(written, File.ReadAllText(file));
			Assert.AreEqual("old", Read(new InFolder { Folder = _folder }));

			// and a write that works replaces it, leaving nothing next to it
			Directory.Delete(file + ".tmp");
			provider.SetPropertyValues(null, Values("new"));
			Assert.AreEqual("new", Read(new InFolder { Folder = _folder }));
			Assert.IsFalse(File.Exists(file + ".tmp"));
		}
	}
}
