// 
//  Packets.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
// 
//  Copyright (c) 2012 Lars Formella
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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using log4net;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Core;
using Lucene.Net.Analysis.Miscellaneous;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using XG.Business.Helper;
using XG.Extensions;
using XG.Model.Domain;

namespace XG.Plugin.Webserver.Search
{
	public static class Packets
	{
		#region VARIABLES

		static readonly ILog Log = LogManager.GetLogger(typeof(Packets));

		static Servers _servers;

		public static Servers Servers
		{
			get { return _servers; }
			set
			{
				if (_servers != null)
				{
					_servers.OnAdded -= ObjectAdded;
					_servers.OnRemoved -= ObjectRemoved;
					_servers.OnChanged -= ObjectChanged;
					_servers.OnEnabledChanged -= ObjectEnabledChanged;
				}
				_servers = value;
				if (_servers != null)
				{
					_servers.OnAdded += ObjectAdded;
					_servers.OnRemoved += ObjectRemoved;
					_servers.OnChanged += ObjectChanged;
					_servers.OnEnabledChanged += ObjectEnabledChanged;
				}
			}
		}

		static Hashtable _packets = new Hashtable();

		static IndexWriter _writer;
		static Directory _dir;
		static readonly Analyzer _analyzer = new FoldingAnalyzer();

		const int MAX_REPLACEMENTS_ONE_WILDCARD = 99;
		const int MAX_REPLACEMENTS_TWO_WILDCARDS_FIRST = 10;
		const int MAX_REPLACEMENTS_TWO_WILDCARDS_SECOND = 30;

		/// <summary>
		/// A subtitle, an info file or a picture, by the extension of its name.
		/// </summary>
		public static bool IsSideFile(string aName)
		{
			return FileKind.IsSideFile(aName);
		}

		// what a packet offers, by the extension of its name, so that a music search gets no videos and
		// an episode or movie search no music; a packet of either kind may be in an archive
		public const string KindAudio = FileKind.Audio;
		public const string KindVideo = FileKind.Video;
		public const string KindArchive = FileKind.Archive;
		public const string KindOther = FileKind.Other;

		/// <summary>
		/// audio, video, archive or other, by the last extension of a name.
		/// </summary>
		public static string KindOf(string aName)
		{
			return FileKind.Of(aName);
		}

		// more bots than offer one release
		const int MAX_COPIES = 100;

		const string SIZE_STRING = "000000000000";

		static bool _saveNeeded;

		#endregion

		#region REPOSITORY EVENTS

		static void ObjectAdded(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			// a new bot arrives with its first packets already attached, so index the whole subtree
			foreach (var packet in PacketsOf(aEventArgs.Value2))
			{
				AddToIndex(packet);
			}
		}

		static void ObjectRemoved(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			foreach (var packet in PacketsOf(aEventArgs.Value2))
			{
				RemoveFromIndex(packet);
			}
		}

		static IEnumerable<Packet> PacketsOf(AObject aObject)
		{
			var packet = aObject as Packet;
			if (packet != null)
			{
				return new[] { packet };
			}
			var objects = aObject as AObjects;
			if (objects != null)
			{
				return objects.Children.SelectMany(PacketsOf).ToArray();
			}
			return new Packet[0];
		}

		static void ObjectChanged(object aSender, EventArgs<AObject, string[]> aEventArgs)
		{
			var bot = aEventArgs.Value1 as Bot;
			if (bot != null && (aEventArgs.Value2.Contains("Connected") || aEventArgs.Value2.Contains("PassiveDccTime")))
			{
				foreach (var pack in bot.Packets)
				{
					UpdateIndex(pack);
				}
			}

			var packet = aEventArgs.Value1 as Packet;
			if (packet != null)
			{
				UpdateIndex(packet);
			}

			var file = aEventArgs.Value1 as File;
			if (file != null && file.Packet != null)
			{
				UpdateIndex(file.Packet);
			}
		}

		static void ObjectEnabledChanged (object sender, EventArgs<AObject> aEventArgs)
		{
			var packet = aEventArgs.Value1 as Packet;
			if (packet != null)
			{
				UpdateIndex(packet);
			}
		}

		#endregion

