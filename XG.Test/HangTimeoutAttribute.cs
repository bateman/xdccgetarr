//
//  HangTimeoutAttribute.cs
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
using System.Threading;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

/// <summary>
/// A test that hangs (a lock that never comes free) fails after the given time, and the run goes on.
/// NUnit's own Timeout did this up to NUnit 3; since NUnit 4 it is not supported on .NET and fails
/// every test it is on, and CancelAfter only cancels a token the test has to watch. The test, with
/// its SetUp and TearDown, runs on a thread of its own; one that does not end in time is left behind.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class HangTimeoutAttribute : NUnitAttribute, IWrapSetUpTearDown
{
	readonly int _milliseconds;

	public HangTimeoutAttribute(int milliseconds)
	{
		_milliseconds = milliseconds;
	}

	public TestCommand Wrap(TestCommand command)
	{
		return new HangTimeoutCommand(command, _milliseconds);
	}

	sealed class HangTimeoutCommand : DelegatingTestCommand
	{
		readonly int _milliseconds;

		public HangTimeoutCommand(TestCommand command, int milliseconds) : base(command)
		{
			_milliseconds = milliseconds;
		}

		public override TestResult Execute(TestExecutionContext context)
		{
			// a context of its own: a test left behind can not change the result reported here
			var own = new TestExecutionContext(context) { CurrentResult = context.CurrentTest.MakeTestResult() };
			TestResult result = null;
			var thread = new Thread(() =>
			{
				own.EstablishExecutionEnvironment();
				result = innerCommand.Execute(own);
			})
			{
				IsBackground = true,
				Name = "HangTimeout " + context.CurrentTest.Name
			};
			thread.Start();
			if (thread.Join(_milliseconds))
			{
				context.CurrentResult = result;
			}
			else
			{
				context.CurrentResult.SetResult(ResultState.Failure, "Test exceeded the timeout of " + _milliseconds + " ms");
			}
			return context.CurrentResult;
		}
	}
}
