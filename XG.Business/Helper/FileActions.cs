// 
//  FileActions.cs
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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using XG.Config.Properties;
using XG.Extensions;
using XG.Model.Domain;
using log4net;

namespace XG.Business.Helper
{
	public static class FileActions
	{
		#region VARIABLES

		static readonly ILog Log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		public static Servers Servers { get; set; }

		static Files _files;
		public static Files Files
		{
			get { return _files; }
			set
			{
				if (_files != null)
				{
					_files.OnRemoved -= OnRemoveFile;
				}
				_files = value;
				if (_files != null)
				{
					_files.OnRemoved += OnRemoveFile;
				}
			}
		}

		#endregion

		#region EVENTS

		public static event EventHandler<EventArgs<Notification>> OnNotificationAdded = delegate {};

		public static void FireNotificationAdded(Notification.Types aType, AObject aObject, string aReason = null)
		{
			var eventArgs = new EventArgs<Notification>(new Notification(aType, aObject, null, aReason));
			OnNotificationAdded(null, eventArgs);
		}

		/// <summary>
		/// A completely downloaded file is about to be moved into the ready folder.
		/// Fired before the matching packets are disabled; carries the file and the matching packets.
		/// </summary>
		public static event EventHandler<EventArgs<XG.Model.Domain.File, Packet[]>> OnFileFinishing = delegate {};

		/// <summary>
		/// A file was finished. Carries the file, the matching packets, the ready path
		/// and whether the file could be moved there.
		/// </summary>
		public static event EventHandler<EventArgs<XG.Model.Domain.File, Packet[], string, bool>> OnFileFinished = delegate {};

		static void FireFileFinishing(XG.Model.Domain.File aFile, Packet[] aPackets)
		{
			try
			{
				OnFileFinishing(null, new EventArgs<XG.Model.Domain.File, Packet[]>(aFile, aPackets));
			}
			catch (Exception ex)
			{
				Log.Error("FireFileFinishing(" + aFile + ")", ex);
			}
		}

		static void FireFileFinished(XG.Model.Domain.File aFile, Packet[] aPackets, string aReadyPath, bool aSuccess)
		{
			try
			{
				OnFileFinished(null, new EventArgs<XG.Model.Domain.File, Packet[], string, bool>(aFile, aPackets, aReadyPath, aSuccess));
			}
			catch (Exception ex)
			{
				Log.Error("FireFileFinished(" + aFile + ")", ex);
			}
		}

		#endregion

		#region FILE

		/// <summary>
		/// Optional: the folder a finished file goes to instead of the ready folder, null or empty for the ready folder.
		/// </summary>
		public static Func<XG.Model.Domain.File, Packet[], string> ReadyFolderResolver { get; set; }

		/// <summary>
		/// Optional: whether a packet whose file differs from the part another bot sent starts it again
		/// without the part, instead of being disabled (CompatJobTracker.RestartsFile).
		/// </summary>
		public static Func<Packet, bool> RestartsFile { get; set; }

