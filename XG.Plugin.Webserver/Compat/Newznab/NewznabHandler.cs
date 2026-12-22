//
//  NewznabHandler.cs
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
using System.Security.Cryptography;
using System.Text;
using log4net;
using XG.Business.Helper;
using XG.Model.Domain;

namespace XG.Plugin.Webserver.Compat.Newznab
{
	public class NewznabResponse
	{
		public string ContentType { get; set; }
		public byte[] Body { get; set; }
		public string FileName { get; set; }
		public int StatusCode { get; set; } = 200;

		public static NewznabResponse Xml(string aXml)
		{
			return new NewznabResponse { ContentType = NewznabXml.ContentType, Body = Encoding.UTF8.GetBytes(aXml) };
		}
	}

	/// <summary>
	/// The Newznab indexer facade: caps, search, tvsearch, movie, music and get.
	/// </summary>
	public class NewznabHandler
	{
		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		/// <summary>
		/// How long a search waits for the bots of the networks with a live search; whatever
		/// a bot sends later is in the model for the next search.
		/// </summary>
		public static readonly TimeSpan LiveSearchWait = TimeSpan.FromSeconds(60);

		/// <summary>
		/// The RSS feed ends here: a page reads all before it. The *Arrs read 1000 items at most.
		/// </summary>
		public const int MaxFeedOffset = 10000;

		readonly Func<string, bool> _isValidApiKey;

		public NewznabHandler(Func<string, bool> aIsValidApiKey)
		{
			_isValidApiKey = aIsValidApiKey;
		}

		/// <param name="aParameters">the query parameters, case insensitive</param>
		/// <param name="aApiUrl">the absolute url of this endpoint, used for download links</param>
		public NewznabResponse Handle(IDictionary<string, string> aParameters, string aApiUrl)
		{
			try
			{
				string function = NewznabRequest.NormalizeFunction(NewznabRequest.Get(aParameters, "t"));
				if (string.IsNullOrEmpty(function))
				{
					throw new NewznabException(NewznabException.MissingParameter, "Missing parameter (t)");
				}

				string apiKey = NewznabRequest.Get(aParameters, "apikey");
				if (string.IsNullOrWhiteSpace(apiKey))
				{
					throw new NewznabException(NewznabException.IncorrectCredentials, "Missing parameter (apikey)");
				}
				if (!_isValidApiKey(apiKey))
				{
					Log.Warn("Newznab request rejected: invalid or disabled api key");
					throw new NewznabException(NewznabException.IncorrectCredentials, "Incorrect user credentials");
				}

				switch (function)
				{
					case "caps":
						return NewznabResponse.Xml(NewznabXml.Capabilities());

					case "search":
					case "tvsearch":
					case "movie":
					case "music":
						var request = NewznabRequest.Parse(aParameters);
						return request.IsFeed ? Feed(request, aApiUrl, apiKey) : Search(request, aApiUrl, apiKey);

					case "get":
						return Get(NewznabRequest.Get(aParameters, "id"), NewznabRequest.Get(aParameters, "v"));

					default:
						throw new NewznabException(NewznabException.NoSuchFunction, "No such function");
				}
			}
			catch (NewznabException ex)
			{
				var response = NewznabResponse.Xml(NewznabXml.Error(ex.Code, ex.Message));
				// Prowlarr takes a 404 for a release that is gone, and an error in a 200 for a broken indexer
				if (ex.Code == NewznabException.NoSuchItem)
				{
					response.StatusCode = 404;
				}
				return response;
			}
			catch (Exception ex)
			{
				Log.Error("Newznab request failed", ex);
				return NewznabResponse.Xml(NewznabXml.Error(NewznabException.UnknownError, "Internal error"));
			}
		}

		/// <summary>
		/// The packets of a search: asks the networks with a live search first, with all their limits
		/// and caches, then searches the index. The web API's release search uses it too.
		/// </summary>
		public static Webserver.Search.Result FindPackets(NewznabRequest aRequest)
		{
			// bots announce their packets over and over, so the recent feed goes by when a packet started to offer its file
			string sort = aRequest.IsRecent ? "LastUpdated" : "LastMentioned";
			// the RSS feed never asks a bot, every *Arr polls it every few minutes; nor does a further page
			if (!aRequest.IsRecent && aRequest.Title.Count > 0 && aRequest.Offset == 0)
			{
				LiveSearch.Search(string.Join(" ", aRequest.Title), aRequest.Season, LiveSearchCategories(aRequest.Categories), LiveSearchWait);
			}
			return Webserver.Search.Packets.GetResults(aRequest.Required, aRequest.Excluded, aRequest.AnyOf, aRequest.ExcludedKinds, aRequest.ShowOfflineBots, !PassiveDcc.Enabled, aRequest.Offset, aRequest.Limit, sort, true);
		}

