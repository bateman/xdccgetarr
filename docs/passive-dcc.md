# Passive DCC

With most bots, XG connects to the bot. With passive (reverse) DCC it is the bot that connects to XG, so XG needs ports that can be reached from the internet. Without them, bots that only work this way fail with *The bot only offers passive DCC transfers*, and are left out of the searches for 7 days.

## Set it up

1. Choose a few ports, for example `50000-50004`. Each one carries one download at a time.
2. Forward them (TCP) on your router to the machine with XG.
3. Publish the same ports in the compose file:

   ```yaml
   ports:
     - "5556:5556"
     - "50000-50004:50000-50004"
   ```

4. Enter them in Settings › Downloads › Passive DCC › **Ports**.

| Setting | Variable | Meaning |
| --- | --- | --- |
| Ports | `XG_PASSIVE_DCC_PORTS` | `50000-50004`, or a list with commas. `50000:61234` listens on 50000 and tells the bot 61234 |
| Public Address | `XG_PASSIVE_DCC_IP` | your public IPv4 address. Empty: XG asks api.ipify.org, checkip.amazonaws.com or icanhazip.com, and shows it on the page |
| Ports File (advanced) | `XG_PASSIVE_DCC_PORTS_FILE` | a file with the ports, read before each transfer |
| Address Service (advanced) | `XG_PASSIVE_DCC_IP_URL` | a URL that answers with your address, instead of the ones XG uses |

A variable wins over the setting, which is then read-only on the page.

## Behind a VPN

Your VPN provider must forward the ports, and not all of them do. XG finds the VPN's address by itself.

If the port changes at every connection, as with some providers in gluetun, share gluetun's port file with XG and set it as the Ports File, for example `/gluetun/forwarded_port`.

## Is it safe?

A port is open only while XG waits for a transfer, at most 90 seconds, and only the address the bot announced may connect.
