# Showcases

Many networks have a bot that lists the new releases in a channel, one a line and without a packet number:

```text
[21/12] Some Show 1x04 ITA WEB-DL x264 GRP mkv
```

Add that bot to the [network file](networks.md), and its releases are in the RSS feed of Sonarr, Radarr and Lidarr. When an app grabs one, XG looks for a bot that has it.

```json
"showcases": [
  { "channel": "#example", "nick": "^Example-List$" },
  { "channel": "#example-film", "nick": "^Film-List$", "categories": [ "movies" ] }
]
```

| Field | Default | Meaning |
| --- | --- | --- |
| `channel` | required | one of the file's `channels` |
| `nick` | required | regular expression of the bot's nick. Write `^…$`, or it also matches longer nicks |
| `categories` | none | what the channel has: `tv`, `movies`, `music` |
| `exclude` | none | regular expression of names to leave out |
| `skipSections` | none | regular expression of headers whose lines are left out, up to the next header |
| `section` | `^\[#?\S+\s+[^\]]+\]$` | what a header looks like, for example `[#EXAMPLE Magazines]` |
| `line` | `^\[(?<day>\d{1,2})/(?<month>\d{1,2})\]\s+(?<name>\S.*\S)$` | what a release looks like: the group `name`, and `day`, `month` and `year` if it has a date |

**To see what a bot posts,** set `XG_CHANNEL_TEXT=1` for a day and look for `ChannelText` in the log. XG reads channel messages (`privmsg`), not notices.

## What gets in the feed

| Name | Goes to |
| --- | --- |
| an episode (`1x04`, `S01E04`), a season, or a video with a date (`2026.12.22`) | Sonarr |
| a video with a year | Radarr, but not from a channel with only `tv` |
| an `.iso` | Radarr, from a channel with `movies` |
| a song or an archive | Lidarr, from a channel with `music` |
| anything else: magazines, programs, films without a year | nobody |

- A release stays for 7 days (`XG_SHOWCASE_DAYS`), or until the bot hasn't listed it for 3 days.
- Its size is 0, which means unknown, until XG knows a packet of it. The apps can't check it against their size limits.
- Sonarr doesn't accept dates like `05.12.2026`, where day and month can be swapped.

## When an app grabs one

1. XG takes a packet with exactly that name, if it knows one.
2. Else it searches the networks that listed it, for at most 45 seconds.
3. If it still finds none, the app tries another release, and XG hides this one for up to a day.

The network needs `xdccEu` or `search` for step 2. These searches use at most a third of the daily limit, and wait behind your own.

The log has a line for each grab, `Showcase: resolved …` or `Showcase: not found …`. If most are not found, use a Sync Profile without RSS.

## Can someone fake a release?

Anyone who takes the bot's nick while it is away can put names in the feed. A download still needs a bot that has a file with that name. XG takes at most 500 new releases an hour from each bot, and keeps 20,000 in all.
