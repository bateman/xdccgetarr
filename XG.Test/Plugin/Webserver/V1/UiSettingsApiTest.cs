//
//  UiSettingsApiTest.cs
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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Plugin.Webserver.Http;
using XG.Plugin.Webserver.V1;
using Settings = XG.Config.Properties.Settings;

namespace XG.Test.Plugin.Webserver.V1
{
	/// <summary>
	/// Settings › UI: the dates and the style of the interface, in xg.config and GET/PUT /config.
	/// </summary>
	[TestFixture]
	public class UiSettingsApiTest : V1RouterFixture
	{
		JObject Config()
		{
			return JObject.Parse(Send(Request("GET", "/api/v1/config")).BodyText());
		}

		// PUT saves xg.config (the tests' own, SettingsFolder): XG's defaults back for the next test
		[SetUp]
		[TearDown]
		public void Defaults()
		{
			State.Settings.ShortDateFormat = "MMM D YYYY";
			State.Settings.LongDateFormat = "dddd, MMMM D YYYY";
			State.Settings.TimeFormat = "HH:mm";
			State.Settings.TimeZone = "";
			State.Settings.ShowRelativeDates = true;
			State.Settings.Theme = "auto";
			State.Settings.HeaderColor = "fullColor";
			State.Settings.EnableColorImpairedMode = false;
			State.Settings.Save();
		}

		[Test]
		public void TheDefaultsAreSonarrsButTheTwentyFourHours()
		{
			// what an xg.config without them gets
			var properties = new Settings().Properties;
			Assert.AreEqual("MMM D YYYY", properties["ShortDateFormat"].DefaultValue);
			Assert.AreEqual("dddd, MMMM D YYYY", properties["LongDateFormat"].DefaultValue);
			Assert.AreEqual("HH:mm", properties["TimeFormat"].DefaultValue);
			Assert.AreEqual("", properties["TimeZone"].DefaultValue);
			Assert.AreEqual("True", properties["ShowRelativeDates"].DefaultValue);
			Assert.AreEqual("auto", properties["Theme"].DefaultValue);
			Assert.AreEqual("fullColor", properties["HeaderColor"].DefaultValue);
			Assert.AreEqual("False", properties["EnableColorImpairedMode"].DefaultValue);
			Assert.AreEqual("MMM D YYYY", UiOptions.ShortDateFormats.Default);
			Assert.AreEqual("HH:mm", UiOptions.TimeFormats.Default);
			Assert.AreEqual("auto", UiOptions.Themes.Default);
			Assert.AreEqual("", UiOptions.TimeZones.Default);

			var config = Config();
			Assert.AreEqual("MMM D YYYY", (string) config["shortDateFormat"]);
			Assert.AreEqual("dddd, MMMM D YYYY", (string) config["longDateFormat"]);
			Assert.AreEqual("HH:mm", (string) config["timeFormat"]);
			Assert.AreEqual("", (string) config["timeZone"]);
			Assert.IsTrue((bool) config["showRelativeDates"]);
			Assert.AreEqual("auto", (string) config["theme"]);
			Assert.AreEqual("fullColor", (string) config["headerColor"]);
			Assert.IsFalse((bool) config["enableColorImpairedMode"]);
		}

		[Test]
		public void PutSavesEveryField()
		{
			var saved = Send(Request("PUT", "/api/v1/config",
				"{\"shortDateFormat\":\"YYYY-MM-DD\",\"longDateFormat\":\"dddd, D MMMM YYYY\",\"timeFormat\":\"h(:mm)a\",\"timeZone\":\"Europe/Rome\"," +
				"\"showRelativeDates\":false,\"theme\":\"dark\",\"headerColor\":\"gradient\",\"enableColorImpairedMode\":true}"));
			Assert.AreEqual(HttpStatus.OK, saved.StatusCode, saved.BodyText());

			Assert.AreEqual("YYYY-MM-DD", State.Settings.ShortDateFormat);
			Assert.AreEqual("dddd, D MMMM YYYY", State.Settings.LongDateFormat);
			Assert.AreEqual("h(:mm)a", State.Settings.TimeFormat);
			Assert.AreEqual("Europe/Rome", State.Settings.TimeZone);
			Assert.IsFalse(State.Settings.ShowRelativeDates);
			Assert.AreEqual("dark", State.Settings.Theme);
			Assert.AreEqual("gradient", State.Settings.HeaderColor);
			Assert.IsTrue(State.Settings.EnableColorImpairedMode);

			// the answer is the config as saved, which the UI applies at once
			var config = JObject.Parse(saved.BodyText());
			Assert.AreEqual("YYYY-MM-DD", (string) config["shortDateFormat"]);
			Assert.AreEqual("dark", (string) config["theme"]);
			Assert.AreEqual("Europe/Rome", (string) config["timeZone"]);
			Assert.IsTrue((bool) config["enableColorImpairedMode"]);

			// a field left out keeps its value
			Assert.AreEqual(HttpStatus.OK, Send(Request("PUT", "/api/v1/config", "{\"theme\":\"light\"}")).StatusCode);
			Assert.AreEqual("light", State.Settings.Theme);
			Assert.AreEqual("YYYY-MM-DD", State.Settings.ShortDateFormat);
			Assert.IsFalse(State.Settings.ShowRelativeDates);
			Assert.AreEqual("Europe/Rome", State.Settings.TimeZone);

			// empty: the browser's again
			Assert.AreEqual(HttpStatus.OK, Send(Request("PUT", "/api/v1/config", "{\"timeZone\":\"\"}")).StatusCode);
			Assert.AreEqual("", State.Settings.TimeZone);
		}

