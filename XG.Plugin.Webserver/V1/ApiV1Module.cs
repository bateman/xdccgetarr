//
//  ApiV1Module.cs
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
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using log4net;
using Nancy;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XG.Business.Helper;
using XG.Config.Properties;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Newznab;
using XG.Plugin.Webserver.Compat.Sabnzbd;
using WebHelper = XG.Plugin.Webserver.Nancy.Helper;
using PacketIndex = XG.Plugin.Webserver.Search.Packets;

namespace XG.Plugin.Webserver.V1
{
	/// <summary>
	/// The web API v1 of the new web interface: JSON, logged in with the cookie of the old one.
	/// Writes need the X-Requested-With header (see Auth.Decide).
	/// </summary>
	public class ApiV1Module : NancyModule
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public const string BasePath = "/api/v1";
		const int MaxBodyBytes = 64 * 1024;

		static readonly string[] SortKeys = { "name", "id", "size", "lastUpdated", "lastMentioned" };

		public ApiV1Module() : base(BasePath)
		{
			Before += ctx => CheckAccess(ctx);

			Post["/login", true] = async (_, ct) => await Login();
			Post["/logout"] = _ => Run(Logout);
			Get["/auth"] = _ => Run(() => Ok(new JObject { { "loggedIn", Auth.IsLoggedIn(Cookie(Request), WebHelper.PasswortHash) } }));

			Get["/system/status"] = _ => Run(Status);
			Get["/health"] = _ => Run(() => Ok(Health.Check(WebHelper.Servers.All, WebHelper.ApiKeys.All, Folders())));
			Get["/diskspace"] = _ => Run(() => Ok(Folders().Select(f => DiskSpace.Measure(f.Value, f.Key)).ToList()));
			Get["/stats"] = _ => Run(ListStats);

			Get["/servers"] = _ => Run(() => Ok(WebHelper.Servers.All.OrderBy(s => s.Name).Select(Map.Server).ToList()));
			Post["/servers"] = _ => Run(AddServer);
			Put["/servers/{guid}"] = p => { string guid = (string)p.guid; return Run(() => UpdateServer(guid)); };
			Delete["/servers/{guid}"] = p => { string guid = (string)p.guid; return Run(() => DeleteServer(guid)); };

			Get["/channels"] = _ => Run(ListChannels);
			Post["/channels"] = _ => Run(AddChannel);
			Put["/channels/{guid}"] = p => { string guid = (string)p.guid; return Run(() => UpdateChannel(guid)); };
			Delete["/channels/{guid}"] = p => { string guid = (string)p.guid; return Run(() => DeleteChannel(guid)); };

			Get["/bots"] = _ => Run(ListBots);

			Get["/packets"] = _ => Run(ListPackets);
			Put["/packets/{guid}"] = p => { string guid = (string)p.guid; return Run(() => UpdatePacket(guid)); };

			Get["/files"] = _ => Run(ListFiles);
			Delete["/files/{guid}"] = p => { string guid = (string)p.guid; return Run(() => DeleteFile(guid)); };

			Get["/history"] = _ => Run(ListHistory);

			Get["/searches"] = _ => Run(() => Ok(WebHelper.Searches.All.OrderBy(s => s.Name).Select(Map.Search).ToList()));
			Post["/searches"] = _ => Run(AddSearch);
			Put["/searches/{guid}"] = p => { string guid = (string)p.guid; return Run(() => UpdateSearch(guid)); };
			Delete["/searches/{guid}"] = p => { string guid = (string)p.guid; return Run(() => DeleteSearch(guid)); };

			Get["/apikeys"] = _ => Run(() => Ok(WebHelper.ApiKeys.All.OrderBy(k => k.Name).Select(Map.ApiKey).ToList()));
			Post["/apikeys"] = _ => Run(AddApiKey);
			Put["/apikeys/{id}"] = p => { string id = (string)p.id; return Run(() => UpdateApiKey(id)); };
			Delete["/apikeys/{id}"] = p => { string id = (string)p.id; return Run(() => DeleteApiKey(id)); };

			Get["/networks"] = _ => Run(() => Ok(LoadedNetworks.All.Select(n => Map.Network(n, !string.IsNullOrEmpty(Settings.Default.IrcPasswort))).ToList()));

			Get["/notifications"] = _ => Run(ListNotifications);
			Delete["/notifications"] = _ => Run(ClearNotifications);

			Get["/config"] = _ => Run(() => Ok(ConfigResource.From(Settings.Default)));
			Put["/config"] = _ => Run(UpdateConfig);
			// commands XG runs: behind the login and the CSRF header, as every other change
			Put["/config/filehandlers"] = _ => Run(UpdateFileHandlers);
			Put["/password", true] = async (_, ct) => await RunAsync(ChangePassword);

			Get["/release"] = _ => Run(SearchReleases);
			Post["/release"] = _ => Run(DownloadRelease);
		}