		static string ReadyFolder(XG.Model.Domain.File aFile, Packet[] aPackets)
		{
			var resolver = ReadyFolderResolver;
			if (resolver != null)
			{
				try
				{
					string folder = resolver(aFile, aPackets);
					if (!string.IsNullOrEmpty(folder))
					{
						if (!folder.EndsWith("" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
						{
							folder += Path.DirectorySeparatorChar;
						}
						Directory.CreateDirectory(folder);
						return folder;
					}
				}
				catch (Exception ex)
				{
					Log.Error("ReadyFolder(" + aFile + ") using the ready folder", ex);
				}
			}
			return Settings.Default.ReadyPath;
		}

		public static XG.Model.Domain.File TryGetFile(string aName, Int64 aSize)
		{
			string name = XG.Model.Domain.Helper.ShrinkFileName(aName, aSize);
			foreach (var file in Files.All)
			{
				if (file.TmpName == name)
				{
					// lets check if the directory is still on the harddisk
					if (!System.IO.File.Exists(Settings.Default.TempPath + file.TmpName))
					{
						Log.Warn("TryGetFile(" + aName + ", " + aSize + ") " + file + " is missing ");
						Files.Remove(file);
						break;
					}
					return file;
				}
			}
			return null;
		}

		public static XG.Model.Domain.File GetFileOrCreateNew(string aName, Int64 aSize)
		{
			var tFile = TryGetFile(aName, aSize);
			if (tFile != null)
			{
				return tFile;
			}

			tFile = new XG.Model.Domain.File(aName, aSize);
			try
			{
				System.IO.File.Create(Settings.Default.TempPath + tFile.TmpName).Close();
				Files.Add(tFile);
			}
			catch (Exception ex)
			{
				Log.Fatal("GetFileOrCreateNew(" + aName + ", " + aSize + ")", ex);
				tFile = null;
			}

			return tFile;
		}

		static void OnRemoveFile(object aSender, EventArgs<AObject, AObject> aEventArgs)
		{
			if (aEventArgs.Value2 is XG.Model.Domain.File)
			{
				var file = (XG.Model.Domain.File)aEventArgs.Value2;
				Log.Info("RemoveFile(" + file + ")");
				FileSystem.DeleteFile(Settings.Default.TempPath + file.TmpName);
			}
		}

		#endregion

		#region FINISH FILE

		public static bool IsFile(Packet aPacket, XG.Model.Domain.File aFile)
		{
			if (!string.IsNullOrEmpty(aPacket.RealName) && XG.Model.Domain.Helper.ShrinkFileName(aPacket.RealName, aPacket.RealSize) == aFile.TmpName)
			{
				return true;
			}
			if (string.IsNullOrEmpty(aPacket.Name))
			{
				return false;
			}
			if (XG.Model.Domain.Helper.ShrinkFileName(aPacket.Name, aPacket.Size) == aFile.TmpName)
			{
				return true;
			}
			// a packet never offered (the same file on another bot) knows only the listing's size, which
			// is rounded ("350M"): the same shrunk name and a size within 5%. Only for a name that keeps
			// enough of itself when shrunk: "進撃の巨人 - 01.mkv" shrinks to "01mkv", like many others
			if (!string.IsNullOrEmpty(aPacket.RealName))
			{
				return false;
			}
			return IsSameName(aPacket.Name, aFile.Name) && Math.Abs(aPacket.Size - aFile.Size) <= aFile.Size / 20;
		}

		/// <summary>the same name once shrunk, for names that keep enough of themselves</summary>
		public static bool IsSameName(string aName1, string aName2)
		{
			string name = ShrunkName(aName1);
			return name.Length >= MinShrunkName && name == ShrunkName(aName2);
		}

		const int MinShrunkName = 10;

		static string ShrunkName(string aName)
		{
			string shrunk = XG.Model.Domain.Helper.ShrinkFileName(aName, 0);
			return shrunk.Length > 2 ? shrunk.Substring(0, shrunk.Length - 2) : "";
		}

		// finished files whose Download Folder lacks space (Minimum Free Space), with their packets,
		// which are disabled already: they stay in the Temporary Folder until it has. Without packets
		// (null) one found complete at the start, not finished yet (FinishFileLater)
		static readonly Dictionary<XG.Model.Domain.File, Packet[]> WaitingMoves = new Dictionary<XG.Model.Domain.File, Packet[]>();

		/// <summary>
		/// Moves the finished files that waited for space, those that fit now (Job.FreeSpaceCheck).
		/// </summary>
		public static void RetryWaitingMoves()
		{
			// a copy to another disk can take longer than the 5 seconds between two checks
			if (Interlocked.Exchange(ref _retrying, 1) == 1)
			{
				return;
			}
			try
			{
				XG.Model.Domain.File[] waiting;
				lock (WaitingMoves)
				{
					waiting = WaitingMoves.Keys.ToArray();
				}
				foreach (var file in waiting)
				{
					FinishFile(file);
				}
			}
			finally
			{
				Interlocked.Exchange(ref _retrying, 0);
			}
		}

		static int _retrying;

		/// <summary>
		/// Finishes a complete file at the next check (Job.FreeSpaceCheck), not now: at the start the
		/// SABnzbd API, which names the category folders (ReadyFolderResolver), is not running yet.
		/// </summary>
		public static void FinishFileLater(XG.Model.Domain.File aFile)
		{
			lock (WaitingMoves)
			{
				if (!WaitingMoves.ContainsKey(aFile))
				{
					WaitingMoves[aFile] = null;
				}
			}
		}

		/// <summary>the size of the finished files waiting for space in the Download Folder</summary>
		public static long WaitingMoveBytes()
		{
			lock (WaitingMoves)
			{
				return WaitingMoves.Keys.Sum(f => Math.Max(0, f.Size));
			}
		}

		public static void FinishFile(XG.Model.Domain.File aFile)
		{
			lock (aFile)
			{
				if (aFile.MissingSize > 0)
				{
					return;
				}

				// moved already, or removed with its part (also while it waited for space)
				if (Files == null || !Files.All.Contains(aFile))
				{
					Packet[] packets;
					bool waited;
					lock (WaitingMoves)
					{
						waited = WaitingMoves.TryGetValue(aFile, out packets);
						WaitingMoves.Remove(aFile);
					}
					if (waited)
					{
						// its SABnzbd job would be Moving forever
						Log.Warn("FinishFile(" + aFile + ") was removed while it waited for space in the Download Folder");
						FireFileFinished(aFile, packets ?? new Packet[0], "", false);
					}
					return;
				}

				Packet[] waitingPackets;
				bool retry;
				lock (WaitingMoves)
				{
					retry = WaitingMoves.TryGetValue(aFile, out waitingPackets) && waitingPackets != null;
				}

				List<Packet> matchedPackets;
				if (retry)
				{
					matchedPackets = waitingPackets.ToList();
				}
				else
				{
					#region DISABLE ALL MATCHING PACKETS

					// the same file: the same shrunk name and the same size, as the temporary file is named
					matchedPackets = (from server in Servers.All from channel in server.Channels from bot in channel.Bots from packet in bot.Packets where packet.Enabled && IsFile(packet, aFile) select packet).ToList();
					FireFileFinishing(aFile, matchedPackets.ToArray());
					foreach (Packet tPack in matchedPackets)
					{
						Log.Info("FinishFile(" + aFile + ") disabling " + tPack + " from " + tPack.Parent);
						tPack.Enabled = false;
						tPack.Commit();
					}

					#endregion
				}

				string tmpPath = Settings.Default.TempPath + aFile.TmpName;
				string readyFolder = ReadyFolder(aFile, matchedPackets.ToArray());

				// Minimum Free Space: a move to another disk copies, so it waits instead of failing
				string noSpace = FreeSpace.MoveDoesNotFit(readyFolder, aFile.Size);
				if (noSpace != null)
				{
					lock (WaitingMoves)
					{
						WaitingMoves[aFile] = matchedPackets.ToArray();
					}
					if (!retry)
					{
						Log.Warn("FinishFile(" + aFile + ") waits for space: " + noSpace + "; the file stays in the Temporary Folder until there is");
					}
					return;
				}
				if (retry)
				{
					lock (WaitingMoves)
					{
						WaitingMoves.Remove(aFile);
					}
					Log.Info("FinishFile(" + aFile + ") there is space in " + readyFolder + " now, moving the file");
				}
				// cleaned again: a file stored before names were cleaned of command line syntax keeps its name
				string name = XG.Model.Domain.Helper.RemoveBadCharsFromFileName(aFile.Name);
				string readyPath = FileSystem.FreeFileName(readyFolder + name);
				if (readyPath != readyFolder + name)
				{
					Log.Warn("FinishFile(" + aFile + ") " + aFile.Name + " already exists, saving as " + readyPath);
				}

				try
				{
					string error;
					if (FileSystem.MoveFile(tmpPath, readyPath, out error))
					{
						Files.Remove(aFile);
						FireFileFinished(aFile, matchedPackets.ToArray(), readyPath, true);

						// great, all went right, so lets check what we can do with the file
						var thread = new Thread(() =>
						{
							// an unhandled exception in any thread ends the whole process
							try
							{
								HandleFile(readyPath);
							}
							catch (Exception ex)
							{
								Log.Fatal("HandleFile(" + readyPath + ")", ex);
							}
						});
						thread.Name = "HandleFile|" + aFile.Name;
						thread.Start();
					}
					else
					{
						string reason = "cant move the file to " + readyPath + ": " + error;
						Log.Fatal("FinishFile(" + aFile + ") " + reason);
						FireFileFinished(aFile, matchedPackets.ToArray(), readyPath, false);

						FireNotificationAdded(Notification.Types.FileFinishFailed, aFile, reason);
					}
				}
				catch (Exception ex)
				{
					Log.Fatal("FinishFile(" + aFile + ") cant finish file", ex);
					FireFileFinished(aFile, matchedPackets.ToArray(), readyPath, false);

					FireNotificationAdded(Notification.Types.FileFinishFailed, aFile, "cant finish file: " + ex.Message);
				}
			}
		}

		/// <summary>
		/// How long a file handler's regex may take: the owner writes it, the bot the file name.
		/// </summary>
		public static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

		/// <summary>
		/// Whether a file handler runs on a file: its regex against the file's full path, ignoring case.
		/// </summary>
		/// <exception cref="RegexMatchTimeoutException">after RegexTimeout</exception>
		public static bool HandlerMatches(string aPath, string aRegex)
		{
			return Regex.IsMatch(aPath, aRegex, RegexOptions.IgnoreCase, RegexTimeout);
		}

		static void HandleFile(string aFile)
		{
			if (!String.IsNullOrEmpty(aFile))
			{
				foreach (FileHandler handler in Settings.Default.GetFileHandlers())
				{
					try
					{
						if (HandlerMatches(aFile, handler.Regex))
						{
							RunFileHandlerProcess(handler.Process, aFile);
						}
					}
					catch (Exception ex)
					{
						Log.Fatal("RunFileHandler(" + aFile + ") Regex Error (" + handler.Regex + ")", ex);
					}
				}
			}
		}

		static void RunFileHandlerProcess(FileHandlerProcess aHandler, string aPath)
		{
			if (aHandler == null || String.IsNullOrEmpty(aHandler.Command) || String.IsNullOrEmpty(aHandler.Arguments))
			{
				return;
			}

			var p = new Process {Command = aHandler.Command, Arguments = FillPlaceholders(aHandler.Arguments, aPath)};

			if (p.Run())
			{
				RunFileHandlerProcess(aHandler.Next, aPath);
			}
		}

		/// <summary>
		/// The arguments of a file handler's command for a finished file. .NET splits them at spaces and
		/// tabs, with double quotes and backslashes: the file's name has neither (Helper.RemoveBadCharsFromFileName), its folder may,
		/// so the owner puts the placeholders in quotes.
		/// </summary>
		public static string FillPlaceholders(string aArguments, string aPath)
		{
			string extension = Path.GetExtension(aPath) ?? "";
			if (extension.StartsWith(".", StringComparison.Ordinal))
			{
				extension = extension.Substring(1);
			}
			return aArguments
				.Replace("%PATH%", aPath)
				.Replace("%FOLDER%", Path.GetDirectoryName(aPath))
				.Replace("%FILE%", Path.GetFileName(aPath))
				.Replace("%FILENAME%", Path.GetFileNameWithoutExtension(aPath))
				.Replace("%EXTENSION%", extension);
		}

		#endregion
	}
}