		public static void Initialize()
		{
			_dir = new RAMDirectory(); //FSDirectory.Open(new DirectoryInfo(@"C:/test_lucene"));
			_writer = new IndexWriter(_dir, new IndexWriterConfig(LuceneVersion.LUCENE_48, _analyzer)
			{
				// results with the same sort value come in the order their packets were indexed, as with Lucene 3.0:
				// one indexing thread state numbers the documents as they arrive, and only neighbouring segments are merged
				MaxThreadStates = 1,
				MergePolicy = new LogByteSizeMergePolicy()
			});
			_packets = new Hashtable();

			Packet[] packets = (from server in Servers.All from channel in server.Channels from bot in channel.Bots from packet in bot.Packets select packet).ToArray();
			foreach (var packet in packets)
			{
				AddToIndex(packet);
			}

			Save();
		}

		public static Results GetResults(Model.Domain.Search aSearch, bool aShowOfflineBots, int aStart, int aLimit, string aSort, bool aReverse)
		{
			// the near-real-time reader must be closed; every result is read before it is
			using (var reader = DirectoryReader.Open(_writer, true))
			{
				return GetResults(new IndexSearcher(reader), aSearch, aShowOfflineBots, aStart, aLimit, aSort, aReverse);
			}
		}

		static Results GetResults(IndexSearcher searcher, Model.Domain.Search aSearch, bool aShowOfflineBots, int aStart, int aLimit, string aSort, bool aReverse)
		{
			var sort = BuildSort(aSort, aReverse);

			if (aSearch.Guid == Model.Domain.Search.SearchDownloads)
			{
				var query = BuildPredefinedQuery("Connected", aShowOfflineBots);
				return GetPredefinedResults(searcher, query, sort, aStart, aLimit);
			}
			if (aSearch.Guid == Model.Domain.Search.SearchEnabled)
			{
				var query = BuildPredefinedQuery("Enabled", aShowOfflineBots);
				return GetPredefinedResults(searcher, query, sort, aStart, aLimit);
			}

			var results = new Results();
			var terms = GenerateTermsFromSearchString(aSearch.Name);

			// normal search
			if (terms.Count() == 1)
			{
				var query = BuildQuery(terms.First(), aSearch.Size, aShowOfflineBots);
				var res = GetResult(searcher, query, sort, aStart, aLimit);
				if (res.Total > 0)
				{
					results.Packets.Add(terms.First(), res.Packets);
					results.Total = res.Total;
				}
				return results;
			}

			// wildcard search
			var queries = BuildWildCardQueries(searcher, terms, aSearch.Size, aShowOfflineBots, aStart, aLimit);
			results.Total = (from query in queries select query.Total).Sum();

			foreach (var query in queries)
			{
				if (!query.Enabled)
				{
					continue;
				}

				var res = GetResult(searcher, query.Query, sort, query.Start, query.Limit);
				if (res.Packets.Any())
				{
					results.Packets.Add(query.Term, res.Packets);
				}
			}

			return results;
		}

		/// <summary>
		/// Looks up an indexed packet by guid without walking the server tree.
		/// </summary>
		public static Packet GetPacket(Guid aGuid)
		{
			return _packets[aGuid.ToString()] as Packet;
		}

		/// <summary>
		/// Splits free text into the same tokens the Name field is indexed with,
		/// so that callers can build queries which match packet names exactly.
		/// </summary>
		public static string[] AnalyzeName(string aText)
		{
			if (string.IsNullOrWhiteSpace(aText))
			{
				return new string[0];
			}

			var tokens = new List<string>();
			using (var stream = _analyzer.GetTokenStream("Name", NormalizeName(aText)))
			{
				var term = stream.AddAttribute<ICharTermAttribute>();
				stream.Reset();
				while (stream.IncrementToken())
				{
					tokens.Add(term.ToString());
				}
				stream.End();
			}
			return tokens.ToArray();
		}