		NewznabResponse Search(NewznabRequest aRequest, string aApiUrl, string aApiKey)
		{
			var result = FindPackets(aRequest);

			var items = new List<NewznabItem>();
			foreach (var packet in result.Packets)
			{
				if (packet == null)
				{
					continue;
				}
				var item = CreateItem(packet, aRequest.Categories);
				if (string.IsNullOrWhiteSpace(item.Title))
				{
					continue;
				}
				item.DownloadUrl = DownloadUrl(aApiUrl, packet.Guid, Fingerprint(packet), aApiKey);
				items.Add(item);
			}

			Log.Info("Newznab " + aRequest.Function + (aRequest.IsRecent ? " (recent)" : " '" + string.Join(" ", aRequest.Required.Concat(aRequest.AnyOf.Select(g => "(" + string.Join("|", g) + ")"))) + "'") + " returned " + items.Count + " of " + result.Total);
			return NewznabResponse.Xml(NewznabXml.Results(items, aRequest.Offset, result.Total, aApiUrl));
		}

		static string DownloadUrl(string aApiUrl, Guid aGuid, string aFingerprint, string aApiKey)
		{
			return aApiUrl + "?t=get&id=" + aGuid.ToString("D") + "&v=" + aFingerprint + "&apikey=" + Uri.EscapeDataString(aApiKey);
		}

		/// <summary>
		/// The RSS feed: the newest packets and what the showcases list, newest first. No search says
		/// what is wanted here, so each item is labelled by its name and Sonarr gets only episodes,
		/// Radarr only films. Never asks a bot or xdcc.eu.
		/// </summary>
		NewznabResponse Feed(NewznabRequest aRequest, string aApiUrl, string aApiKey)
		{
			// Other (8000) stands for a request without categories: everything
			var labels = LiveSearchCategories(aRequest.Categories);
			var showcases = Showcases.Current;
			var listed = showcases == null ? new List<ShowcaseItem>()
				: showcases.Offered().Where(i => (labels.Count == 0 || labels.Contains(i.Label)) && (aRequest.ShowOfflineBots || i.Sources.Any(s => IsConnected(s.Host)))).ToList();

			// a listed release XG has packets of is one item, with their size
			var known = listed.Count == 0 ? new Dictionary<string, List<Packet>>()
				: Webserver.Search.Packets.GetByKeys(listed.Select(i => i.Key), aRequest.ShowOfflineBots, !PassiveDcc.Enabled);
			var copies = new HashSet<Packet>(known.Values.SelectMany(p => p).Where(p => labels.Count == 0 || LabelOf(p, labels) != null));
			int wanted = aRequest.Offset <= MaxFeedOffset ? aRequest.Offset + aRequest.Limit : 0;
			var recent = Webserver.Search.Packets.GetRecent(labels, aRequest.ShowOfflineBots, !PassiveDcc.Enabled, wanted + copies.Count);
			var packets = new Queue<Packet>(recent.Packets.Where(p => p != null && !copies.Contains(p) && !string.IsNullOrWhiteSpace(PacketTitle(p))));
			// a pack that came after the item is as new as any other packet
			var showcase = new Queue<(ShowcaseItem Item, Packet Packet, DateTime Date)>(listed.Select(i =>
			{
				List<Packet> same;
				var packet = known.TryGetValue(i.Key, out same) ? ShowcaseResolver.Best(i, same) : null;
				return (i, packet, packet != null && packet.LastUpdated.ToUniversalTime() > i.Since ? packet.LastUpdated.ToUniversalTime() : i.Since);
			}).OrderByDescending(i => i.Item3));

			var items = new List<NewznabItem>();
			while (items.Count < wanted && packets.Count + showcase.Count > 0)
			{
				if (showcase.Count == 0 || (packets.Count > 0 && packets.Peek().LastUpdated.ToUniversalTime() > showcase.Peek().Date))
				{
					var packet = packets.Dequeue();
					var item = CreateItem(packet, new[] { CategoryOf(LabelOf(packet, labels)) });
					item.DownloadUrl = DownloadUrl(aApiUrl, packet.Guid, Fingerprint(packet), aApiKey);
					items.Add(item);
				}
				else
				{
					var (item, packet, date) = showcase.Dequeue();
					items.Add(new NewznabItem
					{
						Guid = item.Guid,
						// the first showcase to list it chose the spelling, the packet is what is downloaded
						Title = packet != null ? ReleaseLabel.JoinEpisode(PacketTitle(packet)) : item.Title,
						Description = "Showcase " + string.Join("; ", item.Sources.Select(s => s.Nick + " in " + s.Channel + " on " + s.Host)) + ", posted " + item.Posted.ToString("dd/MM", CultureInfo.InvariantCulture),
						// 0 is an unknown size to the *Arrs, which skip their size checks then; Prowlarr drops an item without one
						Size = packet != null ? PacketSize(packet) : 0,
						// not the day the bot wrote: a *Arr reads no further than the first date before its last sync
						PublishDate = date,
						Categories = new[] { CategoryOf(item.Label) },
						DownloadUrl = DownloadUrl(aApiUrl, item.Guid, Fingerprint(item), aApiKey)
					});
				}
			}
			int total = recent.Total - copies.Count + listed.Count;
			var page = items.Skip(aRequest.Offset).ToList();
			Log.Info("Newznab " + aRequest.Function + " (recent) returned " + page.Count + " of " + total);
			return NewznabResponse.Xml(NewznabXml.Results(page, aRequest.Offset, total, aApiUrl));
		}

