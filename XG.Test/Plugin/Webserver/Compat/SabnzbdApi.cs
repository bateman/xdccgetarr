//
//  SabnzbdApi.cs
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
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XG.Business.Helper;
using XG.Model.Domain;
using XG.Plugin.Webserver.Compat.Newznab;
using XG.Plugin.Webserver.Compat.Nzb;
using XG.Plugin.Webserver.Compat.Sabnzbd;

namespace XG.Test.Plugin.Webserver.Compat
{
	[TestFixture]
	public class SabnzbdApi
	{
		CompatTestData _data;
		string _dir;
		string _readyPath;
		CompatJobStore _store;
		CompatJobTracker _tracker;
		SabnzbdHandler _handler;

		[SetUp]
		public void SetUp()
		{
			_data = new CompatTestData();
			_dir = Path.Combine(Path.GetTempPath(), "xg-compat-test-" + Guid.NewGuid().ToString("N"));
			_readyPath = Path.Combine(_dir, "dl") + Path.DirectorySeparatorChar;
			Directory.CreateDirectory(_readyPath);
			_store = new CompatJobStore(Path.Combine(_dir, "arr-jobs.json"));
			StartTracker();
		}

		[TearDown]
		public void TearDown()
		{
			Directory.Delete(_dir, true);
		}

		void StartTracker()
		{
			_tracker = new CompatJobTracker(_store, XG.Plugin.Webserver.Search.Packets.GetPacket, () => _readyPath);
			// as XG starts without XG_JOB_FOLDER_CATEGORIES: music
			_tracker.JobFolders = JobFolders.FromVariable(null);
			_tracker.Start();
			_handler = new SabnzbdHandler(_tracker, CompatTestData.IsValidKey, () => _readyPath);
		}

		JObject Call(byte[] aUpload, params string[] aPairs)
		{
			var pairs = aPairs.ToList();
			pairs.Add("apikey");
			pairs.Add(CompatTestData.ApiKey);
			pairs.Add("output");
			pairs.Add("json");
			return JObject.Parse(_handler.Handle(CompatTestData.Query(pairs.ToArray()), aUpload, null));
		}

		JObject Call(params string[] aPairs)
		{
			return Call(null, aPairs);
		}

		static void AssertError(JObject aResponse, string aMessagePart = null)
		{
			Assert.AreEqual(false, (bool)aResponse["status"], aResponse.ToString());
			if (aMessagePart != null)
			{
				StringAssert.Contains(aMessagePart, (string)aResponse["error"]);
			}
		}

		static byte[] NzbFor(Packet aPacket)
		{
			return new SyntheticNzb(aPacket.Guid, NewznabHandler.PacketTitle(aPacket), NewznabHandler.PacketSize(aPacket)).ToBytes();
		}

		string AddFile(Packet aPacket, string aCategory = "tv")
		{
			var response = Call(NzbFor(aPacket), "mode", "addfile", "cat", aCategory, "priority", "-100");
			Assert.AreEqual(true, (bool)response["status"], response.ToString());
			return (string)response["nzo_ids"][0];
		}

		/// <summary>
		/// What XG does when a download completed: FinishFile announces, disables and moves.
		/// </summary>
		string FinishDownload(Packet aPacket, string aFileName, int aLength)
		{
			var file = new XG.Model.Domain.File(aFileName, aLength);
			file.CurrentSize = aLength;
			file.Packet = aPacket;
			file.Packet = null;

			_tracker.FileFinishing(file, new[] { aPacket });
			aPacket.Enabled = false;
			_tracker.PacketEnabledChanged(aPacket);

			string path = _readyPath + file.Name;
			System.IO.File.WriteAllBytes(path, new byte[aLength]);
			_tracker.FileFinished(file, new[] { aPacket }, path, true);
			return path;
		}

		[Test]
		public void VersionTest()
		{
			var response = JObject.Parse(_handler.Handle(CompatTestData.Query("mode", "version"), null, null));
			Assert.AreEqual(SabnzbdHandler.CompatibilityVersion, (string)response["version"]);
		}

		[Test]
		public void AuthenticationTest()
		{
			AssertError(JObject.Parse(_handler.Handle(CompatTestData.Query("mode", "get_config"), null, null)), "API Key Required");
			AssertError(JObject.Parse(_handler.Handle(CompatTestData.Query("mode", "get_config", "apikey", "wrong"), null, null)), "API Key Incorrect");
			AssertError(JObject.Parse(_handler.Handle(CompatTestData.Query("mode", "queue", "apikey", Guid.NewGuid().ToString()), null, null)), "API Key Incorrect");
		}

		[Test]
		public void GetConfigTest()
		{
			var config = Call("mode", "get_config")["config"];
			var names = config["categories"].Select(c => (string)c["name"]).ToList();
			CollectionAssert.IsSubsetOf(new[] { "*", "tv", "movies", "music", "xg", "prowlarr" }, names);
			Assert.IsTrue(config["categories"].All(c => (string)c["dir"] == ""));

			var misc = config["misc"];
			Assert.AreEqual(_readyPath.TrimEnd(Path.DirectorySeparatorChar), (string)misc["complete_dir"]);
			Assert.AreEqual(false, (bool)misc["enable_tv_sorting"]);
			Assert.AreEqual(false, (bool)misc["enable_movie_sorting"]);
			Assert.AreEqual(false, (bool)misc["enable_date_sorting"]);
			Assert.AreEqual(false, (bool)misc["pre_check"]);
			Assert.AreEqual(0, config["sorters"].Count());
		}

		[Test]
		public void FullStatusTest()
		{
			Assert.AreEqual(_readyPath.TrimEnd(Path.DirectorySeparatorChar), (string)Call("mode", "fullstatus", "skip_dashboard", "1")["status"]["completedir"]);
		}

		[Test]
		public void UnsupportedModeTest()
		{
			AssertError(Call("mode", "shutdown"));
			AssertError(Call("mode", "pause"));
			AssertError(Call("mode", "queue", "name", "pause"));
		}

		[Test]
		public void AddFileTest()
		{
			Assert.IsFalse(_data.Episode205.Enabled);
			string id = AddFile(_data.Episode205);
			StringAssert.StartsWith(CompatJob.IdPrefix, id);
			Assert.IsTrue(_data.Episode205.Enabled, "the packet download must be started");

			// the same packet is not tracked twice
			Assert.AreEqual(id, AddFile(_data.Episode205));
			Assert.AreEqual(1, _tracker.Queue(null).Count);
		}

		#region HISTORY OF XG

		List<global::XG.DB.DownloadRecord> _ended;

		void KeepEnded()
		{
			_ended = new List<global::XG.DB.DownloadRecord>();
			_tracker.OnDownloadEnded += _ended.Add;
		}

		static string Text(global::XG.DB.DownloadRecord aDownload)
		{
			return string.Join("|", aDownload.Name, aDownload.Manual ? "manual" : aDownload.Client, aDownload.Bot, aDownload.Network, aDownload.Size, aDownload.Completed);
		}

		void StartByHand(Packet aPacket)
		{
			aPacket.Enabled = true;
			_tracker.PacketEnabledChanged(aPacket);
		}

		[Test]
		public void EveryJobThatEndsIsToldOnceTest()
		{
			KeepEnded();
			_tracker.Add(new SyntheticNzb(_data.Episode205.Guid, _data.Episode205.Name, 2000), "tv", 0, "Sonarr");
			_tracker.Add(new SyntheticNzb(_data.Movie.Guid, _data.Movie.Name, 1000), "movies", 0, "Radarr");
			Assert.IsEmpty(_ended);
			string path = FinishDownload(_data.Episode205, _data.Episode205.Name, 1999);
			Stop(_data.Movie);

			CollectionAssert.AreEqual(new[]
			{
				_data.Episode205.Name + "|Sonarr|[XG]Online|irc.test|1999|True",
				_data.Movie.Name + "|Radarr|[XG]Online|irc.test|1000|False"
			}, _ended.Select(Text));
			Assert.AreEqual(path, _ended[0].Path);
			Assert.IsNull(_ended[0].Message);
			Assert.AreEqual("tv", _ended[0].Category);
			StringAssert.StartsWith("XG stopped the download", _ended[1].Message);
			foreach (var ended in _ended)
			{
				Assert.IsNotNull(ended.NzoId);
				Assert.LessOrEqual(ended.Started, ended.Finished);
			}
		}

		[Test]
		public void AJobOfASilentOrRemovedBotIsToldOnceTest()
		{
			KeepEnded();
			AddFile(_data.Episode205);
			AddFile(_data.Movie);
			_data.Movie.Enabled = false;
			_tracker.PacketEnabledChanged(_data.Movie);
			_tracker.CheckSilentBots(DateTime.UtcNow + _tracker.SilentBotTimeout + TimeSpan.FromMinutes(1));
			_tracker.PacketEnabledChanged(_data.Episode205);
			AddFile(_data.Episode206);
			_tracker.PacketRemoved(_data.Episode206);
			Stop(_data.Episode206);

			Assert.AreEqual(3, _ended.Count);
			Assert.IsTrue(_ended.All(d => !d.Manual && !d.Completed && d.Bot == "[XG]Online"));
		}

		[Test]
		public void ADownloadStartedByHandIsToldTest()
		{
			KeepEnded();
			StartByHand(_data.Episode205);
			FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);
			StartByHand(_data.Movie);
			Stop(_data.Movie);
			StartByHand(_data.Episode206);
			_tracker.PacketRemoved(_data.Episode206);
			Stop(_data.Episode206);