		#region AUTH

		Response CheckAccess(NancyContext aContext)
		{
			string path = aContext.Request.Path ?? "";
			if (path.StartsWith(BasePath, StringComparison.OrdinalIgnoreCase))
			{
				path = path.Substring(BasePath.Length);
			}
			var access = Auth.Decide(aContext.Request.Method, path, Cookie(aContext.Request), WebHelper.PasswortHash, Header(aContext.Request, "X-Requested-With"));
			switch (access)
			{
				case Access.NotLoggedIn:
					return Error(HttpStatusCode.Unauthorized, "Not logged in");
				case Access.NoCsrfHeader:
					return Error(HttpStatusCode.Forbidden, "Writes need the X-Requested-With header");
				default:
					return null;
			}
		}

		async Task<Response> Login()
		{
			string password = null;
			var errors = new List<string>();
			var body = ReadBody(errors);
			if (body != null)
			{
				password = new BodyReader(body, errors).String("password", 4096);
			}
			if (errors.Count > 0 || password == null)
			{
				return Error(HttpStatusCode.BadRequest, "password is required");
			}

			string hash = Auth.HashPassword(WebHelper.Salt, password);
			if (!Auth.FixedTimeEquals(hash, WebHelper.PasswortHash))
			{
				Log.Warn("Login() wrong password from " + Request.UserHostAddress);
				await Task.Delay(Auth.FailedLoginDelay);
				return Error(HttpStatusCode.Unauthorized, "Wrong password");
			}

			var response = new Response { StatusCode = HttpStatusCode.NoContent };
			response.Headers["Set-Cookie"] = Auth.LoginCookie(WebHelper.PasswortHash, Header(Request, "X-Forwarded-Proto"));
			return response;
		}

		Response Logout()
		{
			var response = new Response { StatusCode = HttpStatusCode.NoContent };
			response.Headers["Set-Cookie"] = Auth.LogoutCookie(Header(Request, "X-Forwarded-Proto"));
			return response;
		}

		#endregion

		#region SYSTEM

		Response Status()
		{
			var start = WebHelper.StartTime;
			return Ok(new StatusResource
			{
				Version = Settings.Default.XgVersion,
				StartTime = start,
				UptimeSeconds = (Int64)Math.Max(0, (DateTime.UtcNow - start).TotalSeconds),
				Runtime = RuntimeName()
			});
		}

		Response ListStats()
		{
			var query = Query();
			DateTime from, to;
			string error = Stats.ParseRange(Param(query, "from"), Param(query, "to"), DateTime.UtcNow, out from, out to);
			if (error != null)
			{
				return Error(HttpStatusCode.BadRequest, error);
			}
			// none while XG_DB_IMPORT=dry-run keeps XG on db4o: no samples then
			var samples = WebHelper.StatsSamples;
			return Ok(Stats.Create(samples != null ? samples(from, to) : new List<global::XG.DB.Snapshot>(), from, to));
		}

		// the folders XG writes to, named as in the general settings: the parts of the downloads, the finished files
		static KeyValuePair<string, string>[] Folders()
		{
			return new[]
			{
				new KeyValuePair<string, string>("Temporary Folder", Settings.Default.TempPath),
				new KeyValuePair<string, string>("Download Folder", Settings.Default.ReadyPath)
			};
		}

		static string RuntimeName()
		{
			try
			{
				var mono = Type.GetType("Mono.Runtime");
				var displayName = mono != null ? mono.GetMethod("GetDisplayName", BindingFlags.NonPublic | BindingFlags.Static) : null;
				if (displayName != null)
				{
					return "Mono " + displayName.Invoke(null, null);
				}
			}
			catch (Exception)
			{
				// only informative
			}
			return ".NET " + Environment.Version;
		}