		static bool IsConnected(string aHost)
		{
			var server = Webserver.Search.Packets.Servers.Server(aHost);
			return server != null && server.Connected;
		}

		/// <summary>
		/// The label of a packet in a feed of these labels, null when it is none of them; as Packets.GetRecent.
		/// </summary>
		static string LabelOf(Packet aPacket, List<string> aLabels)
		{
			string label = ReleaseLabel.Parse(PacketTitle(aPacket)).Label;
			if (aLabels.Count == 0 || aLabels.Contains(label))
			{
				return label;
			}
			return aLabels.Contains(ReleaseLabel.Music) && FileKind.Of(PacketTitle(aPacket)) == FileKind.Archive ? ReleaseLabel.Music : null;
		}

		static int CategoryOf(string aLabel)
		{
			switch (aLabel)
			{
				case ReleaseLabel.Tv:
					return NewznabRequest.CategoryTv;
				case ReleaseLabel.Movies:
					return NewznabRequest.CategoryMovies;
				case ReleaseLabel.Music:
					return NewznabRequest.CategoryAudio;
				default:
					return NewznabRequest.CategoryOther;
			}
		}

		/// <summary>
		/// The bot groups to ask: those of the category, or all of them for a search without one.
		/// </summary>
		public static List<string> LiveSearchCategories(int[] aCategories)
		{
			var categories = new List<string>();
			if (aCategories.Contains(NewznabRequest.CategoryTv))
			{
				categories.Add("tv");
			}
			if (aCategories.Contains(NewznabRequest.CategoryMovies))
			{
				categories.Add("movies");
			}
			if (aCategories.Contains(NewznabRequest.CategoryAudio))
			{
				categories.Add("music");
			}
			return categories;
		}

		NewznabResponse Get(string aId, string aFingerprint)
		{
			Guid guid;
			if (string.IsNullOrWhiteSpace(aId))
			{
				throw new NewznabException(NewznabException.MissingParameter, "Missing parameter (id)");
			}
			if (!Guid.TryParse(aId.Trim(), out guid))
			{
				throw new NewznabException(NewznabException.IncorrectParameter, "Incorrect parameter (id)");
			}

			var packet = Webserver.Search.Packets.GetPacket(guid);
			var item = packet == null ? ShowcaseItemOf(guid, aFingerprint) : null;
			if (item != null)
			{
				packet = ShowcaseResolver.Resolve(item);
				if (packet == null)
				{
					throw new NewznabException(NewznabException.NoSuchItem, NoPack(item));
				}
				aFingerprint = null;
			}
			if (packet == null)
			{
				throw new NewznabException(NewznabException.NoSuchItem, "No such item");
			}
			// bots reuse pack numbers, so a search result may point to a different file by now
			if (!string.IsNullOrEmpty(aFingerprint) && aFingerprint != Fingerprint(packet))
			{
				Log.Warn("Newznab get " + packet.Guid + " rejected, the packet changed since it was found");
				throw new NewznabException(NewznabException.NoSuchItem, "No such item, the XG packet changed since it was found");
			}

			var nzb = new Nzb.SyntheticNzb(packet.Guid, PacketTitle(packet), PacketSize(packet));
			Log.Info("Newznab get " + packet.Guid + " '" + nzb.Title + "'");
			return new NewznabResponse
			{
				ContentType = Nzb.SyntheticNzb.ContentType,
				Body = nzb.ToBytes(),
				FileName = SafeFileName(nzb.Title) + ".nzb"
			};
		}