			CollectionAssert.AreEqual(new[]
			{
				_data.Episode205.Name + "|manual|[XG]Online|irc.test|2000|True",
				_data.Movie.Name + "|manual|[XG]Online|irc.test|1000|False",
				_data.Episode206.Name + "|manual|[XG]Online|irc.test|2001|False"
			}, _ended.Select(Text));
			StringAssert.StartsWith("XG stopped the download", _ended[1].Message);
			Assert.IsNotNull(_ended[0].Started);
		}

		[Test]
		public void WhatTheUserOrAnAppCancelsIsNotToldTest()
		{
			KeepEnded();
			StartByHand(_data.Movie);
			_tracker.StoppedByUser(_data.Movie.Guid);
			Stop(_data.Movie);

			string id = AddFile(_data.Episode205);
			Call("mode", "queue", "name", "delete", "value", id);
			_tracker.PacketEnabledChanged(_data.Episode205);
			Assert.IsEmpty(_ended);

			// the next failure counts again
			StartByHand(_data.Movie);
			Stop(_data.Movie);
			Assert.AreEqual(1, _ended.Count);
		}

		[Test]
		public void ANewHistoryStartsWithTheJobsThereTest()
		{
			AddFile(_data.Episode205);
			FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);
			AddFile(_data.Movie);
			Stop(_data.Movie);

