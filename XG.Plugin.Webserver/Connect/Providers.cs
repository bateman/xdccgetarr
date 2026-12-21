//
//  Providers.cs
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
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XG.Plugin.Webserver.Connect
{
	/// <summary>A field of a provider, as Sonarr's FieldDefinition: the page draws it from this.</summary>
	public class ConnectField
	{
		public string Name { get; set; }
		public string Label { get; set; }
		public string HelpText { get; set; }

		/// <summary>url, textbox, password or select</summary>
		public string Type { get; set; }

		/// <summary>normal, userName, password or apiKey: a password or apiKey is never sent back whole</summary>
		public string Privacy { get; set; }

		public bool Required { get; set; }
		public string Default { get; set; }
		public List<string> SelectOptions { get; set; }
	}

	public abstract class ConnectProvider
	{
		public const string Mask = "********";

		public static readonly ConnectProvider[] All = { new DiscordProvider(), new WebhookProvider() };

		public static ConnectProvider Of(string aImplementation)
		{
			return All.FirstOrDefault(p => string.Equals(p.Implementation, aImplementation, StringComparison.OrdinalIgnoreCase));
		}

		public abstract string Implementation { get; }
		public abstract string ImplementationName { get; }
		public abstract IList<ConnectField> Fields { get; }

		/// <summary>the request for an event; the service sends it</summary>
		public abstract HttpRequestMessage Build(Connection aConnection, ConnectEvent aEvent, string aInstanceName);

		/// <summary>what is wrong with the fields of a connection</summary>
		public virtual void Validate(Connection aConnection, List<string> aErrors)
		{
			foreach (var field in Fields)
			{
				string value = aConnection.Field(field.Name);
				if (field.Required && value.Trim().Length == 0)
				{
					aErrors.Add(field.Label + " is required");
				}
				else if (field.Type == "url" && value.Length > 0 && !IsHttpUrl(value))
				{
					aErrors.Add(field.Label + " must be an http or https URL");
				}
				else if (field.Type == "url" && value.Length > 0 && new Uri(value).UserInfo.Length > 0)
				{
					aErrors.Add(field.Label + " must not hold a user name or password: use the fields for them");
				}
				else if (field.Type == "select" && value.Length > 0 && !field.SelectOptions.Contains(value))
				{
					aErrors.Add(field.Label + " must be one of " + string.Join(", ", field.SelectOptions));
				}
			}
		}

		public static bool IsHttpUrl(string aValue)
		{
			Uri uri;
			return Uri.TryCreate(aValue, UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0;
		}

		/// <summary>
		/// A field's value as GET answers it: a password never; a URL of privacy apiKey only to its
		/// host (a Discord webhook's path is its token); a URL's query (often a token) never.
		/// </summary>
		public static string Masked(ConnectField aField, string aValue)
		{
			if (string.IsNullOrEmpty(aValue))
			{
				return aValue ?? "";
			}
			if (aField.Privacy == "password")
			{
				return Mask;
			}
			Uri uri;
			if (aField.Type == "url" && Uri.TryCreate(aValue, UriKind.Absolute, out uri))
			{
				if (aField.Privacy == "apiKey")
				{
					return uri.Scheme + "://" + uri.Authority + "/" + Mask;
				}
				if (uri.Query.Length > 0 || uri.UserInfo.Length > 0)
				{
					return uri.Scheme + "://" + uri.Authority + uri.AbsolutePath + (uri.Query.Length > 0 ? "?" + Mask : "");
				}
			}
			return aValue;
		}

		/// <summary>secret values of a connection, for the log redaction</summary>
		public IEnumerable<string> Secrets(Connection aConnection)
		{
			foreach (var field in Fields)
			{
				string value = aConnection.Field(field.Name);
				if (value.Length == 0)
				{
					continue;
				}
				if (field.Privacy == "password")
				{
					yield return value;
				}
				Uri uri;
				if (field.Type == "url" && Uri.TryCreate(value, UriKind.Absolute, out uri))
				{
					if (field.Privacy == "apiKey" && uri.AbsolutePath.Length > 1)
					{
						yield return uri.AbsolutePath.TrimStart('/');
					}
					if (uri.Query.Length > 1)
					{
						yield return uri.Query.TrimStart('?');
					}
				}
			}
		}

		protected static StringContent Json(JObject aBody)
		{
			return new StringContent(aBody.ToString(Formatting.None), Encoding.UTF8, "application/json");
		}

		protected static string Size(long aBytes)
		{
			if (aBytes <= 0)
			{
				return "";
			}
			string[] units = { "B", "KiB", "MiB", "GiB", "TiB" };
			double value = aBytes;
			int unit = 0;
			while (value >= 1024 && unit < units.Length - 1)
			{
				value /= 1024;
				unit++;
			}
			return value.ToString(unit == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + units[unit];
		}
	}

	/// <summary>
	/// Sonarr's Discord: an embed per event, posted to the channel's webhook URL.
	/// </summary>
	public class DiscordProvider : ConnectProvider
	{
		public override string Implementation { get { return "Discord"; } }
		public override string ImplementationName { get { return "Discord"; } }

		// Sonarr's DiscordColors
		public const int Danger = 15749200;
		public const int Success = 2605644;
		public const int Warning = 16753920;
		public const int Standard = 16761392;

		static readonly IList<ConnectField> TheFields = new List<ConnectField>
		{
			new ConnectField { Name = "webHookUrl", Label = "Webhook URL", HelpText = "Discord channel webhook url", Type = "url", Privacy = "apiKey", Required = true },
			new ConnectField { Name = "username", Label = "Username", HelpText = "The username to post as, defaults to Discord webhook default", Type = "textbox", Privacy = "userName" },
			new ConnectField { Name = "avatar", Label = "Avatar", HelpText = "Change the avatar that is used for messages from this integration", Type = "url", Privacy = "normal" },
			new ConnectField { Name = "author", Label = "Author", HelpText = "Override the embed author that shows for this notification. Blank is instance name", Type = "textbox", Privacy = "normal" }
		};

		public override IList<ConnectField> Fields { get { return TheFields; } }

		public override HttpRequestMessage Build(Connection aConnection, ConnectEvent aEvent, string aInstanceName)
		{
			string author = aConnection.Field("author");
			var embed = new JObject
			{
				{ "author", new JObject { { "name", author.Length > 0 ? author : aInstanceName } } },
				{ "timestamp", aEvent.Time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) }
			};
			var fields = new JArray();
			switch (aEvent.Type)
			{
				case ConnectEventType.Test:
					embed["title"] = "Test message";
					embed["description"] = "This is a test message from " + aInstanceName;
					embed["color"] = Standard;
					break;
				case ConnectEventType.Grab:
					embed["description"] = "Download Started";
					embed["title"] = Clip(aEvent.Title, TitleMax);
					embed["color"] = Standard;
					break;
				case ConnectEventType.Download:
					embed["description"] = "Download Completed";
					embed["title"] = Clip(aEvent.Title, TitleMax);
					embed["color"] = Success;
					break;
				case ConnectEventType.Failure:
					embed["description"] = "Download Failed";
					embed["title"] = Clip(aEvent.Title, TitleMax);
					embed["color"] = Danger;
					AddField(fields, "Reason", aEvent.Message, false);
					break;
				case ConnectEventType.Health:
					embed["title"] = Clip(aEvent.Title, TitleMax);
					embed["description"] = Clip(aEvent.Message, DescriptionMax);
					embed["color"] = aEvent.Level == HealthLevels.Warning ? Warning : Danger;
					break;
				case ConnectEventType.HealthRestored:
					embed["title"] = Clip("Health Issue Resolved: " + aEvent.Title, TitleMax);
					embed["description"] = Clip("The following issue is now resolved: " + aEvent.Message, DescriptionMax);
					embed["color"] = Success;
					break;
			}
			if (aEvent.Type == ConnectEventType.Grab || aEvent.Type == ConnectEventType.Download || aEvent.Type == ConnectEventType.Failure)
			{
				AddField(fields, "Size", Size(aEvent.Size), true);
				AddField(fields, "Bot", aEvent.Bot, true);
				AddField(fields, "Network", aEvent.Network, true);
				AddField(fields, "Channel", aEvent.Channel, true);
				AddField(fields, "Path", aEvent.Path, false);
			}
			if (fields.Count > 0)
			{
				embed["fields"] = fields;
			}

			// a file or health name never pings anyone: no mentions at all
			var body = new JObject { { "embeds", new JArray(embed) }, { "allowed_mentions", new JObject { { "parse", new JArray() } } } };
			if (aConnection.Field("username").Length > 0)
			{
				body["username"] = aConnection.Field("username");
			}
			if (aConnection.Field("avatar").Length > 0)
			{
				body["avatar_url"] = aConnection.Field("avatar");
			}
			return new HttpRequestMessage(HttpMethod.Post, aConnection.Field("webHookUrl")) { Content = Json(body) };
		}

		static void AddField(JArray aFields, string aName, string aValue, bool aInline)
		{
			if (!string.IsNullOrEmpty(aValue))
			{
				// Discord: a field's value is at most 1024 characters
				aFields.Add(new JObject { { "name", aName }, { "value", Clip(aValue, FieldMax) }, { "inline", aInline } });
			}
		}

		// Discord's limits of an embed
		public const int TitleMax = 256;
		public const int DescriptionMax = 4096;
		public const int FieldMax = 1024;

		static string Clip(string aText, int aMax)
		{
			if (string.IsNullOrEmpty(aText) || aText.Length <= aMax)
			{
				return aText;
			}
			return aText.Substring(0, aMax - 3) + "...";
		}
	}

	/// <summary>
	/// Sonarr's Webhook: a JSON body with eventType and instanceName, POST or PUT, optional Basic.
	/// </summary>
	public class WebhookProvider : ConnectProvider
	{
		public override string Implementation { get { return "Webhook"; } }
		public override string ImplementationName { get { return "Webhook"; } }

		static readonly IList<ConnectField> TheFields = new List<ConnectField>
		{
			new ConnectField { Name = "url", Label = "Webhook URL", Type = "url", Privacy = "normal", Required = true },
			new ConnectField { Name = "method", Label = "Method", HelpText = "Which HTTP method to use submit to the Webservice", Type = "select", Privacy = "normal", Default = "POST",
				SelectOptions = new List<string> { "POST", "PUT" } },
			new ConnectField { Name = "username", Label = "Username", Type = "textbox", Privacy = "userName" },
			new ConnectField { Name = "password", Label = "Password", Type = "password", Privacy = "password" }
		};

		public override IList<ConnectField> Fields { get { return TheFields; } }

		public static JObject Payload(ConnectEvent aEvent, string aInstanceName)
		{
			var body = new JObject
			{
				// Sonarr's WebhookEventType names
				{ "eventType", aEvent.Type.ToString() },
				{ "instanceName", aInstanceName }
			};
			switch (aEvent.Type)
			{
				case ConnectEventType.Test:
					body["message"] = "This is a test message from " + aInstanceName;
					break;
				case ConnectEventType.Grab:
				case ConnectEventType.Download:
				case ConnectEventType.Failure:
					var release = new JObject { { "name", aEvent.Title }, { "size", aEvent.Size }, { "bot", aEvent.Bot }, { "channel", aEvent.Channel }, { "network", aEvent.Network } };
					body["release"] = release;
					if (aEvent.Type == ConnectEventType.Download)
					{
						body["file"] = new JObject { { "name", aEvent.Title }, { "path", aEvent.Path }, { "size", aEvent.Size } };
					}
					if (aEvent.Type == ConnectEventType.Failure)
					{
						body["message"] = aEvent.Message;
					}
					break;
				case ConnectEventType.Health:
				case ConnectEventType.HealthRestored:
					body["level"] = aEvent.Level;
					body["message"] = aEvent.Message;
					body["type"] = aEvent.Title;
					break;
			}
			return body;
		}

		public override HttpRequestMessage Build(Connection aConnection, ConnectEvent aEvent, string aInstanceName)
		{
			var method = aConnection.Field("method") == "PUT" ? HttpMethod.Put : HttpMethod.Post;
			var request = new HttpRequestMessage(method, aConnection.Field("url")) { Content = Json(Payload(aEvent, aInstanceName)) };
			string user = aConnection.Field("username");
			string password = aConnection.Field("password");
			if (user.Length > 0 || password.Length > 0)
			{
				request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password)));
			}
			return request;
		}
	}
}
