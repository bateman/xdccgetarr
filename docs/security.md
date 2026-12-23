# Security

**Don't put XG on the internet.** Keep it on your LAN, or behind a reverse proxy with TLS and a login of its own.

The settings are in Settings › General, under Security and Host. Security, Allowed Hosts and Application URL work at once, the other Host settings after a restart.

## Login

| Setting | Default | Meaning |
| --- | --- | --- |
| Username, Password | `xdccgetarr`, `xgisgreat` | XG asks for your own password at the first login |
| Authentication | Forms | the login page. `Basic` (the browser's window, without Remember Me and password reset) and `External` (your proxy does the login) can only be set in `xg.config` or the [environment](environment.md) |
| Authentication Required | Enabled | *Disabled for Local Addresses*: no login on your LAN. *Disabled for Localhost*: none from inside the container, so of little use with Docker |
| Trusted Networks | none | your reverse proxies, for example `172.18.0.0/16` |
| Allowed Hosts | any | the names XG answers to, for example `xg`, `localhost`, `xg.example.com` |

- **Remember Me** keeps you logged in for 7 days, and longer if you use XG in the meantime.
- **After 5 wrong passwords** your address has to wait 5 minutes.
- **Some changes ask for the password again:** the username and password, file handlers, connections, and downloading or restoring a backup.
- **The *arr apps** always need the API key, also where the login is off. They send it in the address, so don't share those links.

### If you turn the login off on your LAN

Set Allowed Hosts too. Without it, a web page you visit could reach XG through your browser. List every name in use: the one in your browser, the container name that Sonarr uses, and `localhost` for a health check.

Then open XG from another device, and look at *XG sees this browser as* in Settings › General › Security. If it isn't the address of that device, leave the login on: Docker or a proxy hides who is calling, and everybody would get in.

## Behind a reverse proxy

1. Add the proxy's network to **Trusted Networks**. Otherwise XG always asks for the login, and one wrong guesser locks everybody out.
2. Pass the browser's host on. In nginx: `proxy_set_header Host $host;` and `proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;`.
3. Allow WebSockets for `/signalr/messages`, for live updates.
4. For an address with a path, such as `https://home.example/xg/`, set **URL Base** to `/xg` (click *Show Advanced* to see it), and add it to the address of XG in the *arr apps. The proxy must pass the path on unchanged.

With `External`, make sure XG can be reached only through the proxy: it asks nobody for a password.

## Certificates

**Certificate Validation** is for the servers XG connects to: IRC with TLS, xdcc.eu and webhooks.

| Value | Meaning |
| --- | --- |
| Enabled | every certificate must be valid |
| Disabled for Local Addresses | not checked for servers on your LAN |
| Disabled | never checked: whoever is in between can read your NickServ password |

## You lost the password

1. On the login page, click *Forgot your password?*.
2. XG writes a token to its log: `docker logs xdccgetarr`. It is valid for 15 minutes.
3. Enter the token, a username and a new password.

If you can't read the log, set `XG__AUTH__RESETTOKEN` to a token of your own, at least 20 characters, and restart XG. Remove it afterwards.

## You locked yourself out

Stop XG, correct `/config/.config/XG/xg.config` and start it again. For example, to allow every host and go back to the login page:

```xml
<setting name="AllowedHosts" serializeAs="String">
    <value />
</setting>
<setting name="AuthenticationMethod" serializeAs="String">
    <value>Forms</value>
</setting>
```

An empty `Password` there brings back `xgisgreat`.

## What XG stores

- Your password only as a salted hash (PBKDF2-SHA512, 220,000 rounds).
- The NickServ password and the API keys in plain text, as it has to send them. Protect the config folder and the backups.
- Neither of them in the log files.
