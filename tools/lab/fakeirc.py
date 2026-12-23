#!/usr/bin/env python3
"""
A tiny IRC network with scripted XDCC bots, for testing XG without real IRC.

One plaintext IRC server, one channel, and bots that behave like iroffer-dinoex:
they announce packs in the channel, answer "XDCC SEND #n" with a notice and a
DCC SEND offer, keep one pending offer per user and re-send it (with the
"You have a DCC pending" notice) when the user asks again, and serve the file
on a TCP port when XG connects.

Every bot has a DCC behaviour, so failures seen with real bots can be replayed:

  good       listens on the offered port and sends the file
  refuse     offers a port nobody listens on (like a bot with broken port forwarding)
  flaky      offers ports from a range; only some of them accept connections
             ("port_sequence" fixes the order of offered ports for repeatable runs)

  passive    offers port 0 and a token, asking the client to listen (reverse DCC);
             connects to the address and port the client answers with
  silent     never answers XDCC requests (an offline or ignoring bot)
  evil       answers every request with a different malformed DCC offer

"offer_name" makes a bot offer its files under another name than it announces.
  queue      puts every request in its queue and never sends
  late       starts listening only some time after sending the offer

"queue_after" makes a bot send that many times, then queue every request. A pack's
"content" replaces its name as the seed of its bytes, for another file of the same name.

Any bot can set "ignore_cancel" to keep its pending offer despite XDCC CANCEL,
and "cut_after" to close the first "cut_times" transfers (default: all) after
that many bytes, like a bot that drops connections ("cut_after" can also be a
list with the length of each transfer, where 0 sends nothing at all). Bots answer DCC RESUME with
DCC ACCEPT and then send from the requested position.

Bots of networks that keep their lists to themselves can be replayed too:
"announce": false keeps a bot from announcing its packs, "search": true makes it
answer "XDCC SEARCH <words>" like iroffer-dinoex in Italian, with every pack whose
name contains the words as typed, or "non ho trovato nulla".

"announce_gap" waits that many seconds after each announcement line. XG keeps the
time of an announcement in whole seconds, so a gap over a second gives every
packet a time of its own, and searches sorted by it a fixed order.

"showcases" of the network are bots without packs that list the releases of others in
the channel: {"nick", "lines", "every" (seconds, default 20)}. In a line {today} is
the date as dd/MM and {days:-3} that of three days ago.

The server can drop a client's IRC connection, like a network that loses it:
"drop_after" closes it (FIN, like a server closing the link) that many seconds
after the client joined the channel, for the first "drop_times" joins (default 1);
a bot's "drop_irc_at" resets it (RST, like a broken route) once its transfer has
sent that many bytes, for its first "drop_irc_times" transfers (default 1), and
the transfer goes on. "announce_after_drops" makes a bot announce its packs only
to connections made after that many drops.

Usage: fakeirc.py lab.json
All events are written as JSON lines to stdout so tests can assert on them.
"""

import asyncio
import hashlib
import json
import random
import re
import socket
import sys
import time

SERVER = "lab.irc"


def log(event, **fields):
    fields["event"] = event
    fields["t"] = round(time.time(), 3)
    print(json.dumps(fields), flush=True)