		/// <summary>
		/// Searches with already analyzed tokens. Every required token and one token of each
		/// any-of group must match, a group token ending in * matches every token starting with it;
		/// no excluded token may match. Without any required token or group all packets match.
		/// Packets of bots which only offer passive DCC transfers can be left out, XG can not download them.
		/// Subtitles, info files and pictures are always left out (see IsSideFile), and so are the packets of aExcludedKinds (see KindOf).
		/// </summary>
		public static Result GetResults(IEnumerable<string> aRequired, IEnumerable<string> aExcluded, IEnumerable<string[]> aAnyOf, IEnumerable<string> aExcludedKinds, bool aShowOfflineBots, bool aHidePassiveBots, int aStart, int aLimit, string aSort, bool aReverse)
		{
			var query = new BooleanQuery();
			bool positive = false;
			foreach (string str in aRequired)
			{
				query.Add(new TermQuery(new Term("Name", str)), Occur.MUST);
				positive = true;
			}
			foreach (string[] group in aAnyOf)
			{
				var any = new BooleanQuery();
				foreach (string str in group)
				{
					if (str.EndsWith("*", StringComparison.Ordinal))
					{
						any.Add(new PrefixQuery(new Term("Name", str.Substring(0, str.Length - 1))), Occur.SHOULD);
					}
					else
					{
						any.Add(new TermQuery(new Term("Name", str)), Occur.SHOULD);
					}
				}
				query.Add(any, Occur.MUST);
				positive = true;
			}
			foreach (string str in aExcluded)
			{
				query.Add(new TermQuery(new Term("Name", str)), Occur.MUST_NOT);
			}
			if (!positive)
			{
				query.Add(new MatchAllDocsQuery(), Occur.MUST);
			}
			AddFilters(query, aShowOfflineBots, aHidePassiveBots);
			foreach (string kind in aExcludedKinds)
			{
				query.Add(new TermQuery(new Term("Kind", kind)), Occur.MUST_NOT);
			}

			using (var reader = DirectoryReader.Open(_writer, true))
			{
				return GetResult(new IndexSearcher(reader), query, BuildSort(aSort, aReverse), aStart, aLimit);
			}
		}

		/// <summary>
		/// The packets of online bots with every word of a name, for a job whose bot is busy.
		/// </summary>
		public static IEnumerable<Packet> GetLike(string aName)
		{
			var words = AnalyzeName(aName);
			return words.Length == 0 ? new Packet[0] : GetResults(words, new string[0], new string[0][], new string[0], false, !PassiveDcc.Enabled, 0, MAX_COPIES, "Name", false).Packets;
		}

		static void AddFilters(BooleanQuery aQuery, bool aShowOfflineBots, bool aHidePassiveBots)
		{
			if (!aShowOfflineBots)
			{
				aQuery.Add(new TermQuery(new Term("Online", "1")), Occur.MUST);
			}
			if (aHidePassiveBots)
			{
				aQuery.Add(new TermQuery(new Term("PassiveOnly", "1")), Occur.MUST_NOT);
			}
			// left out here and not after the search, so that a page is full and the *Arr asks for the next one
			aQuery.Add(new TermQuery(new Term("SideFile", "1")), Occur.MUST_NOT);
		}

		/// <summary>
		/// The newest packets that are one of aLabels by their name (ReleaseLabel), all without labels.
		/// Music includes the archives, as albums mostly come in one and no name tells.
		/// </summary>
		public static Result GetRecent(ICollection<string> aLabels, bool aShowOfflineBots, bool aHidePassiveBots, int aLimit)
		{
			var query = new BooleanQuery();
			query.Add(new MatchAllDocsQuery(), Occur.MUST);
			if (aLabels.Count > 0)
			{
				var any = new BooleanQuery();
				foreach (string label in aLabels)
				{
					any.Add(new TermQuery(new Term("Label", label)), Occur.SHOULD);
				}
				if (aLabels.Contains(ReleaseLabel.Music))
				{
					any.Add(new TermQuery(new Term("Kind", KindArchive)), Occur.SHOULD);
				}
				query.Add(any, Occur.MUST);
			}
			AddFilters(query, aShowOfflineBots, aHidePassiveBots);
			using (var reader = DirectoryReader.Open(_writer, true))
			{
				return GetResult(new IndexSearcher(reader), query, BuildSort("LastUpdated", true), 0, aLimit);
			}
		}

		/// <summary>
		/// The packets of each key (ReleaseLabel.KeyOf) that has any: the same release, however its name is written.
		/// </summary>
		public static Dictionary<string, List<Packet>> GetByKeys(IEnumerable<string> aKeys, bool aShowOfflineBots, bool aHidePassiveBots)
		{
			var found = new Dictionary<string, List<Packet>>();
			using (var reader = DirectoryReader.Open(_writer, true))
			{
				var searcher = new IndexSearcher(reader);
				foreach (string key in aKeys)
				{
					var query = new BooleanQuery();
					query.Add(new TermQuery(new Term("Key", key)), Occur.MUST);
					AddFilters(query, aShowOfflineBots, aHidePassiveBots);
					var packets = GetResult(searcher, query, Sort.INDEXORDER, 0, MAX_COPIES).Packets.Where(p => p != null).ToList();
					if (packets.Count > 0)
					{
						found[key] = packets;
					}
				}
			}
			return found;
		}