			foreach (bool isNew in new[] { true, false })
			{
				_tracker = new CompatJobTracker(_store, XG.Plugin.Webserver.Search.Packets.GetPacket, () => _readyPath) { TellFinishedJobs = isNew };
				KeepEnded();
				_tracker.Start();
				CollectionAssert.AreEqual(isNew ? new[] { _data.Episode205.Name, _data.Movie.Name } : new string[0], _ended.Select(d => d.Name));
			}
		}

		#endregion

		#region A FREE BOT

		void UseFreeBots()
		{
			_tracker.PacketsLike = XG.Plugin.Webserver.Search.Packets.GetLike;
		}

		// asked long enough ago to try another bot, not long enough to fail
		DateTime Slow()
		{
			return DateTime.UtcNow + _tracker.FreeBotTimeout + TimeSpan.FromSeconds(10);
		}

		string QueuedId()
		{
			return (string)Call("mode", "queue")["queue"]["slots"].Single()["nzo_id"];
		}

		[Test]
		public void EpisodesGrabbedTogetherComeFromTwoBotsTest()
		{
			UseFreeBots();
			var other = SameFile(_data.Episode206, "[XG]Free", 2050, "Some Show S02E06 720p HDTV x264-GRP.mkv");
			AddFile(_data.Episode205);
			string id = AddFile(_data.Episode206);

			Assert.IsTrue(other.Enabled);
			Assert.IsFalse(_data.Episode206.Enabled, "never two bots for one file");
			var job = _tracker.Active().Single(j => j.Id == id);
			Assert.AreEqual(other.Guid, job.PacketGuid);
			Assert.AreEqual(_data.Episode206.Name, job.Title);
			Assert.AreEqual("tv", job.Category);

			// both bots have something to do now
			var third = SameFile(_data.Episode301, "[XG]Third", 2002);
			third.Parent.Connected = false;
			AddFile(_data.Episode301);
			Assert.IsTrue(_data.Episode301.Enabled);
			Assert.IsFalse(third.Enabled, "offline");

			KeepEnded();
			FinishDownload(other, _data.Episode206.Name, 2050);
			Assert.AreEqual("[XG]Free", _ended.Single().Bot);
		}

		[Test]
		public void AWaitingJobGoesToABotThatGetsFreeTest()
		{
			UseFreeBots();
			AddFile(_data.Episode205);
			AddFile(_data.Episode206);
			var other = SameFile(_data.Episode206, "[XG]Free", 2001);
			other.Parent.State = Bot.States.Active;
			_tracker.CheckSilentBots(DateTime.UtcNow);
			Assert.IsFalse(other.Enabled, "not free");

			other.Parent.State = Bot.States.Idle;
			KeepEnded();
			_tracker.CheckSilentBots(DateTime.UtcNow);
			_tracker.PacketEnabledChanged(_data.Episode206);
			Assert.IsTrue(other.Enabled);
			Assert.IsFalse(_data.Episode206.Enabled);
			Assert.IsEmpty(_ended, "a move is no failure");
			Assert.IsTrue(_tracker.IsMoved(other.Guid), "no second On Grab");
			Assert.IsTrue(_data.Episode205.Enabled, "its turn at the first bot");
		}

		[TestCase(Bot.States.Idle)]
		[TestCase(Bot.States.Waiting)]
		public void ASlowBotIsLeftOnceTest(Bot.States aState)
		{
			UseFreeBots();
			var other = SameFile(_data.Episode205, "[XG]Free", 2000);
			string id = AddFile(_data.Episode205);
			_data.OnlineBot.State = aState;
			_tracker.CheckSilentBots(DateTime.UtcNow);
			Assert.IsTrue(_data.Episode205.Enabled, "it has some time");

			var slow = Slow();
			_tracker.CheckSilentBots(slow);
			Assert.IsTrue(other.Enabled);
			Assert.IsFalse(_data.Episode205.Enabled);
			Assert.AreEqual(id, QueuedId());

			// no way back to a bot that had its turn, but when the free one fails
			_data.OnlineBot.State = Bot.States.Idle;
			_tracker.CheckSilentBots(slow + _tracker.FreeBotTimeout + TimeSpan.FromSeconds(10));
			Assert.IsTrue(other.Enabled);
			Stop(other);
			_tracker.CheckSilentBots(slow);
			Assert.IsTrue(_data.Episode205.Enabled);
			Stop(_data.Episode205);
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single()["status"], "nobody left");
		}

		[Test]
		public void TheJobsOfTwoCategoriesMoveTogetherTest()
		{
			UseFreeBots();
			AddFile(_data.Episode205, "tv");
			AddFile(SameFile(_data.Episode205, "[XG]Free", 2000), "xg");
			_tracker.CheckSilentBots(Slow());
			Assert.AreEqual(1, _tracker.Active().Select(j => j.PacketGuid).Distinct().Count());
			Assert.AreNotEqual(_data.Episode205.Guid, _tracker.Active().First().PacketGuid);
		}

		[Test]
		public void ADownloadStartedByHandStaysOnItsBotTest()
		{
			UseFreeBots();
			var other = SameFile(_data.Episode205, "[XG]Free", 2000);
			StartByHand(_data.Movie);
			StartByHand(_data.Episode205);
			AddFile(_data.Episode205);
			_tracker.CheckSilentBots(Slow());
			Assert.IsTrue(_data.Episode205.Enabled);
			Assert.IsFalse(other.Enabled);
		}

		[Test]
		public void NoFreeBotTest()
		{
			UseFreeBots();
			int max = XG.Config.Properties.Settings.Default.MaxDownloads;
			var before = FileActions.Files;
			var other = SameFile(_data.Episode205, "[XG]Free", 2000);
			SameFile(_data.Episode205, "[XG]Size", 2500);
			AddFile(_data.Episode205);
			try
			{
				// Maximum Downloads is reached
				XG.Config.Properties.Settings.Default.MaxDownloads = 1;
				FileActions.Files = new Files();
				FileActions.Files.Add(new XG.Model.Domain.File("Running.mkv", 10) { Connected = true });
				_tracker.CheckSilentBots(Slow());
				Assert.IsFalse(other.Enabled);
				XG.Config.Properties.Settings.Default.MaxDownloads = 0;

				// all its slots are taken
				other.Parent.InfoSlotTotal = 3;
				_tracker.CheckSilentBots(Slow());
				Assert.IsFalse(other.Enabled);

				// it sends another file
				other.Parent.InfoSlotCurrent = 1;
				var more = new Packet { Id = 2, Name = "Else.mkv", Size = 5, Enabled = true };
				other.Parent.AddPacket(more);
				_tracker.CheckSilentBots(Slow());
				Assert.IsFalse(other.Enabled);
				Assert.IsTrue(_data.Episode205.Enabled, "it waits where it is");

				more.Enabled = false;
				_tracker.CheckSilentBots(Slow());
				Assert.IsTrue(other.Enabled);
			}
			finally
			{
				XG.Config.Properties.Settings.Default.MaxDownloads = max;
				FileActions.Files = before;
			}
		}

		[Test]
		public void AnotherBotsPartIsStartedAgainOnceTest()
		{
			UseFreeBots();
			var other = SameFile(_data.Episode205, "[XG]Free", 2000);
			AddFile(_data.Episode205);
			Assert.IsFalse(_tracker.RestartsFile(_data.Episode205), "its own part");
			_tracker.CheckSilentBots(Slow());
			Assert.IsTrue(_tracker.RestartsFile(other));
			Assert.IsFalse(_tracker.RestartsFile(other));
		}

		[Test]
		public void TheFinishedEventNamesTheBotThatSentTheFileTest()
		{
			var other = SameFile(_data.Episode205, "[XG]Free", 2000);
			var file = new XG.Model.Domain.File(other.Name, 2000) { Packet = other };
			file.Packet = null;
			Assert.AreEqual("[XG]Free", XG.Plugin.Webserver.Plugin.FinishedEvent(file, new[] { _data.Episode205, other }, "/dl/a.mkv", true).Bot);
		}

		#endregion

		#region THE SAME FILE ON TWO BOTS

		/// <summary>the file of another packet on a bot of its own, its name and size as that bot announces them</summary>
		Packet SameFile(Packet aPacket, string aBot, Int64 aSize, string aName = null)
		{
			var bot = new Bot { Name = aBot, Connected = true };
			aPacket.Parent.Parent.AddBot(bot);
			var packet = new Packet { Id = 1, Name = aName ?? aPacket.Name, Size = aSize, LastUpdated = DateTime.Now, LastMentioned = DateTime.Now };
			bot.AddPacket(packet);
			return packet;
		}

		void Stop(Packet aPacket)
		{
			aPacket.Enabled = false;
			_tracker.PacketEnabledChanged(aPacket);
		}

		[Test]
		public void TheSameFileFromAnotherBotIsTheSameJobTest()
		{
			var other = SameFile(_data.Episode205, "[XG]Other", 2050, "Some Show S02E05 720p HDTV x264-GRP.mkv");
			int failed = 0;
			_tracker.OnJobFailed += (job, message) => failed++;

			string id = AddFile(_data.Episode205);
			Assert.AreEqual(id, AddFile(other));
			Assert.IsFalse(other.Enabled, "the file is asked for once");
			Assert.AreEqual(1, Call("mode", "queue")["queue"]["slots"].Count());

			FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);
			Assert.AreEqual(id, (string)Call("mode", "history")["history"]["slots"].Single()["nzo_id"]);
			Assert.AreEqual(0, failed);

			// the job is over: a new grab is a new download
			Assert.AreNotEqual(id, AddFile(other));
			Assert.IsTrue(other.Enabled);
		}

		[Test]
		public void AnotherSizeOrNameIsAnotherJobTest()
		{
			string id = AddFile(_data.Episode205);
			Assert.AreNotEqual(id, AddFile(SameFile(_data.Episode205, "[XG]Bigger", 2200)));
			Assert.AreNotEqual(id, AddFile(SameFile(_data.Episode205, "[XG]Name", 2000, "Some.Show.S02E05.1080p.HDTV.x264-GRP.mkv")));
			Assert.AreEqual(3, _tracker.Queue(null).Count);
		}

		[Test]
		public void TheSameFileWhileItIsMovedTest()
		{
			var other = SameFile(_data.Episode205, "[XG]Other", 2000);
			string id = AddFile(_data.Episode205);
			_tracker.FileFinishing(new XG.Model.Domain.File(_data.Episode205.Name, 2000), new[] { _data.Episode205 });
			Stop(_data.Episode205);

			Assert.AreEqual(id, AddFile(other));
			Assert.IsFalse(_data.Episode205.Enabled || other.Enabled, "the file is there already");
		}

		[Test]
		public void TheSameFileInAnotherCategoryTest()
		{
			var other = SameFile(_data.Episode205, "[XG]Other", 2000);
			string id = AddFile(_data.Episode205, "tv");
			string second = AddFile(other, "xg");
			Assert.AreNotEqual(id, second, "a client only sees its own category");
			Assert.IsFalse(other.Enabled);

			FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);
			Assert.AreEqual("Completed", (string)Call("mode", "history", "category", "tv")["history"]["slots"].Single()["status"]);
			Assert.AreEqual("Completed", (string)Call("mode", "history", "category", "xg")["history"]["slots"].Single()["status"]);
		}

		[Test]
		public void TheOtherBotIsAskedWhenTheFirstFailsTest()
		{
			var other = SameFile(_data.Episode205, "[XG]Other", 2000);
			string id = AddFile(_data.Episode205);
			AddFile(other);

			// kept over a restart
			StartTracker();
			Stop(_data.Episode205);
			Assert.AreEqual(id, (string)Call("mode", "queue")["queue"]["slots"].Single()["nzo_id"]);
			_tracker.CheckSilentBots(DateTime.UtcNow);
			Assert.IsTrue(other.Enabled);
			Assert.IsFalse(_data.Episode205.Enabled);

			// nobody left to ask
			Stop(other);
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single()["status"]);
		}

		[Test]
		public void TheOtherBotIsAskedWhenTheFirstIsSilentTest()
		{
			var other = SameFile(_data.Episode205, "[XG]Other", 2000);
			string id = AddFile(_data.Episode205);
			AddFile(other);
			var late = DateTime.UtcNow + _tracker.SilentBotTimeout + TimeSpan.FromMinutes(1);

			Assert.AreEqual(1, _tracker.CheckSilentBots(late));
			Assert.IsFalse(_data.Episode205.Enabled);
			_tracker.CheckSilentBots(late);
			Assert.IsTrue(other.Enabled);
			Assert.AreEqual(0, _tracker.CheckSilentBots(late.AddMinutes(1)), "the other bot has its own time to answer");
			Assert.AreEqual(id, (string)Call("mode", "queue")["queue"]["slots"].Single()["nzo_id"]);
			Assert.AreEqual(1, _tracker.CheckSilentBots(late + _tracker.SilentBotTimeout + TimeSpan.FromMinutes(1)));
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single()["status"]);
		}

		[Test]
		public void NoOtherBotForAPacketTheUserStopsTest()
		{
			var other = SameFile(_data.Episode205, "[XG]Other", 2000);
			AddFile(_data.Episode205);
			AddFile(other);
			_tracker.StoppedByUser(_data.Episode205.Guid);
			Stop(_data.Episode205);
			_tracker.CheckSilentBots(DateTime.UtcNow);
			Assert.IsFalse(other.Enabled);
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single()["status"]);
		}

		[Test]
		public void AJobFollowsTheFileFromAPacketWithoutAJobTest()
		{
			// asked for in XG's own pages, so there is no job to share
			var running = SameFile(_data.Episode205, "[XG]Other", 2000);
			var before = FileActions.Files;
			FileActions.Files = new Files();
			try
			{
				var file = new XG.Model.Domain.File(running.Name, 2000) { Connected = true, Packet = running };
				FileActions.Files.Add(file);

				string id = AddFile(_data.Episode205);
				Stop(_data.Episode205);
				Assert.AreEqual(id, (string)Call("mode", "queue")["queue"]["slots"].Single()["nzo_id"]);
				FinishDownload(running, running.Name, 2000);
				Assert.AreEqual("Completed", (string)Call("mode", "history")["history"]["slots"].Single()["status"]);
			}
			finally
			{
				FileActions.Files = before;
			}
		}

		[Test]
		public void OnlyTheBotsOwnWordsAboutTheRequestInTheFailMessageTest()
		{
			_data.OnlineBot.LastMessage = "** You already requested that pack";
			_data.OnlineBot.LastMessageTime = DateTime.Now.AddHours(-1);
			AddFile(_data.Episode205);
			Stop(_data.Episode205);
			AddFile(_data.Episode206);
			_data.OnlineBot.LastMessage = "joined channel #test";
			Stop(_data.Episode206);

			foreach (var slot in Call("mode", "history")["history"]["slots"])
			{
				StringAssert.DoesNotContain("Last bot message", (string)slot["fail_message"]);
			}
		}

		#endregion

		[Test]
		public void AddFileRejectsTest()
		{
			AssertError(Call("mode", "addfile", "cat", "tv"), "No NZB");
			AssertError(Call(System.Text.Encoding.UTF8.GetBytes("<nzb><broken"), "mode", "addfile", "cat", "tv"), "Not an XG NZB");
			AssertError(Call(new SyntheticNzb(Guid.NewGuid(), "x", 1).ToBytes(), "mode", "addfile", "cat", "tv"), "Unknown XG packet");

			// the bot reused the pack number for another file
			var nzb = NzbFor(_data.Episode206);
			_data.Episode206.Name = "Other.File.mkv";
			AssertError(Call(nzb, "mode", "addfile", "cat", "tv"), "changed");
			Assert.IsFalse(_data.Episode206.Enabled);
			Assert.AreEqual(0, _tracker.Queue(null).Count);
		}

		[Test]
		public void AddUrlTest()
		{
			string url = CompatTestData.ApiUrl + "?t=get&id=" + _data.Movie.Guid + "&v=" + NewznabHandler.Fingerprint(_data.Movie) + "&apikey=" + CompatTestData.ApiKey;
			var response = Call("mode", "addurl", "name", url, "cat", "movies");
			Assert.AreEqual(true, (bool)response["status"], response.ToString());
			Assert.IsTrue(_data.Movie.Enabled);

			AssertError(Call("mode", "addurl", "name", "http://evil.test/download?id=" + _data.Movie.Guid, "cat", "movies"), "Only XG");
			AssertError(Call("mode", "addurl", "name", "not a url", "cat", "movies"));
		}

		[Test]
		public void AddUrlOfShowcaseTest()
		{
			// Prowlarr set to redirect sends the link of a showcase item, which has no packet yet
			var showcases = new XG.Business.Helper.Showcases(Path.Combine(_dir, "showcase.json"), 7);
			XG.Business.Helper.Showcases.Current = showcases;
			try
			{
				foreach (string title in new[] { "Some.Show.S02E05.720p.HDTV.x264.GRP.mkv", "Missing.Show.S02E05.mkv" })
				{
					showcases.Heard(title, "tv", DateTime.Today, new XG.Business.Helper.ShowcaseSource { Network = "lab", Host = "irc.test", Channel = "#test", Nick = "Vetrina", Query = title.Substring(0, title.IndexOf("S02") + 6) });
				}
				Func<string, string> url = title => CompatTestData.ApiUrl + "?t=get&id=" + XG.Business.Helper.Showcases.GuidOf(XG.Business.Helper.ReleaseLabel.KeyOf(title)) + "&apikey=" + CompatTestData.ApiKey;

				AssertError(Call("mode", "addurl", "name", url("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv") + "&v=000000000000", "cat", "tv"), "Unknown XG packet");
				Assert.IsFalse(_data.Episode205.Enabled);
				var response = Call("mode", "addurl", "name", url("Some.Show.S02E05.720p.HDTV.x264.GRP.mkv"), "cat", "tv");
				Assert.AreEqual(true, (bool)response["status"], response.ToString());
				Assert.IsTrue(_data.Episode205.Enabled);

				AssertError(Call("mode", "addurl", "name", url("Missing.Show.S02E05.mkv"), "cat", "tv"), "No pack found for 'Missing.Show.S02E05.mkv' on irc.test");
				Assert.AreEqual(1, Call("mode", "queue")["queue"]["slots"].Count(), "no job that can not finish");
			}
			finally
			{
				XG.Business.Helper.Showcases.Current = null;
			}
		}

		[Test]
		public void QueueTest()
		{
			string tvId = AddFile(_data.Episode205, "tv");
			string movieId = AddFile(_data.Movie, "movies");

			var queue = Call("mode", "queue", "start", "0", "limit", "0", "category", "tv")["queue"];
			Assert.AreEqual(false, (bool)queue["paused"]);
			var slots = queue["slots"].ToList();
			Assert.AreEqual(1, slots.Count);

			var slot = slots[0];
			Assert.AreEqual(tvId, (string)slot["nzo_id"]);
			Assert.AreEqual(_data.Episode205.Name, (string)slot["filename"]);
			Assert.AreEqual("tv", (string)slot["cat"]);
			Assert.AreEqual("Queued", (string)slot["status"]);
			Assert.AreEqual("0:00:00", (string)slot["timeleft"]);
			Assert.AreEqual((double)(2000m / 1048576m), double.Parse((string)slot["mb"], System.Globalization.CultureInfo.InvariantCulture), 0.01);
			Assert.AreEqual((string)slot["mb"], (string)slot["mbleft"]);
			Assert.AreEqual("Normal", (string)slot["priority"]);

			slots = Call("mode", "queue", "category", "movies")["queue"]["slots"].ToList();
			Assert.AreEqual(movieId, (string)slots.Single()["nzo_id"]);

			Assert.AreEqual(2, Call("mode", "queue")["queue"]["slots"].Count());
			Assert.AreEqual(1, Call("mode", "queue", "start", "1", "limit", "1")["queue"]["slots"].Count());
		}

		[Test]
		public void QueueDownloadingTest()
		{
			AddFile(_data.Episode205);
			var file = new XG.Model.Domain.File(_data.Episode205.Name, 2000);
			file.CurrentSize = 500;
			file.Speed = 100;
			_data.Episode205.File = file;
			_data.Episode205.Connected = true;

			var slot = Call("mode", "queue")["queue"]["slots"][0];
			Assert.AreEqual("Downloading", (string)slot["status"]);
			Assert.AreEqual("0:00:15", (string)slot["timeleft"]);
			Assert.AreEqual(25, (int)slot["percentage"]);
		}

		[Test]
		public void CompletedHistoryTest()
		{
			string id = AddFile(_data.Episode205);
			string path = FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);

			Assert.AreEqual(0, Call("mode", "queue")["queue"]["slots"].Count());

			var history = Call("mode", "history", "start", "0", "limit", "60", "category", "tv")["history"];
			var slot = history["slots"].Single();
			Assert.AreEqual(id, (string)slot["nzo_id"]);
			Assert.AreEqual("Completed", (string)slot["status"]);
			Assert.AreEqual(path, (string)slot["storage"]);
			Assert.AreEqual(2000, (long)slot["bytes"]);
			Assert.AreEqual(_data.Episode205.Name, (string)slot["name"]);
			Assert.AreEqual("tv", (string)slot["category"]);
			Assert.AreEqual(0, Call("mode", "history", "category", "movies")["history"]["slots"].Count());
		}

		[Test]
		public void FinishingIsShownAsMovingTest()
		{
			AddFile(_data.Episode205);
			var file = new XG.Model.Domain.File(_data.Episode205.Name, 2000);
			_tracker.FileFinishing(file, new[] { _data.Episode205 });
			_data.Episode205.Enabled = false;
			_tracker.PacketEnabledChanged(_data.Episode205);

			// disabling a finishing packet is part of completing, not a failure
			var slot = Call("mode", "queue")["queue"]["slots"].Single();
			Assert.AreEqual("Moving", (string)slot["status"]);
			Assert.AreEqual(0, Call("mode", "history")["history"]["slots"].Count());
		}

		[Test]
		public void FailedHistoryAndRetryTest()
		{
			string id = AddFile(_data.Episode205);
			_data.OnlineBot.LastMessage = "XDCC SEND denied, you must be on a known channel to request a pack";
			_data.Episode205.Enabled = false;
			_tracker.PacketEnabledChanged(_data.Episode205);

			var slot = Call("mode", "history")["history"]["slots"].Single();
			Assert.AreEqual(id, (string)slot["nzo_id"]);
			Assert.AreEqual("Failed", (string)slot["status"]);
			StringAssert.Contains("XDCC SEND denied", (string)slot["fail_message"]);
			Assert.AreEqual("", (string)slot["storage"]);

			var retry = Call("mode", "retry", "value", id);
			Assert.AreEqual(true, (bool)retry["status"]);
			Assert.AreEqual(id, (string)retry["nzo_id"]);
			Assert.IsTrue(_data.Episode205.Enabled);
			Assert.AreEqual(id, (string)Call("mode", "queue")["queue"]["slots"].Single()["nzo_id"]);
			Assert.AreEqual(0, Call("mode", "history")["history"]["slots"].Count());

			AssertError(Call("mode", "retry", "value", id), "Only failed");
			AssertError(Call("mode", "retry", "value", "XG_unknown"), "Unknown job");
		}

		[Test]
		public void SilentBotFailsTest()
		{
			string id = AddFile(_data.Episode205);
			var added = DateTime.UtcNow;

			Assert.AreEqual(0, _tracker.CheckSilentBots(added.AddMinutes(10)));
			Assert.AreEqual(1, Call("mode", "queue")["queue"]["slots"].Count());

			Assert.AreEqual(1, _tracker.CheckSilentBots(added.AddMinutes(16)));
			var slot = Call("mode", "history")["history"]["slots"].Single();
			Assert.AreEqual(id, (string)slot["nzo_id"]);
			Assert.AreEqual("Failed", (string)slot["status"]);
			StringAssert.Contains("did not answer", (string)slot["fail_message"]);
			Assert.IsFalse(_data.Episode205.Enabled, "XG stops asking the silent bot");
		}

		[Test]
		public void AnsweringBotIsWaitedForTest()
		{
			AddFile(_data.Episode205);
			// e.g. a queue position; the bot may take hours then
			_data.OnlineBot.LastMessage = "** All Slots Full, Added you to the main queue in position 7";

			Assert.AreEqual(0, _tracker.CheckSilentBots(DateTime.UtcNow.AddHours(5)));
			Assert.AreEqual(1, Call("mode", "queue")["queue"]["slots"].Count());
		}

		[Test]
		public void BusyBotIsNotSilentTest()
		{
			AddFile(_data.Episode205);
			var start = DateTime.UtcNow;
			// the bot sends another packet first, XG asks for this one afterwards
			_data.Episode206.Connected = true;
			Assert.AreEqual(0, _tracker.CheckSilentBots(start.AddMinutes(30)));
			_data.Episode206.Connected = false;

			Assert.AreEqual(0, _tracker.CheckSilentBots(start.AddMinutes(40)), "the silence starts after the other transfer");
			Assert.AreEqual(1, _tracker.CheckSilentBots(start.AddMinutes(46)));
		}

		[Test]
		public void PausedForFreeSpaceTest()
		{
			AddFile(_data.Episode205);
			AddFile(_data.Movie, "movies");
			_data.Movie.File = new XG.Model.Domain.File(_data.Movie.Name, 2000) { CurrentSize = 500 };
			_data.Movie.Connected = true;
			var disks = new XG.Test.Business.Helper.FakeDisks().Install().Pause();
			try
			{
				// SABnzbd's own pause, as Sonarr reads it; the running transfer goes on
				var queue = Call("mode", "queue")["queue"];
				Assert.AreEqual(true, (bool)queue["paused"]);
				Assert.AreEqual("Paused", (string)queue["status"]);
				var slots = queue["slots"].ToDictionary(s => (string)s["cat"], s => (string)s["status"]);
				Assert.AreEqual("Paused", slots["tv"]);
				Assert.AreEqual("Downloading", slots["movies"]);
			}
			finally
			{
				disks.Uninstall();
			}
			var resumed = Call("mode", "queue")["queue"];
			Assert.AreEqual(false, (bool)resumed["paused"]);
			Assert.AreEqual("Downloading", (string)resumed["status"]);
			Assert.AreEqual("Queued", (string)resumed["slots"].Single(s => (string)s["cat"] == "tv")["status"]);
			_data.Movie.Connected = false;
		}

		[Test]
		public void TheSilentBotTimerStopsWhilePausedTest()
		{
			AddFile(_data.Episode205);
			var added = DateTime.UtcNow;
			var disks = new XG.Test.Business.Helper.FakeDisks().Install().Pause();
			try
			{
				// XG asks no bot while paused: an hour of it fails nothing
				Assert.AreEqual(0, _tracker.CheckSilentBots(added.AddMinutes(10)));
				Assert.AreEqual(0, _tracker.CheckSilentBots(added.AddMinutes(60)));
			}
			finally
			{
				disks.Uninstall();
			}
			// from the resume on, the whole timeout again
			Assert.AreEqual(0, _tracker.CheckSilentBots(added.AddMinutes(74)));
			Assert.AreEqual(1, _tracker.CheckSilentBots(added.AddMinutes(76)));
			Assert.IsFalse(_data.Episode205.Enabled);
		}

		[Test]
		public void AHeldJobIsPausedAndNotSilentTest()
		{
			AddFile(_data.Episode205);
			AddFile(_data.Movie, "movies");
			var added = DateTime.UtcNow;
			var disks = new XG.Test.Business.Helper.FakeDisks().Install();
			try
			{
				disks.Free[disks.Temp] = 200 * XG.Test.Business.Helper.FakeDisks.MB;
				XG.Business.Helper.FreeSpace.Hold(_data.Episode205, 1000 * XG.Test.Business.Helper.FakeDisks.MB, 1000 * XG.Test.Business.Helper.FakeDisks.MB);
				var queue = Call("mode", "queue")["queue"];
				Assert.AreEqual(false, (bool)queue["paused"], "only this job waits");
				var slots = queue["slots"].ToDictionary(s => (string)s["cat"], s => (string)s["status"]);
				Assert.AreEqual("Paused", slots["tv"]);
				Assert.AreEqual("Queued", slots["movies"]);

				// the held job's timer stops; the other job's silent bot still fails it
				Assert.AreEqual(1, _tracker.CheckSilentBots(added.AddMinutes(60)));
				Assert.AreEqual("movies", (string)Call("mode", "history")["history"]["slots"].Single()["category"]);
			}
			finally
			{
				disks.Uninstall();
			}
			Assert.IsFalse(XG.Business.Helper.FreeSpace.IsHeld(_data.Episode205));
			Assert.AreEqual("Queued", (string)Call("mode", "queue")["queue"]["slots"].Single()["status"]);
			Assert.AreEqual(0, _tracker.CheckSilentBots(added.AddMinutes(74)));
			Assert.AreEqual(1, _tracker.CheckSilentBots(added.AddMinutes(76)));
		}

		[Test]
		public void PassiveOfferFailMessageTest()
		{
			AddFile(_data.Episode205);
			_data.OnlineBot.PassiveDccTime = DateTime.Now;
			_data.Episode205.Enabled = false;
			_tracker.PacketEnabledChanged(_data.Episode205);

			var slot = Call("mode", "history")["history"]["slots"].Single();
			StringAssert.Contains("passive DCC", (string)slot["fail_message"]);
			StringAssert.Contains("XG_PASSIVE_DCC_PORTS", (string)slot["fail_message"]);
		}

		[Test]
		public void RemovedPacketFailsTest()
		{
			AddFile(_data.Episode205);
			_tracker.PacketRemoved(_data.Episode205);
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single()["status"]);
		}

		[Test]
		public void QueueDeleteTest()
		{
			string id = AddFile(_data.Episode205);
			var response = Call("mode", "queue", "name", "delete", "value", id, "del_files", "1");
			Assert.AreEqual(true, (bool)response["status"]);
			Assert.IsFalse(_data.Episode205.Enabled, "the XG download must be stopped");
			Assert.AreEqual(0, Call("mode", "queue")["queue"]["slots"].Count());
			// a cancelled job is gone, not failed
			Assert.AreEqual(0, Call("mode", "history")["history"]["slots"].Count());

			AssertError(Call("mode", "queue", "name", "delete"), "Missing job id");
		}

		[Test]
		public void HistoryDeleteKeepsFileTest()
		{
			string id = AddFile(_data.Episode205);
			string path = FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);

			var response = Call("mode", "history", "name", "delete", "value", id, "del_files", "0", "archive", "1");
			Assert.AreEqual(true, (bool)response["status"]);
			Assert.AreEqual(0, Call("mode", "history")["history"]["slots"].Count());
			Assert.IsTrue(System.IO.File.Exists(path), "an imported file must not be deleted");
		}

		[Test]
		public void HistoryDeleteWithFilesTest()
		{
			string id = AddFile(_data.Episode205);
			string path = FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);
			string other = _readyPath + "unrelated.mkv";
			System.IO.File.WriteAllBytes(other, new byte[10]);

			Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
			Assert.IsFalse(System.IO.File.Exists(path));
			Assert.IsTrue(System.IO.File.Exists(other));
		}

		[Test]
		public void HistoryDeleteNeverLeavesReadyFolderTest()
		{
			string id = AddFile(_data.Episode205);
			FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);

			// tamper with the stored path; a delete must stay inside the ready folder
			string outside = Path.Combine(_dir, "outside.mkv");
			System.IO.File.WriteAllBytes(outside, new byte[2000]);
			var json = System.IO.File.ReadAllText(_store.Path).Replace(_readyPath.Replace("\\", "\\\\") + _data.Episode205.Name, outside.Replace("\\", "\\\\"));
			System.IO.File.WriteAllText(_store.Path, json);
			StartTracker();

			Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
			Assert.IsTrue(System.IO.File.Exists(outside));
		}

		[Test]
		public void PersistenceTest()
		{
			string completedId = AddFile(_data.Episode205);
			string path = FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);
			string activeId = AddFile(_data.Episode206, "tv");
			string movieId = AddFile(_data.Movie, "movies");

			// restart
			StartTracker();

			Assert.AreEqual(completedId, (string)Call("mode", "history")["history"]["slots"].Single()["nzo_id"]);
			Assert.AreEqual(path, (string)Call("mode", "history")["history"]["slots"].Single()["storage"]);
			CollectionAssert.AreEquivalent(new[] { activeId, movieId }, Call("mode", "queue")["queue"]["slots"].Select(s => (string)s["nzo_id"]));
		}

		[Test]
		public void RestartReconcileTest()
		{
			string finishedId = AddFile(_data.Episode205);
			string stoppedId = AddFile(_data.Episode206);
			string missingId = AddFile(_data.Episode301);

			// while XG was down: one download was finished by the startup recovery,
			// one was stopped and one packet vanished
			System.IO.File.WriteAllBytes(_readyPath + _data.Episode205.Name, new byte[2000]);
			_data.Episode205.Enabled = false;
			_data.Episode206.Enabled = false;
			_data.OnlineBot.RemovePacket(_data.Episode301);

			StartTracker();

			var history = Call("mode", "history")["history"]["slots"].ToDictionary(s => (string)s["nzo_id"]);
			Assert.AreEqual("Completed", (string)history[finishedId]["status"]);
			Assert.AreEqual(_readyPath + _data.Episode205.Name, (string)history[finishedId]["storage"]);
			Assert.AreEqual("Failed", (string)history[stoppedId]["status"]);
			Assert.AreEqual("Failed", (string)history[missingId]["status"]);
			Assert.AreEqual(0, Call("mode", "queue")["queue"]["slots"].Count());
		}

		[Test]
		public void RestartWithAMoveWaitingForSpaceTest()
		{
			string id = AddFile(_data.Episode205);
			var file = new XG.Model.Domain.File(_data.Episode205.Name, 2000) { CurrentSize = 2000 };
			_tracker.FileFinishing(file, new[] { _data.Episode205 });
			_data.Episode205.Enabled = false;
			_tracker.PacketEnabledChanged(_data.Episode205);
			var oldFiles = XG.Business.Helper.FileActions.Files;
			try
			{
				// XG stopped while the file waited in the Temporary Folder; after the start it knows no packet
				XG.Business.Helper.FileActions.Files = new XG.Model.Domain.Files();
				var restored = new XG.Model.Domain.File(_data.Episode205.Name, 2000) { CurrentSize = 2000 };
				XG.Business.Helper.FileActions.Files.Add(restored);
				StartTracker();
				Assert.AreEqual("Moving", (string)Call("mode", "queue")["queue"]["slots"].Single()["status"], "not failed");
				Assert.AreEqual(0, Call("mode", "history")["history"]["slots"].Count());

				// moved at a later check, with no packet
				string path = _readyPath + restored.Name;
				System.IO.File.WriteAllBytes(path, new byte[2000]);
				_tracker.FileFinished(restored, new XG.Model.Domain.Packet[0], path, true);
				var slot = Call("mode", "history")["history"]["slots"].Single();
				Assert.AreEqual(id, (string)slot["nzo_id"]);
				Assert.AreEqual("Completed", (string)slot["status"]);
				Assert.AreEqual(path, (string)slot["storage"]);
			}
			finally
			{
				XG.Business.Helper.FileActions.Files = oldFiles;
			}

			// without the file, as before: failed
			string other = AddFile(_data.Episode206);
			_tracker.FileFinishing(new XG.Model.Domain.File(_data.Episode206.Name, 2001), new[] { _data.Episode206 });
			_data.Episode206.Enabled = false;
			StartTracker();
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single(s => (string)s["nzo_id"] == other)["status"]);
		}

		[Test]
		public void AMoveAfterARestartGoesToTheCategoryFolderTest()
		{
			_tracker.Folders = CategoryFolders.FromVariable("tv");
			AddFile(_data.Episode205, "tv");
			_tracker.FileFinishing(new XG.Model.Domain.File(_data.Episode205.Name, 2000), new[] { _data.Episode205 });
			_data.Episode205.Enabled = false;
			_tracker.PacketEnabledChanged(_data.Episode205);
			var oldFiles = XG.Business.Helper.FileActions.Files;
			try
			{
				// after the start the file waits in the Temporary Folder and knows no packet
				var restored = new XG.Model.Domain.File(_data.Episode205.Name, 2000) { CurrentSize = 2000 };
				XG.Business.Helper.FileActions.Files = new XG.Model.Domain.Files();
				XG.Business.Helper.FileActions.Files.Add(restored);
				StartTracker();
				_tracker.Folders = CategoryFolders.FromVariable("tv");
				Assert.AreEqual(Path.Combine(_readyPath, "tv"), _tracker.ReadyFolder(restored, new XG.Model.Domain.Packet[0]));
				Assert.IsNull(_tracker.ReadyFolder(new XG.Model.Domain.File("Another.mkv", 2000), new XG.Model.Domain.Packet[0]));
			}
			finally
			{
				XG.Business.Helper.FileActions.Files = oldFiles;
			}
		}

		[Test]
		public void AnOfferBiggerThanTheDiskFailsTheJobTest()
		{
			string id = AddFile(_data.Episode205);
			XG.Business.Helper.FreeSpace.TooBig[_data.Episode205.Guid] = "The file does not fit on XG's disk: the file needs 50000 MB";
			_data.Episode205.Enabled = false;
			_tracker.PacketEnabledChanged(_data.Episode205);
			var slot = Call("mode", "history")["history"]["slots"].Single();
			Assert.AreEqual(id, (string)slot["nzo_id"]);
			Assert.AreEqual("Failed", (string)slot["status"]);
			StringAssert.StartsWith("The file does not fit on XG's disk", (string)slot["fail_message"]);
			Assert.IsFalse(XG.Business.Helper.FreeSpace.TooBig.ContainsKey(_data.Episode205.Guid));
		}

		[Test]
		public void BrokenStateFileTest()
		{
			string first = AddFile(_data.Episode205);
			AddFile(_data.Episode206);
			System.IO.File.WriteAllText(_store.Path, "{ this is not json");

			// the backup of the previous write is used
			StartTracker();
			Assert.AreEqual(first, (string)Call("mode", "queue")["queue"]["slots"].Single()["nzo_id"]);
			Assert.IsTrue(Directory.GetFiles(_dir, "arr-jobs.json.broken-*").Any(), "the broken file is kept for inspection");
		}

		[Test]
		public void CategoryFolderSettingTest()
		{
			Assert.IsNull(_tracker.CategoryFolderName("tv"), "off by default");

			_tracker.Folders = CategoryFolders.FromVariable("tv, Movies");
			Assert.AreEqual("tv", _tracker.CategoryFolderName("tv"));
			Assert.AreEqual("movies", _tracker.CategoryFolderName("movies"));
			Assert.IsNull(_tracker.CategoryFolderName("prowlarr"));

			_tracker.Folders = CategoryFolders.FromVariable("all");
			Assert.AreEqual("prowlarr", _tracker.CategoryFolderName("prowlarr"));
			Assert.AreEqual("tv-sonarr", _tracker.CategoryFolderName("tv-sonarr"));
			// categories come from the clients, only plain names become folders
			Assert.IsNull(_tracker.CategoryFolderName("*"));
			Assert.IsNull(_tracker.CategoryFolderName(".."));
			Assert.IsNull(_tracker.CategoryFolderName("../etc"));
			Assert.IsNull(_tracker.CategoryFolderName("tv/../../x"));
			Assert.IsNull(_tracker.CategoryFolderName(".hidden"));
			Assert.IsNull(_tracker.CategoryFolderName(""));

			_tracker.Folders = CategoryFolders.FromVariable("false");
			Assert.IsNull(_tracker.CategoryFolderName("tv"));
		}

		[Test]
		public void CategoryFolderRoutingTest()
		{
			_tracker.Folders = CategoryFolders.FromVariable("tv");
			AddFile(_data.Episode205, "tv");
			AddFile(_data.Movie, "movies");
			var episode = new XG.Model.Domain.File(_data.Episode205.Name, 2000);
			var movie = new XG.Model.Domain.File(_data.Movie.Name, 1000);
			_tracker.FileFinishing(episode, new[] { _data.Episode205 });
			_tracker.FileFinishing(movie, new[] { _data.Movie });

			Assert.AreEqual(Path.Combine(_readyPath, "tv"), _tracker.ReadyFolder(episode, new[] { _data.Episode205 }));
			Assert.IsNull(_tracker.ReadyFolder(movie, new[] { _data.Movie }), "movies stay in the download folder");
			// a manual download has no job
			Assert.IsNull(_tracker.ReadyFolder(new XG.Model.Domain.File(_data.Daily.Name, 3000), new[] { _data.Daily }));

			var config = Call("mode", "get_config")["config"]["categories"].ToDictionary(c => (string)c["name"]);
			Assert.AreEqual("tv", (string)config["tv"]["dir"]);
			Assert.AreEqual("", (string)config["movies"]["dir"]);
		}

		[Test]
		public void NoCategoryFolderWhereTheUisFilesAreServed()
		{
			// the download folder XG's install folder, and a client's category "ui"
			_readyPath = AppDomain.CurrentDomain.BaseDirectory;
			_tracker.Folders = CategoryFolders.FromVariable("all");
			AddFile(_data.Episode205, "ui");
			var episode = new XG.Model.Domain.File(_data.Episode205.Name, 2000);
			_tracker.FileFinishing(episode, new[] { _data.Episode205 });
			Assert.IsNull(_tracker.ReadyFolder(episode, new[] { _data.Episode205 }), "the download folder itself, never ui");
			// and get_config says so: its dir is where the files go
			var config = Call("mode", "get_config")["config"]["categories"].ToDictionary(c => (string)c["name"]);
			Assert.AreEqual("", (string)config["ui"]["dir"]);
			Assert.AreEqual("tv", (string)config["tv"]["dir"]);
		}

		[Test]
		public void RestartFindsFileInCategoryFolderTest()
		{
			string id = AddFile(_data.Episode205, "tv");
			string folder = Path.Combine(_readyPath, "tv");
			Directory.CreateDirectory(folder);
			System.IO.File.WriteAllBytes(Path.Combine(folder, _data.Episode205.Name), new byte[2000]);
			_data.Episode205.Enabled = false;

			StartTracker();

			var slot = Call("mode", "history")["history"]["slots"].Single();
			Assert.AreEqual(id, (string)slot["nzo_id"]);
			Assert.AreEqual("Completed", (string)slot["status"]);
			Assert.AreEqual(Path.Combine(folder, _data.Episode205.Name), (string)slot["storage"]);
		}

		[Test]
		public void CategoriesFromJobsTest()
		{
			AddFile(_data.Episode205, "anime");
			var names = Call("mode", "get_config")["config"]["categories"].Select(c => (string)c["name"]).ToList();
			CollectionAssert.Contains(names, "anime");
		}

		[Test]
		public void ConfiguredCategoriesBeforeAnyJobTest()
		{
			// Settings › Downloads: an *Arr can pick the category before it sent a job with it
			_tracker.Folders = new CategoryFolders(false, new[] { new CategoryFolder { Category = "anime", Folder = "Anime/Series" } });
			var config = Call("mode", "get_config")["config"]["categories"].ToDictionary(c => (string)c["name"]);
			Assert.AreEqual("Anime/Series", (string)config["anime"]["dir"]);
			Assert.AreEqual("", (string)config["tv"]["dir"]);
			CollectionAssert.Contains(Call("mode", "get_cats")["categories"].Select(c => (string)c).ToList(), "anime");
		}

		[Test]
		public void CategoryFolderMappedRoutingTest()
		{
			_tracker.Folders = new CategoryFolders(false, new[] { new CategoryFolder { Category = "tv", Folder = "Series/TV" } });
			AddFile(_data.Episode205, "TV");
			var episode = new XG.Model.Domain.File(_data.Episode205.Name, 2000);
			_tracker.FileFinishing(episode, new[] { _data.Episode205 });
			Assert.AreEqual(Path.Combine(_readyPath, "Series/TV"), _tracker.ReadyFolder(episode, new[] { _data.Episode205 }));

			// a link the owner made below the Download Folder, to another disk: followed
			string outside = Path.Combine(_dir, "outside");
			Directory.CreateDirectory(outside);
			Directory.CreateSymbolicLink(Path.Combine(_readyPath, "Series"), outside);
			Assert.AreEqual(Path.Combine(_readyPath, "Series/TV"), _tracker.ReadyFolder(episode, new[] { _data.Episode205 }));
		}

		#region JOB FOLDERS

		/// <summary>
		/// What XG does for a job of a job folder category: FinishFile asks for the folder, moves the file into it and announces.
		/// </summary>
		string FinishIntoFolder(Packet aPacket, int aLength)
		{
			var file = new XG.Model.Domain.File(aPacket.Name, aLength) { CurrentSize = aLength };
			_tracker.FileFinishing(file, new[] { aPacket });
			aPacket.Enabled = false;
			_tracker.PacketEnabledChanged(aPacket);
			string folder = _tracker.ReadyFolder(file, new[] { aPacket });
			string path = Path.Combine(folder, file.Name);
			System.IO.File.WriteAllBytes(path, new byte[aLength]);
			_tracker.FileFinished(file, new[] { aPacket }, path, true);
			return path;
		}

		[Test]
		public void MusicJobCompletesWithAFolderTest()
		{
			// Lidarr's connection test: its default category exists
			CollectionAssert.Contains(Call("mode", "get_cats")["categories"].Select(c => (string)c).ToList(), "music");
			var config = Call("mode", "get_config")["config"]["categories"].ToDictionary(c => (string)c["name"]);
			Assert.AreEqual("", (string)config["music"]["dir"], "no * at the end: job folders are on");

			_data.AddMusic();
			string id = AddFile(_data.Album, "music");
			string path = FinishIntoFolder(_data.Album, 5000);
			string folder = Path.Combine(_readyPath, "Some.Band-Some.Album-2021-WEB-FLAC");
			Assert.AreEqual(Path.Combine(folder, _data.Album.Name), path);

			var slot = Call("mode", "history", "category", "music")["history"]["slots"].Single();
			Assert.AreEqual(id, (string)slot["nzo_id"]);
			Assert.AreEqual("Completed", (string)slot["status"]);
			Assert.AreEqual(folder, (string)slot["storage"], "the folder, which Lidarr imports and Unpackerr unpacks in");
			Assert.AreEqual(5000, (long)slot["bytes"]);
			Assert.AreEqual(_data.Album.Name, (string)slot["name"]);

			// grabbed again: a folder of its own
			_data.Album.Enabled = false;
			AddFile(_data.Album, "music");
			StringAssert.StartsWith(folder + "_(1)" + Path.DirectorySeparatorChar, FinishIntoFolder(_data.Album, 5000));
		}

		[Test]
		public void MusicJobFolderInTheCategoryFolderTest()
		{
			_tracker.Folders = CategoryFolders.FromVariable("music");
			_data.AddMusic();
			AddFile(_data.Song, "music");
			string path = FinishIntoFolder(_data.Song, 7000);
			Assert.AreEqual(Path.Combine(_readyPath, "music", "Some.Band-Other.Song-2022", _data.Song.Name), path, "a single song too");
			Assert.AreEqual(Path.GetDirectoryName(path), (string)Call("mode", "history")["history"]["slots"].Single()["storage"]);
		}

		[Test]
		public void TvJobStaysAFileTest()
		{
			string id = AddFile(_data.Episode205, "tv");
			var file = new XG.Model.Domain.File(_data.Episode205.Name, 2000);
			_tracker.FileFinishing(file, new[] { _data.Episode205 });
			Assert.IsNull(_tracker.ReadyFolder(file, new[] { _data.Episode205 }), "the download folder");
			string path = FinishDownload(_data.Episode205, _data.Episode205.Name, 2000);
			Assert.AreEqual(path, (string)Call("mode", "history")["history"]["slots"].Single(s => (string)s["nzo_id"] == id)["storage"]);
			Assert.AreEqual(1, Directory.GetFileSystemEntries(_readyPath).Length, "no folder");
		}

		[Test]
		public void AMoveThatWaitsKeepsItsJobFolderTest()
		{
			_data.AddMusic();
			AddFile(_data.Album, "music");
			var file = new XG.Model.Domain.File(_data.Album.Name, 5000);
			_tracker.FileFinishing(file, new[] { _data.Album });
			// Minimum Free Space: FinishFile asks again at the next check
			string folder = _tracker.ReadyFolder(file, new[] { _data.Album });
			Assert.AreEqual(folder, _tracker.ReadyFolder(file, new[] { _data.Album }));
			Assert.AreEqual(1, Directory.GetDirectories(_readyPath).Length);

			// the move failed: the empty folder goes too
			_tracker.FileFinished(file, new[] { _data.Album }, Path.Combine(folder, file.Name), false);
			Assert.IsFalse(Directory.Exists(folder));
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single()["status"]);
		}

		[Test]
		public void HistoryDeleteWithFilesDeletesTheJobFolderTest()
		{
			_data.AddMusic();
			string id = AddFile(_data.Album, "music");
			string folder = Path.GetDirectoryName(FinishIntoFolder(_data.Album, 5000));
			// what Unpackerr unpacked
			Directory.CreateDirectory(Path.Combine(folder, "CD1"));
			System.IO.File.WriteAllBytes(Path.Combine(folder, "CD1", "01.flac"), new byte[10]);
			string other = _readyPath + "unrelated.flac";
			System.IO.File.WriteAllBytes(other, new byte[10]);

			string kept = AddFile(_data.Song, "music");
			string keptFolder = Path.GetDirectoryName(FinishIntoFolder(_data.Song, 7000));
			Call("mode", "history", "name", "delete", "value", kept, "del_files", "0");
			Assert.IsTrue(Directory.Exists(keptFolder), "only on request");

			Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
			Assert.IsFalse(Directory.Exists(folder));
			Assert.IsTrue(System.IO.File.Exists(other));
			Assert.IsTrue(Directory.Exists(_readyPath));
		}

		[Test]
		public void HistoryDeleteNeverDeletesAnotherFolderTest()
		{
			_tracker.Folders = CategoryFolders.FromVariable("tv");
			_data.AddMusic();
			string outside = Path.Combine(_dir, "outside");
			Directory.CreateDirectory(outside);
			string link = Path.Combine(_readyPath, "link");
			Directory.CreateSymbolicLink(link, outside);
			Directory.CreateDirectory(Path.Combine(_readyPath, "tv"));
			Directory.CreateDirectory(Path.Combine(_readyPath, "music"));

			// tamper with the stored folder: the download folder, a category's, one outside, a link
			foreach (string target in new[] { _readyPath, Path.Combine(_readyPath, "tv"), Path.Combine(_readyPath, "music"), outside, link, Path.Combine(_readyPath, "..") })
			{
				_data.Album.Enabled = false;
				string id = AddFile(_data.Album, "music");
				string folder = Path.GetDirectoryName(FinishIntoFolder(_data.Album, 5000));
				var json = System.IO.File.ReadAllText(_store.Path).Replace(folder.Replace("\\", "\\\\") + "\"", target.TrimEnd(Path.DirectorySeparatorChar).Replace("\\", "\\\\") + "\"");
				System.IO.File.WriteAllText(_store.Path, json);
				StartTracker();
				_tracker.Folders = CategoryFolders.FromVariable("tv");

				Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
				Assert.IsTrue(Directory.Exists(target), target);
				Assert.IsTrue(Directory.Exists(folder), "nor its own, the stored one is not it");
			}
			Assert.IsTrue(Directory.Exists(outside));
		}

		[Test]
		public void HistoryDeleteNeverDeletesTheUiFolderTest()
		{
			// the download folder above XG's install folder, whose ui folder is served to anyone
			string install = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
			_readyPath = Path.GetDirectoryName(install) + Path.DirectorySeparatorChar;
			_data.AddMusic();
			string made = null;
			// a fresh test run has no ui folder in its bin folder: make one, so there is one to protect
			string ui = Path.Combine(install, "ui");
			bool madeUi = !Directory.Exists(ui);
			Directory.CreateDirectory(ui);
			try
			{
				foreach (string target in new[] { install, ui })
				{
					_data.Album.Enabled = false;
					string id = AddFile(_data.Album, "music");
					made = Path.GetDirectoryName(FinishIntoFolder(_data.Album, 5000));
					var json = System.IO.File.ReadAllText(_store.Path).Replace(made.Replace("\\", "\\\\") + "\"", target.Replace("\\", "\\\\") + "\"");
					System.IO.File.WriteAllText(_store.Path, json);
					StartTracker();

					Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
					Assert.IsTrue(Directory.Exists(target), target);
					Directory.Delete(made, true);
				}
				Assert.IsTrue(Directory.Exists(ui));
			}
			finally
			{
				if (made != null && Directory.Exists(made))
				{
					Directory.Delete(made, true);
				}
				if (madeUi && Directory.Exists(ui) && Directory.GetFileSystemEntries(ui).Length == 0)
				{
					Directory.Delete(ui);
				}
			}
		}

		// finishes the album into its folder and points the stored folder (and its real path) to aTarget
		string TamperedAlbumJob(string aTarget)
		{
			_data.Album.Enabled = false;
			string id = AddFile(_data.Album, "music");
			string folder = Path.GetDirectoryName(FinishIntoFolder(_data.Album, 5000));
			var json = System.IO.File.ReadAllText(_store.Path).Replace(folder.Replace("\\", "\\\\") + "\"", aTarget.Replace("\\", "\\\\") + "\"");
			System.IO.File.WriteAllText(_store.Path, json);
			var folders = _tracker.Folders;
			StartTracker();
			_tracker.Folders = folders;
			return id;
		}

		[Test]
		public void HistoryDeleteOnlyInTheDownloadOrACategoryFolderTest()
		{
			_data.AddMusic();
			// a folder of the folder named after tv, which is no category folder now
			string show = Path.Combine(_readyPath, "tv", "Some Show");
			Directory.CreateDirectory(show);
			string id = TamperedAlbumJob(show);
			Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
			Assert.IsTrue(Directory.Exists(show));
		}

		[Test]
		public void HistoryDeleteNeverAboveACategoryFolderTest()
		{
			_tracker.Folders = new CategoryFolders(false, new[] { new CategoryFolder { Category = "music", Folder = "media/music" } });
			_data.AddMusic();
			string media = Path.Combine(_readyPath, "Media");
			Directory.CreateDirectory(Path.Combine(media, "music"));
			// on a file system that ignores case, Media is media
			string id = TamperedAlbumJob(Path.Combine(_readyPath, "media"));
			Directory.CreateDirectory(Path.Combine(_readyPath, "media", "music"));
			Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
			Assert.IsTrue(Directory.Exists(Path.Combine(_readyPath, "media", "music")));
			Assert.IsTrue(Directory.Exists(Path.Combine(media, "music")));
		}

		[Test]
		public void HistoryDeleteNotThroughASwappedLinkTest()
		{
			_tracker.Folders = CategoryFolders.FromVariable("music");
			_data.AddMusic();
			string id = AddFile(_data.Album, "music");
			string folder = Path.GetDirectoryName(FinishIntoFolder(_data.Album, 5000));
			// the category's folder swapped for a link to elsewhere, with a folder of the same name
			string elsewhere = Path.Combine(_dir, "elsewhere");
			Directory.CreateDirectory(Path.Combine(elsewhere, Path.GetFileName(folder)));
			System.IO.File.WriteAllBytes(Path.Combine(elsewhere, Path.GetFileName(folder), "keep.flac"), new byte[1]);
			Directory.Delete(Path.Combine(_readyPath, "music"), true);
			Directory.CreateSymbolicLink(Path.Combine(_readyPath, "music"), elsewhere);

			Call("mode", "history", "name", "delete", "value", id, "del_files", "1");
			Assert.IsTrue(System.IO.File.Exists(Path.Combine(elsewhere, Path.GetFileName(folder), "keep.flac")));
		}

		[Test]
		public void NoEmptyJobFolderLeftTest()
		{
			_data.AddMusic();
			// deleted from the queue while its move waits for space
			string id = AddFile(_data.Album, "music");
			var file = new XG.Model.Domain.File(_data.Album.Name, 5000);
			_tracker.FileFinishing(file, new[] { _data.Album });
			string folder = _tracker.ReadyFolder(file, new[] { _data.Album });
			Assert.IsTrue(Directory.Exists(folder));
			Call("mode", "queue", "name", "delete", "value", id, "del_files", "1");
			Assert.IsFalse(Directory.Exists(folder));

			// failed after a restart: the file is neither there nor in the Temporary Folder
			AddFile(_data.Song, "music");
			var song = new XG.Model.Domain.File(_data.Song.Name, 7000);
			_tracker.FileFinishing(song, new[] { _data.Song });
			folder = _tracker.ReadyFolder(song, new[] { _data.Song });
			_data.Song.Enabled = false;
			StartTracker();
			Assert.AreEqual("Failed", (string)Call("mode", "history")["history"]["slots"].Single()["status"]);
			Assert.IsFalse(Directory.Exists(folder));
		}

		[Test]
		public void RestartFindsTheJobFolderTest()
		{
			_data.AddMusic();
			string id = AddFile(_data.Album, "music");
			var file = new XG.Model.Domain.File(_data.Album.Name, 5000);
			_tracker.FileFinishing(file, new[] { _data.Album });
			string folder = _tracker.ReadyFolder(file, new[] { _data.Album });
			// moved, and XG stopped before it said so
			System.IO.File.WriteAllBytes(Path.Combine(folder, file.Name), new byte[5000]);
			_data.Album.Enabled = false;

			StartTracker();

			var slot = Call("mode", "history")["history"]["slots"].Single();
			Assert.AreEqual(id, (string)slot["nzo_id"]);
			Assert.AreEqual("Completed", (string)slot["status"]);
			Assert.AreEqual(folder, (string)slot["storage"]);

			// and after the next restart, as completed
			StartTracker();
			Assert.AreEqual(folder, (string)Call("mode", "history")["history"]["slots"].Single()["storage"]);
		}

		[Test]
		public void JobFolderCategoriesFromTheEnvironmentTest()
		{
			var folders = JobFolders.FromVariable(null);
			Assert.IsTrue(folders.Includes("music"), "music when not set");
			Assert.IsTrue(folders.Includes(" Music "));
			Assert.IsFalse(folders.Includes("tv"));
			Assert.IsFalse(folders.Includes("*"));
			Assert.IsFalse(folders.Includes(null));

			foreach (string off in new[] { "", " ", "0", "false", "FALSE" })
			{
				Assert.IsFalse(JobFolders.FromVariable(off).Includes("music"), "'" + off + "'");
			}
			foreach (string all in new[] { "1", "true", "all", "ALL" })
			{
				Assert.IsTrue(JobFolders.FromVariable(all).Includes("tv"), all);
				Assert.IsFalse(JobFolders.FromVariable(all).Includes("../x"), "only plain names");
			}

			folders = JobFolders.FromVariable("music, audiobooks;tv-4k ../x .hidden");
			CollectionAssert.AreEqual(new[] { "music", "audiobooks", "tv-4k" }, folders.Categories, "a wrong one is left out");
			Assert.IsFalse(JobFolders.FromVariable("../x").Includes("music"), "nothing right: none");
		}

		[Test]
		public void JobFolderNameTest()
		{
			Assert.AreEqual("Some.Band-Some.Album-2021-FLAC", CompatJobTracker.JobFolderName("Some.Band-Some.Album-2021-FLAC.zip", "Some.Band-Some.Album-2021-FLAC.zip"));
			// the title of the packet, without the extension of the file
			Assert.AreEqual("Some_Band_-_Album_(2021)", CompatJobTracker.JobFolderName("Some Band - Album (2021).ZIP", "x.zip"));
			Assert.AreEqual("Some.Band.2021.WEB", CompatJobTracker.JobFolderName("Some.Band.2021.WEB", "Some.Band.2021.WEB.rar"));
			// an archive the title names, sent as another one
			Assert.AreEqual("Some.Band-Album", CompatJobTracker.JobFolderName("Some.Band-Album.zip", "Some.Band-Album.rar"));
			Assert.AreEqual("Some.Band-Album", CompatJobTracker.JobFolderName("Some.Band-Album.flac", "Some.Band-Album.wav"));
			Assert.AreEqual("Some.Band-Album.Live.mkv", CompatJobTracker.JobFolderName("Some.Band-Album.Live.mkv", "x.avi"));
			Assert.AreEqual("_..", CompatJobTracker.JobFolderName("...zip", "a.zip"));
			Assert.AreEqual("_..", CompatJobTracker.JobFolderName("../", "a.zip"), "no way up");
			Assert.AreEqual(200, CompatJobTracker.JobFolderName(new string('a', 300) + ".zip", "a.zip").Length);

			// at most 200 bytes, a character never cut in two
			string wide = CompatJobTracker.JobFolderName(new string('\u97f3', 200) + ".zip", "a.zip");
			Assert.AreEqual(66, wide.Length);
			Assert.LessOrEqual(Encoding.UTF8.GetByteCount(wide), 200);
			string emoji = CompatJobTracker.JobFolderName(string.Concat(Enumerable.Repeat("\ud83c\udfb5", 120)) + ".zip", "a.zip");
			Assert.AreEqual(200, Encoding.UTF8.GetByteCount(emoji));
			Assert.IsFalse(char.IsHighSurrogate(emoji[emoji.Length - 1]), "no half of a pair at the end");

			// no format characters, which would show another name
			Assert.AreEqual("Band_-_Al_bum", CompatJobTracker.JobFolderName("Band - Al\u200bbum.zip", "a.zip"));
			Assert.AreEqual("_bmuc.zip", CompatJobTracker.JobFolderName("\u202ebmuc.zip.zip", "a.zip"));

			if (OperatingSystem.IsWindows())
			{
				Assert.AreEqual("_NUL", CompatJobTracker.JobFolderName("NUL.zip", "a.zip"));
				Assert.AreEqual("_com1.x", CompatJobTracker.JobFolderName("com1.x.zip", "a.zip"));
				Assert.AreEqual("a_b_c", CompatJobTracker.JobFolderName("a<b|c.zip", "a.zip"));
			}
		}

		[Test]
		public void ALongNonAsciiJobFolderTest()
		{
			// 600 bytes as a title: the folder is made, its name in at most 255
			var packet = new Packet { Id = 31, Name = new string('\u97f3', 200) + ".zip", Size = 100, LastMentioned = DateTime.UtcNow };
			_data.OnlineBot.AddPacket(packet);
			AddFile(packet, "music");
			var file = new XG.Model.Domain.File(packet.Name, 100);
			_tracker.FileFinishing(file, new[] { packet });
			string folder = _tracker.ReadyFolder(file, new[] { packet });
			Assert.IsTrue(Directory.Exists(folder));
			Assert.AreEqual(_readyPath.TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(folder));
			StringAssert.StartsWith("\u97f3", Path.GetFileName(folder));
		}

		[Test]
		public void AJobFolderThatCanNotBeMadeTest()
		{
			// the category's folder is a file: the file goes where it would without a job folder
			_tracker.Folders = CategoryFolders.FromVariable("music");
			System.IO.File.WriteAllText(Path.Combine(_readyPath, "music"), "");
			_data.AddMusic();
			AddFile(_data.Album, "music");
			var file = new XG.Model.Domain.File(_data.Album.Name, 5000);
			_tracker.FileFinishing(file, new[] { _data.Album });
			Assert.AreEqual(Path.Combine(_readyPath, "music"), _tracker.ReadyFolder(file, new[] { _data.Album }));
			Assert.IsNull(_tracker.Active().Single().JobFolder);
		}

		[Test]
		public void NoJobFolderInTheUiFolderTest()
		{
			// a download folder inside the ui folder (refused by the settings, here not): no folder is made there
			_readyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui", "xg-test-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
			_data.AddMusic();
			AddFile(_data.Album, "music");
			var file = new XG.Model.Domain.File(_data.Album.Name, 5000);
			_tracker.FileFinishing(file, new[] { _data.Album });
			Assert.AreEqual(_readyPath, _tracker.ReadyFolder(file, new[] { _data.Album }));
			Assert.IsFalse(Directory.Exists(_readyPath));
			Assert.IsNull(_tracker.Active().Single().JobFolder);
		}

		#endregion
	}
}