def file_bytes(name, size):
    """Deterministic content, so the downloaded file can be verified."""
    seed = hashlib.sha256(name.encode()).digest()
    block = (seed * (65536 // len(seed) + 1))[:65536]
    full, rest = divmod(size, len(block))
    return block * full + block[:rest]


def format_size(size):
    for unit, factor in (("G", 1 << 30), ("M", 1 << 20), ("K", 1 << 10)):
        if size >= factor:
            return "%.1f%s" % (size / factor, unit)
    return "%dB" % size


def with_dates(line):
    """{today} and {days:-3} as dd/MM, in the time zone XG runs in too."""
    def day(match):
        return time.strftime("%d/%m", time.localtime(time.time() + int(match.group(1) or 0) * 86400))
    return re.sub(r"\{(?:today|days:(-?\d+))\}", day, line)


class Offer:
    def __init__(self, pack, port, created):
        self.pack = pack
        self.port = port
        self.created = created
        self.server = None
        self.start = 0
        self.token = random.randint(1, 99999)


class Bot:
    def __init__(self, network, config):
        self.network = network
        self.nick = config["nick"]
        self.mode = config.get("mode", "good")
        self.ports = config.get("ports", [0])
        self.open_ports = set(config.get("open_ports", self.ports))
        self.late_ms = config.get("late_ms", 0)
        self.pending_timeout = config.get("pending_timeout", 180)
        self.speed = config.get("speed", 0)
        self.packs = {p["id"]: p for p in config["packs"]}
        self.offers = {}
        self.rng = random.Random(config.get("seed", self.nick))
        self.port_sequence = list(config.get("port_sequence", []))
        self.ignore_cancel = config.get("ignore_cancel", False)
        self.offer_name = config.get("offer_name")
        self.evil_count = 0
        self.cut_after = config.get("cut_after", 0)
        self.cut_times = config.get("cut_times", 1 << 30)
        self.queue_after = config.get("queue_after", 0 if self.mode == "queue" else 1 << 30)
        self.announce = config.get("announce", True)
        self.search = config.get("search", False)
        self.drop_irc_at = config.get("drop_irc_at", 0)
        self.drop_irc_times = config.get("drop_irc_times", 1)
        self.announce_after_drops = config.get("announce_after_drops", 0)

    def announce_lines(self, user):
        if not self.announce or user.drops_before < self.announce_after_drops:
            return []
        lines = ["** %d packs **  1 of 1 slot open" % len(self.packs)]
        for pack in self.packs.values():
            lines.append("#%d   0x [%s] %s" % (pack["id"], format_size(pack["size"]), pack["name"]))
        return lines

    async def on_private(self, user, text):
        words = text.strip().split()
        command = " ".join(words[:2]).upper()
        if self.mode == "silent":
            log("bot_silent", bot=self.nick, user=user.nick, text=text)
        elif command == "XDCC SEARCH" and self.search:
            await self.on_search(user, " ".join(words[2:]))
        elif command == "XDCC SEND" and len(words) > 2:
            await self.on_send(user, words[2].lstrip("#"))
        elif command in ("XDCC REMOVE", "XDCC CANCEL") and self.ignore_cancel:
            log("bot_cancel_ignored", bot=self.nick, user=user.nick, command=command)
        elif command in ("XDCC REMOVE", "XDCC CANCEL"):
            offer = self.offers.pop(user.nick, None)
            log("bot_cancel", bot=self.nick, user=user.nick, command=command, had_offer=offer is not None)
            if offer:
                self.close_offer(offer)
            await user.notice(self.nick, "** Cancelled pending DCC offer" if offer else "** You don't appear to be in a queue")

    async def on_search(self, user, query):
        matches = [p for p in self.packs.values() if query and query.lower() in p["name"].lower()]
        log("bot_search", bot=self.nick, user=user.nick, query=query, found=len(matches))
        await user.notice(self.nick, "Sto cercando per \"%s\"..." % query)
        for pack in sorted(matches, key=lambda p: p["id"]):
            await asyncio.sleep(0.2)
            await user.notice(self.nick, " - Pack #%d matches, \"%s\"" % (pack["id"], pack["name"]))
        if not matches:
            await user.notice(self.nick, "Mi spiace, non ho trovato nulla. Prova con XDCC LIST")

    async def on_resume(self, user, words):
        # DCC RESUME <file> <port> <position> [<token> for passive offers]
        offer = self.offers.get(user.nick)
        if not offer or len(words) < 5 or int(words[3]) != offer.port or (offer.port == 0 and (len(words) < 6 or words[5] != str(offer.token))):
            log("bot_resume_rejected", bot=self.nick, request=" ".join(words))
            return
        offer.start = int(words[4])
        log("bot_resume", bot=self.nick, pack=offer.pack["id"], port=offer.port, start=offer.start)
        if offer.port == 0:
            await user.privmsg(self.nick, "\x01DCC ACCEPT %s 0 %d %d\x01" % (words[2], offer.start, offer.token))
        else:
            await user.privmsg(self.nick, "\x01DCC ACCEPT %s %d %d\x01" % (words[2], offer.port, offer.start))

    async def on_passive_reply(self, user, words):
        # DCC SEND <file> <ip as number> <port> <size> <token>: the client listens, connect to it
        offer = self.offers.get(user.nick)
        if not offer or offer.port != 0 or len(words) < 7 or words[6] != str(offer.token):
            log("bot_passive_reply_rejected", bot=self.nick, request=" ".join(words))
            return
        number = int(words[3])
        host = "%d.%d.%d.%d" % (number >> 24 & 255, number >> 16 & 255, number >> 8 & 255, number & 255)
        port = int(words[4])
        log("bot_passive_connect", bot=self.nick, pack=offer.pack["id"], host=host, port=port, start=offer.start)
        try:
            reader, writer = await asyncio.open_connection(host, port)
        except OSError as ex:
            log("bot_passive_connect_failed", bot=self.nick, host=host, port=port, error=str(ex))
            self.offers.pop(user.nick, None)
            return
        asyncio.ensure_future(self.transfer(user, offer, writer))

    async def on_send(self, user, pack_id):
        try:
            pack = self.packs[int(pack_id)]
        except (ValueError, KeyError):
            log("bot_invalid_pack", bot=self.nick, pack=pack_id)
            await user.notice(self.nick, "** Invalid Pack Number, Try Again")
            return

        offer = self.offers.get(user.nick)
        if offer and time.time() - offer.created < self.pending_timeout:
            remaining = int(self.pending_timeout - (time.time() - offer.created))
            log("bot_pending", bot=self.nick, requested=pack["id"], pending=offer.pack["id"], port=offer.port, remaining=remaining)
            await user.notice(self.nick, "** You have a DCC pending, Set your client to receive the transfer. "
                                         "Type \"/MSG %s XDCC CANCEL\" to abort the transfer. (%d seconds remaining until timeout)" % (self.nick, remaining))
            await self.send_offer(user, offer)
            return

        if self.queue_after <= 0:
            log("bot_queued", bot=self.nick, user=user.nick, pack=pack["id"])
            await user.notice(self.nick, "** All Slots Full, Added you to the main queue (for pack %d (\"%s\")) in position 3. "
                                         "To Remove yourself at a later time type \"/MSG %s XDCC REMOVE %d\"." % (pack["id"], pack["name"], self.nick, pack["id"]))
            return
        self.queue_after -= 1

        if self.mode == "evil":
            line = EVIL_OFFERS[self.evil_count % len(EVIL_OFFERS)]
            self.evil_count += 1
            log("bot_evil", bot=self.nick, pack=pack["id"], line=line)
            await user.notice(self.nick, "** Sending you pack #%d (\"%s\"), which is %s. (resume supported)" % (pack["id"], pack["name"], format_size(pack["size"])))
            await user.privmsg(self.nick, "\x01" + line + "\x01")
            return

        if self.mode == "passive":
            port = 0
        elif self.port_sequence:
            port = self.port_sequence.pop(0)
        else:
            port = self.rng.choice(self.ports)
        offer = Offer(pack, port, time.time())
        self.offers[user.nick] = offer
        log("bot_offer", bot=self.nick, user=user.nick, pack=pack["id"], name=pack["name"], port=port, mode=self.mode)
        await user.notice(self.nick, "** Sending you pack #%d (\"%s\"), which is %s. (resume supported)" % (pack["id"], pack["name"], format_size(pack["size"])))

        listens = self.mode in ("good", "late") or (self.mode == "flaky" and port in self.open_ports)
        if listens:
            if self.mode == "late":
                asyncio.get_running_loop().call_later(self.late_ms / 1000.0, lambda: asyncio.ensure_future(self.listen(user, offer)))
            else:
                await self.listen(user, offer)
        await self.send_offer(user, offer)
        asyncio.get_running_loop().call_later(self.pending_timeout, self.expire, user.nick, offer)

    async def send_offer(self, user, offer):
        pack = offer.pack
        name = self.offer_name or pack["name"]
        if " " in name:
            name = '"%s"' % name
        if offer.port == 0:
            line = "\x01DCC SEND %s %d 0 %d %d\x01" % (name, 2130706433, pack["size"], offer.token)
        else:
            line = "\x01DCC SEND %s %d %d %d\x01" % (name, 2130706433, offer.port, pack["size"])
        await user.privmsg(self.nick, line)

    async def listen(self, user, offer):
        if offer.server is not None or self.offers.get(user.nick) is not offer:
            return

        async def handle(reader, writer):
            log("bot_connected", bot=self.nick, port=offer.port, pack=offer.pack["id"])
            await self.transfer(user, offer, writer)

        try:
            offer.server = await asyncio.start_server(handle, "127.0.0.1", offer.port, reuse_address=True)
            log("bot_listening", bot=self.nick, port=offer.port)
        except OSError as ex:
            log("bot_listen_failed", bot=self.nick, port=offer.port, error=str(ex))

    async def transfer(self, user, offer, writer):
        data = file_bytes(offer.pack.get("content", offer.pack["name"]), offer.pack["size"])[offer.start:]
        if isinstance(self.cut_after, list):
            cut = self.cut_after.pop(0) if self.cut_after else None
        else:
            cut = self.cut_after or None
        if cut is not None and self.cut_times > 0:
            self.cut_times -= 1
            data = data[:cut]
            log("bot_cutting", bot=self.nick, pack=offer.pack["id"], start=offer.start, bytes=len(data))
        drop_at = None
        if self.drop_irc_at and self.drop_irc_times > 0:
            self.drop_irc_times -= 1
            drop_at = self.drop_irc_at
        try:
            for i in range(0, len(data), 65536):
                writer.write(data[i:i + 65536])
                await writer.drain()
                if drop_at is not None and i + 65536 >= drop_at:
                    drop_at = None
                    self.network.drop(user, "transfer of %s at %d bytes" % (self.nick, i + 65536), reset=True)
                if self.speed:
                    await asyncio.sleep(65536 / self.speed)
            log("bot_sent", bot=self.nick, pack=offer.pack["id"], start=offer.start, bytes=len(data))
            await asyncio.sleep(1)
        except (ConnectionError, OSError) as ex:
            log("bot_send_failed", bot=self.nick, pack=offer.pack["id"], error=str(ex))
        finally:
            writer.close()
            if self.offers.get(user.nick) is offer:
                self.offers.pop(user.nick, None)
            self.close_offer(offer)

    def expire(self, nick, offer):
        if self.offers.get(nick) is offer:
            log("bot_offer_expired", bot=self.nick, pack=offer.pack["id"], port=offer.port)
            self.offers.pop(nick, None)
            self.close_offer(offer)

    def close_offer(self, offer):
        if offer.server is not None:
            offer.server.close()
            offer.server = None


# offers real clients have to survive
EVIL_OFFERS = [
    "DCC SEND",
    "DCC SEND file.mkv notanip 26108 1048576",
    "DCC SEND file.mkv 2130706433 99999999 1048576",
    "DCC SEND file.mkv 2130706433 26108 -5",
    "DCC SEND file.mkv 2130706433 26108 999999999999999999999999",
    "DCC SEND \"unterminated.mkv 2130706433 26108 1048576",
    "DCC ACCEPT",
    "DCC ACCEPT file.mkv 0 notanumber 12",
    "DCC SEND file.mkv 2130706433 0 1048576",
]


class User:
    def __init__(self, network, reader, writer):
        self.network = network
        self.reader = reader
        self.writer = writer
        self.nick = None
        # how many connections the network had dropped when this one was made
        self.drops_before = network.drops
        self.drop_scheduled = False

    async def send(self, line):
        self.writer.write((line + "\r\n").encode("utf-8", "replace"))
        await self.writer.drain()

    async def notice(self, source, text):
        await self.send(":%s!bot@%s NOTICE %s :%s" % (source, SERVER, self.nick, text))

    async def privmsg(self, source, text):
        await self.send(":%s!bot@%s PRIVMSG %s :%s" % (source, SERVER, self.nick, text))


class Network:
    def __init__(self, config):
        self.channel = config.get("channel", "#lab")
        self.announce_every = config.get("announce_every", 30)
        self.announce_gap = config.get("announce_gap", 0)
        self.bots = {b["nick"].lower(): Bot(self, b) for b in config["bots"]}
        self.showcases = config.get("showcases", [])
        self.users = []
        self.drop_after = config.get("drop_after", 0)
        self.drop_times = config.get("drop_times", 1)
        self.drops = 0

    def drop(self, user, reason, reset=False):
        """Drops a client's IRC connection: closes it (FIN), or resets it (RST)."""
        if user not in self.users:
            return
        self.drops += 1
        log("irc_dropped", nick=user.nick, reason=reason, how="reset" if reset else "close", drops=self.drops)
        if reset:
            user.writer.transport.abort()
        else:
            user.writer.close()

    async def handle(self, reader, writer):
        user = User(self, reader, writer)
        self.users.append(user)
        try:
            while True:
                raw = await reader.readline()
                if not raw:
                    break
                line = raw.decode("utf-8", "replace").rstrip("\r\n")
                await self.on_line(user, line)
        except (ConnectionError, OSError):
            pass
        finally:
            self.users.remove(user)
            log("user_disconnected", nick=user.nick)

    async def on_line(self, user, line):
        parts = line.split(" ", 1)
        command = parts[0].upper()
        rest = parts[1] if len(parts) > 1 else ""
        if command == "NICK":
            user.nick = rest.lstrip(":").strip()
        elif command == "USER":
            log("user_registered", nick=user.nick)
            for num, text in (("001", "Welcome to the XG lab"), ("002", "Your host is " + SERVER), ("003", "Created now"), ("004", SERVER + " lab o o")):
                await user.send(":%s %s %s :%s" % (SERVER, num, user.nick, text))
            await user.send(":%s 005 %s CHANTYPES=# PREFIX=(ov)@+ NETWORK=XGLab :are supported" % (SERVER, user.nick))
            await user.send(":%s 375 %s :- MOTD" % (SERVER, user.nick))
            await user.send(":%s 376 %s :End of MOTD" % (SERVER, user.nick))
        elif command == "PING":
            await user.send(":%s PONG %s :%s" % (SERVER, SERVER, rest.lstrip(":")))
        elif command == "JOIN":
            channel = rest.split()[0].lstrip(":")
            await user.send(":%s!xg@client JOIN :%s" % (user.nick, channel))
            if channel.lower() == self.channel.lower():
                names = " ".join("+" + b.nick for b in self.bots.values()) + "".join(" +" + s["nick"] for s in self.showcases)
                await user.send(":%s 332 %s %s :XG lab channel" % (SERVER, user.nick, channel))
                await user.send(":%s 353 %s = %s :%s %s" % (SERVER, user.nick, channel, user.nick, names))
                await user.send(":%s 366 %s %s :End of NAMES" % (SERVER, user.nick, channel))
                log("user_joined", nick=user.nick, channel=channel)
                asyncio.ensure_future(self.announce_to(user))
                for showcase in self.showcases:
                    asyncio.ensure_future(self.list_to(user, showcase))
                if self.drop_after and self.drop_times > 0 and not user.drop_scheduled:
                    self.drop_times -= 1
                    user.drop_scheduled = True
                    asyncio.get_running_loop().call_later(self.drop_after, self.drop, user, "%ds after the join" % self.drop_after)
        elif command == "PRIVMSG":
            target, _, text = rest.partition(" :")
            bot = self.bots.get(target.lower())
            log("user_privmsg", nick=user.nick, target=target, text=text)
            if bot:
                if text.startswith("\x01"):
                    if text.upper().startswith("\x01VERSION"):
                        await user.notice(bot.nick, "\x01VERSION iroffer-dinoex 3.33 [lab]\x01")
                    elif text.upper().startswith("\x01DCC RESUME"):
                        await bot.on_resume(user, text.strip("\x01").split())
                    elif text.upper().startswith("\x01DCC SEND"):
                        await bot.on_passive_reply(user, text.strip("\x01").split())
                else:
                    await bot.on_private(user, text)
        elif command in ("MODE", "WHO", "USERHOST", "ISON"):
            pass
        elif command == "QUIT":
            user.writer.close()

    async def announce_to(self, user):
        await asyncio.sleep(1)
        while user in self.users:
            for bot in self.bots.values():
                for text in bot.announce_lines(user):
                    await user.send(":%s!bot@%s PRIVMSG %s :%s" % (bot.nick, SERVER, self.channel, text))
                    if self.announce_gap:
                        await asyncio.sleep(self.announce_gap)
            await asyncio.sleep(self.announce_every)

    async def list_to(self, user, showcase):
        await asyncio.sleep(1)
        while user in self.users:
            for line in showcase["lines"]:
                await user.send(":%s!bot@%s PRIVMSG %s :%s" % (showcase["nick"], SERVER, self.channel, with_dates(line)))
            await asyncio.sleep(showcase.get("every", 20))


async def main(path):
    with open(path) as f:
        config = json.load(f)
    network = Network(config)
    server = await asyncio.start_server(network.handle, "127.0.0.1", config.get("port", 16667), reuse_address=True)
    log("irc_listening", port=config.get("port", 16667), bots=[b.nick for b in network.bots.values()])
    async with server:
        await server.serve_forever()


if __name__ == "__main__":
    asyncio.run(main(sys.argv[1]))