		[Test]
		public void OnlySonarrsChoicesAreTaken()
		{
			foreach (string body in new[]
			{
				"{\"shortDateFormat\":\"YYYY\"}",
				"{\"shortDateFormat\":\"yyyy-mm-dd\"}",
				"{\"longDateFormat\":\"MMM D YYYY\"}",
				"{\"timeFormat\":\"hh:mm\"}",
				"{\"timeFormat\":5}",
				"{\"showRelativeDates\":\"no\"}",
				"{\"theme\":\"Dark\"}",
				"{\"theme\":\"blue\"}",
				"{\"headerColor\":\"none\"}",
				"{\"enableColorImpairedMode\":1}",
				"{\"timeZone\":\"Mars/Olympus\"}",
				"{\"timeZone\":\"europe/rome\"}",
				"{\"timeZone\":\"Europe/Vatican\"}",
				"{\"timeZone\":2}"
			})
			{
				var answer = Send(Request("PUT", "/api/v1/config", body));
				Assert.AreEqual(HttpStatus.BadRequest, answer.StatusCode, body);
			}
			StringAssert.Contains("theme must be one of auto, light, dark",
				Send(Request("PUT", "/api/v1/config", "{\"theme\":\"blue\"}")).BodyText());
			// a zone is named, not the whole list
			string zone = Send(Request("PUT", "/api/v1/config", "{\"timeZone\":\"Mars/Olympus\"}")).BodyText();
			StringAssert.Contains("timeZone Mars/Olympus is not one of the time zones of Settings › UI", zone);
			StringAssert.DoesNotContain("Europe/Rome", zone);
			// nothing of a refused body is saved
			Assert.AreEqual(HttpStatus.BadRequest, Send(Request("PUT", "/api/v1/config", "{\"theme\":\"dark\",\"timeFormat\":\"x\"}")).StatusCode);
			Assert.AreEqual("auto", State.Settings.Theme);

			foreach (var options in new[] { UiOptions.ShortDateFormats, UiOptions.LongDateFormats, UiOptions.TimeFormats, UiOptions.Themes, UiOptions.HeaderColors, UiOptions.TimeZones })
			{
				foreach (string value in options.Values)
				{
					var errors = new List<string>();
					ConfigUpdate.Parse(new JObject { { options.Name, value } }, errors);
					CollectionAssert.IsEmpty(errors, options.Name + " " + value);
				}
			}
		}

		[Test]
		public void AValueOfXgConfigThatIsNoChoiceIsTheDefault()
		{
			// edited by hand
			State.Settings.ShortDateFormat = "YYYY/MM/DD";
			State.Settings.TimeFormat = "";
			State.Settings.Theme = "blue";
			State.Settings.HeaderColor = null;
			State.Settings.TimeZone = "Mars/Olympus";

			var config = Config();
			Assert.AreEqual("MMM D YYYY", (string) config["shortDateFormat"]);
			Assert.AreEqual("HH:mm", (string) config["timeFormat"]);
			Assert.AreEqual("auto", (string) config["theme"]);
			Assert.AreEqual("fullColor", (string) config["headerColor"]);
			Assert.AreEqual("", (string) config["timeZone"]);
		}

		[Test]
		public void TheTimeZonesAreTheListOfTheUi()
		{
			// ui/src/Utilities/Date/timeZones.json, which the build embeds: Sonarr's zones after the browser's;
			// no count, as a change of that file alone does not run these tests
			var zones = UiOptions.TimeZones.Values;
			Assert.Greater(zones.Count, 100);
			Assert.AreEqual("", zones[0]);
			Assert.AreEqual("UTC", zones[1]);
			CollectionAssert.Contains(zones, "Europe/Rome");
			CollectionAssert.Contains(zones, "America/Argentina/Buenos_Aires");
			CollectionAssert.AllItemsAreUnique(zones);
		}
	}
}
