# Differences from Sonarr

XG's web page, settings and names follow Sonarr. This is the full list of what works in another way, and why.

## Downloads

| Difference | Why |
| --- | --- |
| Settings › Downloads instead of Download Clients | XG is the download client |
| Category Folders use Sonarr's Remote Path Mappings table, but are stored in the settings, with no API of their own | they are only a list of folders |
| A category folder is always below the Download Folder, and XG creates it | one path mapping covers them all |
| Folder for Every Category | saves a row for each category |
| No folder browser | it would show XG's whole file system |
| XG pauses all downloads below the Minimum Free Space, and goes on by itself | files still downloading could fill the disk |
| A file that doesn't fit waits for room; only one larger than the disk fails | the bot still has it later |
| A finished file waits if there is no room to move it, where Sonarr refuses the import | nothing is lost |
| Free space is checked on the Temporary Folder, and on the Download Folder if it is on another disk | that is where XG writes |
| A health warning and events for the pause | so you know why nothing moves |
| Cancelling a download always deletes its part; there is no blocklist and no *Mark as Failed* | XG doesn't choose releases, the *arr apps do |

## Login and security

| Difference | Why |
| --- | --- |
| A new XG has the user `xdccgetarr` and a known password, and asks for a new one at the first login | the web page needs a login from the start |
| Changing the username or the password asks for the current one, in its own window | a browser left open can't take XG over |
| File handlers ask for the password every time | they run commands |
| Connections ask for the password every time | they send file names and paths to any address |
| Downloading or restoring a backup asks for the password every time | a backup holds keys and passwords |
| Every logout, password change or reset ends the logins it concerns, copies of the cookie too | in Sonarr an old cookie still works |
| The lockout counts every password check, not only the login page | guesses can't move to another page |
| Every wrong password takes a second, one check at a time for each address, two in all | slows guessing, and protects the CPU |
| An unknown username takes as long as a wrong password | nobody can find out the username |
| The log doesn't name the user of a failed login | people type passwords in the wrong field |
| The login page uses a JSON API with an extra header, and a cookie signed with XG's own key | XG doesn't use ASP.NET's login |
| An incomplete login is an error, not a failed login | it isn't a guess |
| `Basic` authentication still works, without Remember Me and reset | some setups need it |
| `XG__AUTH__USERNAME` sets the username, and a reset must use it | Sonarr keeps the username in its database only |
| Security changes work at once, Trusted Networks too | no restart |
| A change that weakens the security, or would lock you out, asks for confirmation | easy to get wrong |
| Certificate Validation also covers IRC, and treats an address it can't look up as not local | XG connects to IRC; the safe side |
| Refused certificates are logged once an hour for each server, and a weaker setting is logged at every start | the log stays readable |
| Username, password and settings are in `xg.config`, not in a database | XG's settings are a file |

## Settings and system

| Difference | Why |
| --- | --- |
| Application URL must be a real address, and Discord messages link to it | a wrong link is of no use |
| The time zone must be one of the list | a typo would show wrong times |
| Dates use the browser's own time zones | no extra library |
| 24-hour clock by default | XG always showed it that way |
| The Avatar field of Discord says that it takes a link to an image | Sonarr's text doesn't say what to enter |
| On Failure for connections | downloads fail in XG, not in Sonarr |
| File handlers instead of custom scripts | they also take arguments |
| Backups are called `xg_2026.12.21_1206.zip`, without the version | shorter |
| Backup settings aren't advanced ones | they are easy to miss |
| A backup folder can't be inside XG's web folder; nor can the download folders | their files would be public |
| A restore checks the zip first, and stops XG so that the container starts it again | a bad zip changes nothing |
| Network files aren't in a backup | you write them yourself |
| Event details show a *Reason* instead of an exception, and a message made from the event | XG logs a line, not a stack trace |
| Secrets are hidden in event details | they come from the log |
| Tasks that repeat within 5 minutes aren't in the queue list, unless you started them | they would fill it |
| Two tasks can't be started by hand | they have fixed timing |
| Log level *Trace* writes the same as *Debug* | XG has no trace messages yet |
| Status always shows Docker (yes or no), and no package version or mode | XG has neither |

## The page

| Difference | Why |
| --- | --- |
| The menu button is left of the logo on a phone | you find it where you expect it |
| No search box and no actions menu in the header, but buttons for shortcuts and logout | XG has no library to search |
| Lime instead of blue, and XG's own logo | to tell them apart |
| Custom filters in Search are saved searches | XG's packets have few properties |
| Long release names break after a dot | they fit on the screen |
| No calendar, no update page, English only | XG doesn't have them |

## As an indexer for the *arr apps

| Difference from a normal indexer | Why |
| --- | --- |
| Text search only | a packet has only a file name |
| Showcase releases have the size 0 | the bot doesn't say it; the *arr apps skip their size check |
| Grabbing a showcase release can take 45 seconds, and can fail | XG first has to find a bot that has it |
| Music archives aren't unpacked | [Unpackerr](lidarr.md#unpack-the-albums) does it |