		/// <summary>
		/// The showcase item of a download link, null when there is none (any more).
		/// </summary>
		public static ShowcaseItem ShowcaseItemOf(Guid aGuid, string aFingerprint)
		{
			var showcases = Showcases.Current;
			var item = showcases != null ? showcases.Find(aGuid) : null;
			return item != null && (string.IsNullOrEmpty(aFingerprint) || aFingerprint == Fingerprint(item)) ? item : null;
		}

		public static string NoPack(ShowcaseItem aItem)
		{
			return "No pack found for '" + aItem.Title + "' on " + string.Join(", ", aItem.Sources.Select(s => s.Host).Distinct());
		}

		public static NewznabItem CreateItem(Packet aPacket, int[] aCategories)
		{
			return new NewznabItem
			{
				Guid = aPacket.Guid,
				Title = PacketTitle(aPacket),
				Description = PacketDescription(aPacket),
				Size = PacketSize(aPacket),
				PublishDate = PublishDate(aPacket),
				Categories = NewznabRequest.ItemCategories(Webserver.Search.Packets.KindOf(PacketTitle(aPacket)), aCategories)
			};
		}

		/// <summary>
		/// Identifies what a packet offers, to notice when a bot reuses the pack number.
		/// </summary>
		public static string Fingerprint(Packet aPacket)
		{
			return Fingerprint(PacketTitle(aPacket) + "|" + PacketSize(aPacket));
		}

		public static string Fingerprint(ShowcaseItem aItem)
		{
			return Fingerprint(aItem.Key);
		}

		static string Fingerprint(string aText)
		{
			using (var sha1 = SHA1.Create())
			{
				var hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(aText));
				return BitConverter.ToString(hash, 0, 6).Replace("-", "").ToLowerInvariant();
			}
		}

		public static string PacketTitle(Packet aPacket)
		{
			return !string.IsNullOrWhiteSpace(aPacket.RealName) ? aPacket.RealName : aPacket.Name;
		}

		public static Int64 PacketSize(Packet aPacket)
		{
			return aPacket.RealSize > 0 ? aPacket.RealSize : aPacket.Size;
		}

		static string PacketDescription(Packet aPacket)
		{
			var bot = aPacket.Parent;
			var channel = bot != null ? bot.Parent : null;
			var server = channel != null ? channel.Parent : null;
			return "XDCC #" + aPacket.Id + (bot != null ? " from " + bot.Name : "") + (channel != null ? " in " + channel.Name : "") + (server != null ? " on " + server.Name : "");
		}

		/// <summary>
		/// XG has no upload date. The best real value is the time a bot last announced the packet;
		/// if a packet was never announced the time it was last updated is used, and as a last
		/// resort the current time, because the packet is on offer right now.
		/// </summary>
		public static DateTime PublishDate(Packet aPacket)
		{
			// when the packet started to offer its file; announcements repeat, so they would make old packets look new
			var minimum = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
			if (aPacket.LastUpdated > minimum)
			{
				return aPacket.LastUpdated;
			}
			if (aPacket.LastMentioned > minimum)
			{
				return aPacket.LastMentioned;
			}
			return DateTime.UtcNow;
		}

		static string SafeFileName(string aName)
		{
			var builder = new StringBuilder();
			foreach (char c in aName ?? "")
			{
				builder.Append(char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' || c == ' ' ? c : '_');
			}
			string name = builder.ToString().Trim();
			return name.Length > 0 ? name : "xg";
		}
	}
}