		#endregion

		#region SERVERS AND CHANNELS

		Response AddServer()
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			var reader = new BodyReader(body, errors);
			string name = reader.String("name", 255);
			int? port = reader.Int("port", 1, 65535);
			if (errors.Count == 0 && (name == null || name.Trim().Length == 0 || name.Trim().Any(char.IsWhiteSpace)))
			{
				errors.Add("name is required, without spaces");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}

			name = name.Trim();
			// like the old web interface: ircs:// means TLS, on 6697 unless a port is given
			int defaultPort = name.StartsWith("ircs://", StringComparison.OrdinalIgnoreCase) ? 6697 : 6667;
			if (!WebHelper.Servers.Add(name, port ?? defaultPort))
			{
				return Error(HttpStatusCode.BadRequest, "There is a server with this name already");
			}
			var server = WebHelper.Servers.Server(name);
			return Ok(Map.Server(server), HttpStatusCode.Created);
		}

		Response UpdateServer(string aGuid)
		{
			Response error;
			var server = Find(aGuid, FindServer, out error);
			if (server == null)
			{
				return error;
			}
			bool? enabled;
			if (!ReadEnabled(out enabled, out error))
			{
				return error;
			}
			server.Enabled = enabled.Value;
			return Ok(Map.Server(server));
		}

		Response DeleteServer(string aGuid)
		{
			Response error;
			var server = Find(aGuid, FindServer, out error);
			if (server == null)
			{
				return error;
			}
			WebHelper.Servers.Remove(server);
			return NoContent();
		}

		Response ListChannels()
		{
			var query = Query();
			IEnumerable<Server> servers = WebHelper.Servers.All;
			string serverGuid = Param(query, "server");
			if (!string.IsNullOrWhiteSpace(serverGuid))
			{
				Response error;
				var server = Find(serverGuid, FindServer, out error);
				if (server == null)
				{
					return error;
				}
				servers = new[] { server };
			}
			return Ok((from server in servers.OrderBy(s => s.Name)
			           from channel in server.Channels.OrderBy(c => c.Name)
			           select Map.Channel(channel)).ToList());
		}

		Response AddChannel()
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			var reader = new BodyReader(body, errors);
			var serverGuid = reader.ReadGuid("serverGuid");
			string name = reader.String("name", 200);
			bool hasMessage;
			string message = ChannelMessage.Read(body, errors, out hasMessage);
			if (errors.Count == 0 && serverGuid == null)
			{
				errors.Add("serverGuid is required");
			}
			if (errors.Count == 0 && (name == null || name.Trim().TrimStart('#').Length == 0 || name.Trim().Any(char.IsWhiteSpace)))
			{
				errors.Add("name is required, without spaces");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}

			var server = FindServer(serverGuid.Value);
			if (server == null)
			{
				return Error(HttpStatusCode.NotFound, "Unknown server");
			}
			name = name.Trim();
			if (!name.StartsWith("#", StringComparison.Ordinal))
			{
				name = "#" + name;
			}
			// like the old web interface
			var channel = new Channel { Name = name, Enabled = true, MessageAfterConnect = message };
			if (!server.AddChannel(channel))
			{
				return Error(HttpStatusCode.BadRequest, "The server has this channel already");
			}
			return Ok(Map.Channel(channel), HttpStatusCode.Created);
		}

		Response UpdateChannel(string aGuid)
		{
			Response error;
			var channel = Find(aGuid, FindChannel, out error);
			if (channel == null)
			{
				return error;
			}
			var errors = new List<string>();
			var body = ReadBody(errors);
			var reader = new BodyReader(body, errors);
			bool? enabled = reader.Bool("enabled");
			bool? askForVersion = reader.Bool("askForVersion");
			bool hasMessage;
			string message = ChannelMessage.Read(body, errors, out hasMessage);
			if (errors.Count == 0 && enabled == null && askForVersion == null && !hasMessage)
			{
				errors.Add("enabled, askForVersion or messageAfterConnect is required");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}

			if (askForVersion.HasValue)
			{
				channel.AskForVersion = askForVersion.Value;
			}
			if (hasMessage)
			{
				// sent the next time XG joins the channel
				channel.MessageAfterConnect = message;
			}
			channel.Commit();
			if (enabled.HasValue)
			{
				channel.Enabled = enabled.Value;
			}
			return Ok(Map.Channel(channel));
		}

		Response DeleteChannel(string aGuid)
		{
			Response error;
			var channel = Find(aGuid, FindChannel, out error);
			if (channel == null)
			{
				return error;
			}
			channel.Parent.RemoveChannel(channel);
			return NoContent();
		}

		Response ListBots()
		{
			var query = Query();
			IEnumerable<Channel> channels = WebHelper.Servers.All.SelectMany(s => s.Channels);
			string channelGuid = Param(query, "channel");
			if (!string.IsNullOrWhiteSpace(channelGuid))
			{
				Response error;
				var channel = Find(channelGuid, FindChannel, out error);
				if (channel == null)
				{
					return error;
				}
				channels = new[] { channel };
			}
			var files = WebHelper.Files.All.ToList();
			return Ok((from channel in channels
			           from bot in channel.Bots
			           orderby bot.Name
			           select Map.Bot(bot, files)).ToList());
		}

		#endregion

		#region PACKETS AND FILES

		Response ListPackets()
		{
			var query = Query();
			int page, pageSize;
			string error = Paging.Parse(Param(query, "page"), Param(query, "pageSize"), out page, out pageSize);
			if (error != null)
			{
				return Error(HttpStatusCode.BadRequest, error);
			}
			string sortKey = Param(query, "sortKey") ?? "name";
			if (!SortKeys.Contains(sortKey))
			{
				return Error(HttpStatusCode.BadRequest, "sortKey must be one of " + string.Join(", ", SortKeys));
			}
			string sortDirection = Param(query, "sortDirection") ?? Paging.Ascending;
			if (sortDirection != Paging.Ascending && sortDirection != Paging.Descending)
			{
				return Error(HttpStatusCode.BadRequest, "sortDirection must be ascending or descending");
			}
			bool descending = sortDirection == Paging.Descending;
			bool offline;
			if (!ParseBool(Param(query, "offline"), false, out offline))
			{
				return Error(HttpStatusCode.BadRequest, "offline must be true or false");
			}
			Int64 size = 0;
			string sizeText = Param(query, "size");
			if (!string.IsNullOrWhiteSpace(sizeText) && (!Int64.TryParse(sizeText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out size) || size < 0))
			{
				return Error(HttpStatusCode.BadRequest, "size must be a whole number from 0");
			}

			string botGuid = Param(query, "bot");
			if (!string.IsNullOrWhiteSpace(botGuid))
			{
				Response notFound;
				var bot = Find(botGuid, FindBot, out notFound);
				if (bot == null)
				{
					return notFound;
				}
				return Ok(Paging.Create(SortPackets(bot.Packets, sortKey, descending), page, pageSize, sortKey, sortDirection).Select(Map.Packet));
			}

			if (HasControl(Param(query, "term")))
			{
				return Error(HttpStatusCode.BadRequest, "term must not contain control characters");
			}
			// the search of the old web interface; its sort fields are the PascalCase ones
			string field = char.ToUpperInvariant(sortKey[0]) + sortKey.Substring(1);
			var results = PacketIndex.GetResults(new XG.Model.Domain.Search { Name = Param(query, "term") ?? "", Size = size }, offline, (page - 1) * pageSize, pageSize, field, descending);
			var records = (from packets in results.Packets.Values from packet in packets where packet != null select Map.Packet(packet)).ToList();
			return Ok(new PagedResult<PacketResource>
			{
				Page = page,
				PageSize = pageSize,
				SortKey = sortKey,
				SortDirection = sortDirection,
				TotalRecords = results.Total,
				Records = records
			});
		}

		static IEnumerable<Packet> SortPackets(IEnumerable<Packet> aPackets, string aSortKey, bool aDescending)
		{
			switch (aSortKey)
			{
				case "id":
					return aDescending ? aPackets.OrderByDescending(p => p.Id) : aPackets.OrderBy(p => p.Id);
				case "size":
					return aDescending ? aPackets.OrderByDescending(NewznabHandler.PacketSize) : aPackets.OrderBy(NewznabHandler.PacketSize);
				case "lastUpdated":
					return aDescending ? aPackets.OrderByDescending(p => p.LastUpdated) : aPackets.OrderBy(p => p.LastUpdated);
				case "lastMentioned":
					return aDescending ? aPackets.OrderByDescending(p => p.LastMentioned) : aPackets.OrderBy(p => p.LastMentioned);
				default:
					return aDescending
						? aPackets.OrderByDescending(NewznabHandler.PacketTitle, StringComparer.OrdinalIgnoreCase)
						: aPackets.OrderBy(NewznabHandler.PacketTitle, StringComparer.OrdinalIgnoreCase);
			}
		}

		Response UpdatePacket(string aGuid)
		{
			Response error;
			var packet = Find(aGuid, PacketIndex.GetPacket, out error);
			if (packet == null)
			{
				return error;
			}
			bool? enabled;
			if (!ReadEnabled(out enabled, out error))
			{
				return error;
			}
			// like the packet hub: the IRC plugin requests or cancels the download
			packet.Enabled = enabled.Value;
			return Ok(Map.Packet(packet));
		}

		Response ListFiles()
		{
			var jobs = ActiveJobs();
			return Ok(WebHelper.Files.All.OrderBy(f => f.Name).Select(f => Map.File(f, jobs)).ToList());
		}

		Response DeleteFile(string aGuid)
		{
			Response error;
			var file = Find(aGuid, g => WebHelper.Files.WithGuid(g) as File, out error);
			if (file == null)
			{
				return error;
			}
			// like the file hub: a running download is cancelled, a part is removed
			if (file.Packet != null)
			{
				file.Packet.Enabled = false;
				file.Packet.Commit();
			}
			else
			{
				WebHelper.Files.Remove(file);
			}
			return NoContent();
		}

		static List<CompatJob> ActiveJobs()
		{
			var tracker = WebHelper.CompatJobTracker;
			return tracker != null ? tracker.Active() : new List<CompatJob>();
		}

		Response ListHistory()
		{
			var query = Query();
			int page, pageSize;
			string error = Paging.Parse(Param(query, "page"), Param(query, "pageSize"), out page, out pageSize);
			if (error != null)
			{
				return Error(HttpStatusCode.BadRequest, error);
			}
			string sortKey, sortDirection = null, filter = null;
			error = Paging.ParseChoice("sortKey", Param(query, "sortKey"), "completed", Lists.HistorySortKeys, out sortKey)
				?? Paging.ParseChoice("sortDirection", Param(query, "sortDirection"), Paging.Descending, Lists.SortDirections, out sortDirection)
				?? Paging.ParseChoice("filter", Param(query, "filter"), Lists.All, Lists.HistoryFilters, out filter);
			if (error != null)
			{
				return Error(HttpStatusCode.BadRequest, error);
			}
			var tracker = WebHelper.CompatJobTracker;
			var jobs = tracker != null ? tracker.History(null) : new List<CompatJob>();
			var sorted = Lists.History(jobs, sortKey, sortDirection == Paging.Descending, filter);
			return Ok(Paging.Create(sorted, page, pageSize, sortKey, sortDirection).Select(Map.History));
		}

		#endregion

		#region SEARCHES, API KEYS, NOTIFICATIONS

		Response AddSearch()
		{
			string name;
			Int64? size;
			var errors = ReadSearch(true, out name, out size);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			bool created;
			var search = SavedSearches.Add(WebHelper.Searches, name, size ?? 0, out created);
			return Ok(Map.Search(search), created ? HttpStatusCode.Created : HttpStatusCode.OK);
		}

		Response UpdateSearch(string aGuid)
		{
			Response error;
			var search = Find(aGuid, WebHelper.Searches.WithGuid, out error);
			if (search == null)
			{
				return error;
			}
			string name;
			Int64? size;
			var errors = ReadSearch(false, out name, out size);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			string refused = SavedSearches.Update(WebHelper.Searches, search, name, size);
			return refused != null ? Error(HttpStatusCode.BadRequest, refused) : Ok(Map.Search(search));
		}

		List<string> ReadSearch(bool aNameRequired, out string aName, out Int64? aSize)
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			aName = null;
			aSize = null;
			if (body != null)
			{
				SavedSearches.Read(body, aNameRequired, errors, out aName, out aSize);
			}
			return errors;
		}

		Response DeleteSearch(string aGuid)
		{
			Response error;
			var search = Find(aGuid, WebHelper.Searches.WithGuid, out error);
			if (search == null)
			{
				return error;
			}
			WebHelper.Searches.Remove(search);
			return NoContent();
		}

		Response AddApiKey()
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			string name = new BodyReader(body, errors).String("name", 100);
			if (errors.Count == 0 && (name == null || name.Trim().Length == 0))
			{
				errors.Add("name is required");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			name = name.Trim();
			if (WebHelper.ApiKeys.Named(name) != null)
			{
				return Error(HttpStatusCode.BadRequest, "There is an api key with this name already");
			}
			// like the old web interface, a new key starts disabled
			var apiKey = new ApiKey { Name = name };
			WebHelper.ApiKeys.Add(apiKey);
			return Ok(Map.ApiKey(apiKey), HttpStatusCode.Created);
		}

		Response UpdateApiKey(string aId)
		{
			Response error;
			var apiKey = FindApiKey(aId, out error);
			if (apiKey == null)
			{
				return error;
			}
			bool? enabled;
			if (!ReadEnabled(out enabled, out error))
			{
				return error;
			}
			apiKey.Enabled = enabled.Value;
			return Ok(Map.ApiKey(apiKey));
		}

		Response DeleteApiKey(string aId)
		{
			Response error;
			var apiKey = FindApiKey(aId, out error);
			if (apiKey == null)
			{
				return error;
			}
			WebHelper.ApiKeys.Remove(apiKey);
			return NoContent();
		}

		Response ListNotifications()
		{
			var query = Query();
			int page, pageSize;
			string error = Paging.Parse(Param(query, "page"), Param(query, "pageSize"), out page, out pageSize);
			if (error != null)
			{
				return Error(HttpStatusCode.BadRequest, error);
			}
			string sortDirection, level = null;
			error = Paging.ParseChoice("sortDirection", Param(query, "sortDirection"), Paging.Descending, Lists.SortDirections, out sortDirection)
				?? Paging.ParseChoice("level", Param(query, "level"), Lists.All, Lists.NotificationLevels, out level);
			if (error != null)
			{
				return Error(HttpStatusCode.BadRequest, error);
			}
			var notifications = WebHelper.Notifications != null ? WebHelper.Notifications.All : new Notification[0];
			var sorted = Lists.Notifications(notifications, sortDirection == Paging.Descending, level);
			return Ok(Paging.Create(sorted, page, pageSize, "time", sortDirection).Select(Map.Notification));
		}

		Response ClearNotifications()
		{
			int removed = Lists.Clear(WebHelper.Notifications);
			Log.Info("ClearNotifications() removed " + removed + " events");
			return NoContent();
		}

		#endregion

		#region CONFIG

		Response UpdateConfig()
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var update = ConfigUpdate.Parse(body, errors);
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			update.ApplyTo(Settings.Default);
			Settings.Default.SaveOrUndo();
			Log.Info("UpdateConfig() saved the settings");
			return Ok(ConfigResource.From(Settings.Default));
		}

		Response UpdateFileHandlers()
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			var handlers = errors.Count == 0 ? FileHandlerUpdate.Parse(body, errors) : null;
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			Settings.Default.SetFileHandlers(handlers);
			Settings.Default.SaveOrUndo();
			// who changed what XG runs, for the owner to find later
			Log.Warn("UpdateFileHandlers() " + Request.UserHostAddress + " saved " + handlers.Count + " file handlers");
			return Ok(ConfigResource.From(Settings.Default));
		}

		/// <summary>
		/// Takes effect at once: this browser gets the cookie of the new password, every other
		/// session (other browsers, the messages hub's connections) has to log in again.
		/// </summary>
		async Task<Response> ChangePassword()
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			var change = errors.Count == 0 ? PasswordChange.Parse(body, errors) : null;
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			// a 400, not a 401: the browser is still logged in. Slow, as a wrong login
			if (!change.IsCurrent(WebHelper.Salt, WebHelper.PasswortHash))
			{
				Log.Warn("ChangePassword() wrong current password from " + Request.UserHostAddress);
				await Task.Delay(Auth.FailedLoginDelay);
				return Error(HttpStatusCode.BadRequest, PasswordChange.WrongCurrent);
			}

			string hash = change.ApplyTo(Settings.Default, WebHelper.Salt, Settings.Default.Save);
			WebHelper.PasswortHash = hash;
			Log.Warn("ChangePassword() " + Request.UserHostAddress + " changed the web password");

			var response = new Response { StatusCode = HttpStatusCode.NoContent };
			response.Headers["Set-Cookie"] = Auth.LoginCookie(hash, Header(Request, "X-Forwarded-Proto"));
			return response;
		}

		#endregion

		#region RELEASES

		/// <summary>
		/// The search of the Newznab api, with the same asks to the bots and xdcc.eu.
		/// </summary>
		Response SearchReleases()
		{
			var query = Query();
			if (HasControl(Param(query, "term")))
			{
				return Error(HttpStatusCode.BadRequest, "term must not contain control characters");
			}
			string season = Param(query, "season");
			string episode = Param(query, "ep");
			if (string.IsNullOrWhiteSpace(season) && !string.IsNullOrWhiteSpace(episode))
			{
				return Error(HttpStatusCode.BadRequest, "ep needs season");
			}
			var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
			{
				{ "t", string.IsNullOrWhiteSpace(season) ? "search" : "tvsearch" },
				{ "q", Param(query, "term") ?? "" },
				{ "season", season },
				{ "ep", episode }
			};
			NewznabRequest request;
			try
			{
				request = NewznabRequest.Parse(parameters);
			}
			catch (NewznabException ex)
			{
				return Error(HttpStatusCode.BadRequest, ex.Message);
			}

			var result = NewznabHandler.FindPackets(request);
			var now = DateTime.UtcNow;
			var releases = (from packet in result.Packets
			                where packet != null && !string.IsNullOrWhiteSpace(NewznabHandler.PacketTitle(packet))
			                select Map.Release(packet, now)).ToList();
			Log.Info("SearchReleases() '" + (Param(query, "term") ?? "") + "' returned " + releases.Count + " of " + result.Total);
			return Ok(releases);
		}

		Response DownloadRelease()
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			var guid = new BodyReader(body, errors).ReadGuid("guid");
			if (errors.Count == 0 && guid == null)
			{
				errors.Add("guid is required");
			}
			if (errors.Count > 0)
			{
				return Invalid(errors);
			}
			var packet = PacketIndex.GetPacket(guid.Value);
			if (packet == null)
			{
				return Error(HttpStatusCode.NotFound, "Unknown packet");
			}
			packet.Enabled = true;
			return Ok(Map.Packet(packet));
		}

		#endregion

		#region LOOKUP

		static Server FindServer(Guid aGuid)
		{
			return WebHelper.Servers.All.FirstOrDefault(s => s.Guid == aGuid);
		}

		static Channel FindChannel(Guid aGuid)
		{
			return WebHelper.Servers.All.SelectMany(s => s.Channels).FirstOrDefault(c => c.Guid == aGuid);
		}

		static Bot FindBot(Guid aGuid)
		{
			return WebHelper.Servers.All.SelectMany(s => s.Channels).SelectMany(c => c.Bots).FirstOrDefault(b => b.Guid == aGuid);
		}

		/// <summary>
		/// The object of a guid of the url; error is 400 for something that is no guid and 404 for an unknown one.
		/// </summary>
		// by its id (Map.ApiKeyId), never by the key: the URL ends up in the access log of a proxy
		static ApiKey FindApiKey(string aId, out Response aError)
		{
			string id = (aId ?? "").Trim().ToLowerInvariant();
			var apiKey = WebHelper.ApiKeys.All.FirstOrDefault(k => Map.ApiKeyId(k.Guid) == id);
			aError = apiKey == null ? Error(HttpStatusCode.NotFound, "Unknown api key") : null;
			return apiKey;
		}

		static T Find<T>(string aGuid, Func<Guid, T> aLookup, out Response aError) where T : class
		{
			Guid guid;
			if (aGuid == null || !Guid.TryParse(aGuid.Trim(), out guid))
			{
				aError = Error(HttpStatusCode.BadRequest, "Invalid guid");
				return null;
			}
			var obj = aLookup(guid);
			aError = obj == null ? Error(HttpStatusCode.NotFound, "Unknown guid") : null;
			return obj;
		}

		#endregion

		#region REQUEST

		static string Cookie(Request aRequest)
		{
			string cookie;
			return aRequest.Cookies != null && aRequest.Cookies.TryGetValue(Auth.CookieName, out cookie) ? cookie : null;
		}

		static string Header(Request aRequest, string aName)
		{
			var values = aRequest.Headers[aName];
			return values != null ? values.FirstOrDefault() : null;
		}

		Dictionary<string, string> Query()
		{
			var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var values = Request.Query as DynamicDictionary;
			if (values != null)
			{
				foreach (var pair in values.ToDictionary())
				{
					var value = pair.Value is DynamicDictionaryValue ? ((DynamicDictionaryValue)pair.Value).Value : pair.Value;
					query[pair.Key] = value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
				}
			}
			return query;
		}

		// a line break in a search term would forge lines in the log and reach the IRC search
		internal static bool HasControl(string aValue)
		{
			return aValue != null && aValue.Any(char.IsControl);
		}

		static string Param(IDictionary<string, string> aQuery, string aName)
		{
			string value;
			return aQuery.TryGetValue(aName, out value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
		}

		static bool ParseBool(string aValue, bool aDefault, out bool aResult)
		{
			aResult = aDefault;
			if (aValue == null)
			{
				return true;
			}
			switch (aValue.Trim().ToLowerInvariant())
			{
				case "true":
				case "1":
					aResult = true;
					return true;
				case "false":
				case "0":
					aResult = false;
					return true;
				default:
					return false;
			}
		}

		/// <summary>
		/// The JSON object of the body; an empty body is an empty object.
		/// </summary>
		JObject ReadBody(List<string> aErrors)
		{
			try
			{
				var stream = Request.Body;
				if (stream == null)
				{
					return new JObject();
				}
				if (stream.CanSeek)
				{
					stream.Position = 0;
				}
				var memory = new System.IO.MemoryStream();
				var buffer = new byte[8192];
				int read;
				while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
				{
					memory.Write(buffer, 0, read);
					if (memory.Length > MaxBodyBytes)
					{
						aErrors.Add("The body is too large");
						return null;
					}
				}
				string text = Encoding.UTF8.GetString(memory.ToArray());
				if (string.IsNullOrWhiteSpace(text))
				{
					return new JObject();
				}
				var token = Json.Parse(text);
				if (token.Type != JTokenType.Object)
				{
					aErrors.Add("The body must be a JSON object");
					return null;
				}
				return (JObject)token;
			}
			catch (JsonException)
			{
				aErrors.Add("The body is not valid JSON");
				return null;
			}
		}

		/// <summary>
		/// The required enabled field of a PUT.
		/// </summary>
		bool ReadEnabled(out bool? aEnabled, out Response aError)
		{
			var errors = new List<string>();
			var body = ReadBody(errors);
			aEnabled = new BodyReader(body, errors).Bool("enabled");
			if (errors.Count == 0 && aEnabled == null)
			{
				errors.Add("enabled is required");
			}
			aError = errors.Count > 0 ? Invalid(errors) : null;
			return aError == null;
		}

		#endregion

		#region RESPONSE

		static Response Run(Func<Response> aAction)
		{
			try
			{
				return aAction();
			}
			catch (Exception ex)
			{
				Log.Error("api v1 request failed", ex);
				return Error(HttpStatusCode.InternalServerError, "Internal error");
			}
		}

		static async Task<Response> RunAsync(Func<Task<Response>> aAction)
		{
			try
			{
				return await aAction();
			}
			catch (Exception ex)
			{
				Log.Error("api v1 request failed", ex);
				return Error(HttpStatusCode.InternalServerError, "Internal error");
			}
		}

		static Response Ok(object aObject, HttpStatusCode aStatus = HttpStatusCode.OK)
		{
			var bytes = Encoding.UTF8.GetBytes(Json.Serialize(aObject));
			return new Response
			{
				StatusCode = aStatus,
				ContentType = "application/json; charset=utf-8",
				Contents = stream => stream.Write(bytes, 0, bytes.Length)
			};
		}

		static Response NoContent()
		{
			return new Response { StatusCode = HttpStatusCode.NoContent };
		}

		static Response Error(HttpStatusCode aStatus, string aMessage)
		{
			return Ok(new JObject { { "message", aMessage } }, aStatus);
		}

		static Response Invalid(List<string> aErrors)
		{
			return Error(HttpStatusCode.BadRequest, string.Join("; ", aErrors));
		}

		#endregion
	}
}