		/// <summary>
		/// The packets whose key starts with this text, with their total.
		/// </summary>
		public static Result GetByKeyStart(string aStart, bool aShowOfflineBots, bool aHidePassiveBots, int aLimit)
		{
			var query = new BooleanQuery();
			query.Add(new PrefixQuery(new Term("Key", aStart)), Occur.MUST);
			AddFilters(query, aShowOfflineBots, aHidePassiveBots);
			using (var reader = DirectoryReader.Open(_writer, true))
			{
				return GetResult(new IndexSearcher(reader), query, Sort.INDEXORDER, 0, aLimit);
			}
		}

		static Results GetPredefinedResults(IndexSearcher aSearcher, Query aQuery,  Sort aSort, int aStart, int aLimit)
		{
			var results = new Results();
			var res = GetResult(aSearcher, aQuery, aSort, aStart, aLimit);
			results.Packets.Add("", res.Packets);
			results.Total = res.Total;
			return results;
		}

		static Result GetResult(IndexSearcher aSercher, Query aQuery, Sort aSort, int aStart, int aLimit)
		{
			int maxResults = aStart + aLimit;
			// Lucene 4 refuses to collect no hits, so a limit of 0 reads just the total
			// (Lucene 3 gave the total when nothing matched and failed otherwise)
			TopDocs resultDocs = aSercher.Search(aQuery, null, Math.Max(maxResults, 1), aSort);
			var packets = new List<Packet>();
			for (int a = aStart; a < maxResults; a++)
			{
				if (resultDocs.TotalHits <= a)
				{
					break;
				}
				packets.Add((Packet)_packets[aSercher.Doc(resultDocs.ScoreDocs[a].Doc).Get("Guid")]);
			}
			return new Result { Total = resultDocs.TotalHits, Packets = packets };
		}

		static int GetTotalResults(IndexSearcher aSercher, Query aQuery)
		{
			return aSercher.Search(aQuery, null, 1, Sort.INDEXORDER).TotalHits;
		}

		#region BUILDER

		static IEnumerable<WildcardQuery> BuildWildCardQueries(IndexSearcher aSearcher, string[] aTerms, Int64 aSize, bool aShowOfflineBots, int aStart, int aLimit)
		{
			var queries = new List<WildcardQuery>();

			int count = 0;
			int missing = aLimit;
			foreach (string term in aTerms)
			{
				var query = BuildQuery(term, aSize, aShowOfflineBots);
				var total = GetTotalResults(aSearcher, query);
				if (total > 0)
				{
					var wq = new WildcardQuery { Enabled = true, Query = query, Term = term, Total = total };

					if (count + total <= aStart || missing == 0)
					{
						wq.Enabled = false;
					}
					else
					{
						wq.Start = aStart > count ? aStart - count : 0;
						if (wq.Total - wq.Start >= missing)
						{
							wq.Limit = missing;
							missing = 0;
						}
						else
						{
							wq.Limit = wq.Total - wq.Start;
							missing -= wq.Limit;
						}
					}

					queries.Add(wq);
					count += wq.Total;
				}
			}

			return queries;
		}

