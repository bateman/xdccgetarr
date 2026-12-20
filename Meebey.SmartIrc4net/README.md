# SmartIrc4net 0.5.0

The IRC library XG uses, as source. XG used to ship it as a binary,
`packages/smartirc4net.0.5.0/Meebey.SmartIrc4net.dll`, which XG's original
author built from his fork of the library.

- **Upstream:** <https://github.com/meebey/SmartIrc4net>, commit
  `11fcd00397d7f2fd88f890c1857511a5def8f577` (2014-05-23, "fix: Listen() should
  return when calling Disconnect()"), the last commit of
  <https://github.com/lformella/SmartIrc4net>. It is the commit the binary was
  built from: the binary is version 0.5.0.0, its `Disconnect()` contains that
  fix, and it has none of the types of the channel mode rewrite that follows it
  upstream (`aa3beb8`). Its public API is the same as this source's, apart from
  the parts left out below.
- **License:** GNU Lesser General Public License 2.1 or later, [LICENSE](LICENSE)
  (upstream's, unchanged). Every file keeps its upstream header; the one changed,
  `src/IrcConnection/IrcConnection.cs`, says so in it.
- **Left out**, because XG does not use them: `src/IrcFeatures/` (the library's
  own DCC and CTCP handling; XG has its own), the empty
  `src/IrcConnection/IrcProperties.cs`, the examples, tests and build files, and
  the SOCKS/HTTP proxy support (`ProxyType.cs` and the `Proxy*` properties of
  `IrcConnection`), which needed the StarkSoftProxy library, also a binary in
  `packages/smartirc4net.0.5.0/`. XG never set a proxy.
- **Built** like upstream's Release configuration: without `LOG4NET`, so the
  library's own log lines stay compiled out, as they were in the binary. They
  would log every line sent, NickServ passwords included: `src/Logger.cs`
  stops the build if `LOG4NET` is ever defined. Upstream's compiler warnings
  (unused variables, obsolete APIs) are hidden, they are not XG's.

## Changes to the upstream source

Marked `XG:` in the code.

- **No `Thread.Abort()`** (`src/IrcConnection/IrcConnection.cs`). .NET Core and
  later throw `PlatformNotSupportedException` for it. The read, write and idle
  worker threads of a connection are stopped cooperatively instead:
  - each run of a thread gets its own stop request (a
    `CancellationTokenSource`), so a thread of an earlier connection can never
    take a later connection's start for its own;
  - the stop request ends the waits that `Thread.Sleep()` and
    `QueuedEvent.WaitOne()` were (idle worker, write thread);
  - the read thread is blocked reading the socket: `ReadThread.Stop()` closes
    the socket (shutdown, then close), which ends the read, and the read
    thread reads from the reader of its own connection only;
  - a thread that finishes because it was asked to stop never flags a
    connection error, as the threads already did while disconnecting;
  - `Stop()` waits for the thread at most 5 seconds (`ThreadStopTimeout`), then
    logs a warning (logger `Meebey.SmartIrc4net`, the library's only log line,
    hence the log4net reference) and leaves it behind; all three are
    background threads.

  `Disconnect()` keeps its events (`OnDisconnecting`, then the threads stop,
  then `OnDisconnected`). It stops the read thread first: closing the socket
  also frees a send stuck on a full buffer, which the idle worker and the write
  thread could be waiting for. So `Listen()` returns and the
  connection error and reconnect logic work as before. A thread that was
  aborted used to stop wherever it was, possibly in the middle of writing a
  line; now it finishes the line it is writing.
