# Networks

There are two ways to add a network:

- **In the web page:** Networks › Add Server, then add its channels. Enough when the bots announce their packets in the channel.
- **With a file:** for networks where you have to search, and for [showcases](showcases.md).

## A network file

Put it in `/config/.config/XG/networks/<name>.json` (create the folder if it isn't there) and restart XG. At the start XG adds the server and the channels that are missing. One you disabled in the web page stays disabled, but one you deleted comes back.

If you change `host`, XG removes the old server, with its channels and packets.

If the file has a mistake, XG doesn't use it at all, and the log says why: look for `network definition`.

There is no password in it: XG uses the nick and the NickServ password of its settings on every network.

### Search on xdcc.eu

For the networks that [xdcc.eu](https://www.xdcc.eu/networks.php) covers. Write the host as that site does.

```json
{
  "id": "example",
  "name": "Example",
  "server": { "host": "irc.example.net", "port": 6667 },
  "channels": [ "#example" ],
  "season": "{season}x",
  "xdccEu": {}
}
```

Only packets of bots that are in the channel now are returned. XG sends at most 300 requests a day to the site, and none twice in 6 hours.

### Search by asking the bots

For all other networks. XG sends `xdcc search <title>` to one bot of each group.

```json
{
  "id": "example",
  "server": { "host": "irc.example.net", "port": 6667 },
  "channels": [ "#example" ],
  "season": "{season}x",
  "search": { "noResult": "nothing found" },
  "botGroups": [
    { "name": "series", "nick": "^Example\\|Series\\|\\d+$", "categories": [ "tv" ] }
  ]
}
```

The limits are low, so that the network doesn't take XG for a flood: one message a minute, 100 a day. Raise them with care.

## Fields

A *regular expression* is a search pattern: `^Example` means "starts with Example".

| Field | Default | Meaning |
| --- | --- | --- |
| `id` | required | small letters, digits, `-` and `_` |
| `name` | | for you |
| `enabled` | `true` | `false`: XG ignores the file |
| `server.host` | required | |
| `server.port` | `6667` | 6697 uses TLS |
| `channels` | required | joined at start; each starts with `#` |
| `season` | none | how names write a season: `{season}x` for `3x01`, `s{season:2}e` for `S03E01`. Set it, or a long series may not fit in one answer |
| `xdccEu` | none | `{}` to search on xdcc.eu; not together with `search` |
| `search` | none | asks the bots; needs at least one bot group |
| `showcases` | none | see [Showcases](showcases.md) |
| `botGroups[].name` | required | a name of your own, different for each group |
| `botGroups[].nick` | required | regular expression for bots with the same files; one of them is asked |
| `botGroups[].categories` | required | `tv`, `movies`, `music`: which searches ask this group |
| `search.command` | `xdcc search {query}` | the message to the bot |
| `search.separator` | space | between the words of the title |
| `search.result` | iroffer-dinoex | regular expression of a result line, with the groups `id` and `name` |
| `search.noResult` | none | regular expression of the "nothing found" line |
| `search.warmupSeconds` | `120` | no search this soon after joining |
| `search.minIntervalSeconds` | `60` | between two messages |
| `search.jitterSeconds` | `30` | up to this much more, at random |
| `search.maxPerDay` | `100` | messages in 24 hours |
| `search.queueLimit` | `5` | searches that may wait |
| `search.cacheHours` | `6` | the same search isn't sent again for this long |
| `search.replySeconds` | `30` | a bot silent this long is replaced by another |
| `search.quietSeconds` | `15` | the answer ends when the bot is silent this long |
| `search.maxSeconds` | `120` | the answer ends after this long |

## TLS

XG refuses a server whose certificate isn't valid. For a network with a certificate of its own, use its plain port, or lower [Certificate Validation](security.md#certificates).