		static string[] GenerateTermsFromSearchString(string aTerm)
		{
			aTerm = aTerm.ToLower();
			if (!aTerm.Contains("**"))
			{
				return new[] { aTerm };
			}
			else
			{
				// atm we just support 2 simultanous wildcards
				int wildcardCount = new Regex("\\*\\*").Matches(aTerm).Count;
				if (wildcardCount > 2)
				{
					return new[] { aTerm };
				}

				var results = new Dictionary<int, string>();

				// split and queue the elemens
				var strings = new Queue<string>();
				if (aTerm.StartsWith("**", StringComparison.CurrentCulture))
				{
					strings.Enqueue("");
				}
				foreach (var str in aTerm.Split(new[] { "**" }, StringSplitOptions.RemoveEmptyEntries))
				{
					strings.Enqueue(str);
				}
				if (aTerm.EndsWith("**", StringComparison.CurrentCulture))
				{
					strings.Enqueue("");
				}

				// first segment
				var str1 = strings.Dequeue();
				int count = wildcardCount == 2 ? MAX_REPLACEMENTS_TWO_WILDCARDS_FIRST * MAX_REPLACEMENTS_TWO_WILDCARDS_SECOND : MAX_REPLACEMENTS_ONE_WILDCARD;
				for (int a = 1; a <= count; a++)
				{
					results.Add(a, str1);
				}

				// second segment if wanted
				if (wildcardCount == 2)
				{
					var str2 = strings.Dequeue();
					int firstCount = 1;
					int secondCount = 1;
					for (int a = 1; a <= results.Count; a++)
					{
						if (secondCount > MAX_REPLACEMENTS_TWO_WILDCARDS_SECOND)
						{
							secondCount = 1;
							firstCount++;
						}
						results[a] += firstCount.ToString("D2") + str2;
						secondCount++;
					}
				}

				// last segment
				var str3 = strings.Dequeue();
				int secondCount1 = 1;
				for (int a = 1; a <= results.Count; a++)
				{
					if (secondCount1 > (wildcardCount == 2 ? MAX_REPLACEMENTS_TWO_WILDCARDS_SECOND : MAX_REPLACEMENTS_ONE_WILDCARD))
					{
						secondCount1 = 1;
					}
					results[a] += secondCount1.ToString("D2") + str3;
					secondCount1++;
				}

				return results.Values.ToArray();
			}
		}

