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
  (upstream's, unchanged). Every file keeps its upstream header.
- **Left out**, because XG does not use them: `src/IrcFeatures/` (the library's
  own DCC and CTCP handling; XG has its own), the empty
  `src/IrcConnection/IrcProperties.cs`, the examples, tests and build files, and
  the SOCKS/HTTP proxy support (`ProxyType.cs` and the `Proxy*` properties of
  `IrcConnection`), which needed the StarkSoftProxy library, also a binary in
  `packages/smartirc4net.0.5.0/`. XG never set a proxy.
- **Built** like upstream's Release configuration: without `LOG4NET`, so the
  library's own log lines stay compiled out, as they were in the binary.

## Changes to the upstream source

None yet.