		static BooleanQuery BuildQuery(string aTerm, Int64 aSize, bool aShowOfflineBots)
		{
			var query = new BooleanQuery();
			// the words go through the analyzer of the names, as in NewznabRequest.Parse:
			// Some.Show, "Show:", Pokémon and [Group] match what was indexed; a - in front leaves a word out
			foreach (string word in aTerm.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
			{
				bool exclude = word.Length > 1 && word.StartsWith("-", StringComparison.Ordinal);
				foreach (string token in AnalyzeName(exclude ? word.Substring(1) : word))
				{
					query.Add(new TermQuery(new Term("Name", token)), exclude ? Occur.MUST_NOT : Occur.MUST);
				}
			}
			query.Add(TermRangeQuery.NewStringRange("Size", aSize.ToString(SIZE_STRING), null, false, true), Occur.MUST);
			if (!aShowOfflineBots)
			{
				query.Add(new TermQuery(new Term("Online", "1")), Occur.MUST);
			}
			return query;
		}

		static BooleanQuery BuildPredefinedQuery(string aName, bool aShowOfflineBots)
		{
			var query = new BooleanQuery();
			query.Add(new TermQuery(new Term(aName, "1")), Occur.MUST);
			if (!aShowOfflineBots)
			{
				query.Add(new TermQuery(new Term("Online", "1")), Occur.MUST);
			}
			return query;
		}

		static Sort BuildSort(string aSort, bool aReverse)
		{
			switch (aSort)
			{
				case "Id":
				case "Size":
				case "Speed":
				case "TimeMissing":
				case "LastMentioned":
				case "LastUpdated":
					// the field cache reads the numbers from the indexed text, as Lucene 3 did
					return new Sort(new SortField(aSort, SortFieldType.INT64, aReverse));

				default:
					// Name is tokenized: Lucene would sort by one of its words, not by the name
					return new Sort(new SortField("SortName", SortFieldType.STRING, aReverse));
			}
		}

		#endregion

		#region INDEX

		static void AddToIndex(Packet aPacket)
		{
			UpdateIndex(aPacket);
		}

		static void UpdateIndex(Packet aPacket)
		{
			try
			{
				_writer.UpdateDocument(new Term("Guid", aPacket.Guid.ToString()), PacketToDocument(aPacket));
			}
			catch (Exception ex)
			{
				// one name must not keep the web server from starting, nor end the thread that changed the packet
				Log.Error("UpdateIndex() can not index the packet " + aPacket.Guid + ", searches do not find it", ex);
				return;
			}
			// keep the lookup in sync with every indexed document, results are resolved through it
			lock (_packets.SyncRoot)
			{
				_packets[aPacket.Guid.ToString()] = aPacket;
			}
			_saveNeeded = true;
		}

		static void RemoveFromIndex(Packet aPacket)
		{
			_writer.DeleteDocuments(new TermQuery(new Term("Guid", aPacket.Guid.ToString())));
			lock (_packets.SyncRoot)
			{
				_packets.Remove(aPacket.Guid.ToString());
			}
			_saveNeeded = true;
		}

		public static void Save()
		{
			// no forced merge into one segment: searches read the writer's live reader, which sees every
			// change, and the merge policy joins the segments by itself; rewriting the whole index after
			// each round of changes allocated over 600 MB and took half a second for 100,000 packets
			if (_saveNeeded)
			{
				_writer.Commit();
				_saveNeeded = false;
			}
		}

		/// <summary>
		/// The standard analyzer of Lucene 3.0 without stop words, which also folds accents: Café, Cafe and cafe are the same word.
		/// Lucene 3.0's StandardTokenizer and StandardFilter are ClassicTokenizer and ClassicFilter since 3.1.
		/// </summary>
		sealed class FoldingAnalyzer : Analyzer
		{
			protected override TokenStreamComponents CreateComponents(string aFieldName, System.IO.TextReader aReader)
			{
				var tokenizer = new ClassicTokenizer(LuceneVersion.LUCENE_48, aReader);
				TokenStream stream = new ClassicFilter(tokenizer);
				stream = new LowerCaseFilter(LuceneVersion.LUCENE_48, stream);
				return new TokenStreamComponents(tokenizer, new ASCIIFoldingFilter(stream));
			}
		}

		static string NormalizeName(string aName)
		{
			// apostrophes are left out by most release names and searches: It's = Its
			return aName.Replace("_", " ").Replace("-", " ").Replace(".", " ").Replace("'", "").Replace("\u2019", "");
		}

		// SortName holds the whole name as one word, and Lucene 4 refuses a word over 32,766 UTF-8 bytes:
		// 4,096 characters are at most 12,288 bytes, far beyond any real name, and keep the tokenizer's buffers small
		const int MAX_INDEXED_NAME = 4096;

		static Document PacketToDocument(Packet aPacket)
		{
			var name = aPacket.RealName != null && aPacket.RealName != "" ? aPacket.RealName : aPacket.Name;
			var indexed = name.Length > MAX_INDEXED_NAME ? name.Substring(0, MAX_INDEXED_NAME) : name;

			var doc = new Document();
			doc.Add(new StringField("Guid", aPacket.Guid.ToString(), Field.Store.YES));
			doc.Add(new StringField("Id", "" + aPacket.Id, Field.Store.YES));
			doc.Add(new TextField("Name", NormalizeName(indexed), Field.Store.YES));
			doc.Add(new StringField("SortName", indexed.ToLowerInvariant(), Field.Store.NO));
			doc.Add(new StringField("Size", aPacket.Size.ToString(SIZE_STRING), Field.Store.YES));
			doc.Add(new StringField("Speed", "" + (aPacket.File != null ? aPacket.File.Speed : 0), Field.Store.YES));
			doc.Add(new StringField("TimeMissing", "" + (aPacket.File != null ? aPacket.File.TimeMissing : 0), Field.Store.YES));
			doc.Add(new StringField("LastMentioned", "" + aPacket.LastMentioned.ToTimestamp(), Field.Store.YES));
			doc.Add(new StringField("LastUpdated", "" + aPacket.LastUpdated.ToTimestamp(), Field.Store.YES));
			doc.Add(new StringField("Online", aPacket.Parent.Connected ? "1" : "0", Field.Store.YES));
			doc.Add(new StringField("PassiveOnly", aPacket.Parent.OffersPassiveDccOnly ? "1" : "0", Field.Store.YES));
			doc.Add(new StringField("SideFile", IsSideFile(name) ? "1" : "0", Field.Store.NO));
			doc.Add(new StringField("Kind", KindOf(name), Field.Store.NO));
			doc.Add(new StringField("Label", ReleaseLabel.Parse(indexed).Label, Field.Store.NO));
			doc.Add(new StringField("Key", ReleaseLabel.KeyOf(indexed), Field.Store.NO));
			doc.Add(new StringField("Enabled", aPacket.Enabled ? "1" : "0", Field.Store.YES));
			doc.Add(new StringField("Connected", aPacket.Connected ? "1" : "0", Field.Store.YES));
			return doc;
		}

		#endregion
	}
}
