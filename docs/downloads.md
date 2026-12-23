# Downloads

Everything here is in **Settings › Downloads**, and works as soon as you save it. File handlers are in Settings › General.

XG downloads 5 files at once, at full speed. To change that, see *Maximum Downloads* and *Speed Limit* in Settings › General. Cancelling a download deletes the part already received.

## Folders

| Setting | Default | Meaning |
| --- | --- | --- |
| Download Folder | `/config/.config/XG/dl` | finished files |
| Temporary Folder (advanced) | `/config/.config/XG/tmp` | files still downloading |

## A folder for each category

Sonarr sends the category `tv`, Radarr `movies` and Lidarr `music`. Under **Category Folders**, give a category a folder below the Download Folder, for example `movies` → `Movies/XDCC`. XG creates it. **Folder for Every Category** makes a folder for each of the others, with the category's name.

What you download by hand has no category, and stays in the Download Folder.

## Minimum Free Space

100 MB by default, and never less. XG checks the Temporary Folder, and the Download Folder if it is on another disk.

- **Below the minimum, XG pauses.** Transfers that are running finish, and no new one starts. System › Status shows a warning.
- **A file that doesn't fit waits,** and the other downloads go on. XG asks the bot again when there is room.
- **A file larger than the disk fails,** so the app looks for another release.
- **A finished file waits in the Temporary Folder** if there is no room to move it.

XG goes on by itself a few seconds after you free some space.

## History

**Activity › History** keeps every finished and failed download, also the ones you started by hand, and after the app removed its job. **Clear** empties it; the files stay. It keeps a download for 365 days: change *Maximum Age* in Settings › General › History, or set 0 to keep all.

## File handlers

XG can run a command on every finished file: Settings › General › File Handlers. Each handler has a regular expression, checked against the full path, and one or more commands. A command only runs if the one before it ended without an error (exit code 0).

| Placeholder | For `/downloads/tv/file.rar` |
| --- | --- |
| `%PATH%` | `/downloads/tv/file.rar` |
| `%FOLDER%` | `/downloads/tv` |
| `%FILE%` | `file.rar` |
| `%FILENAME%` | `file` |
| `%EXTENSION%` | `rar` |

- Put each placeholder in double quotes: `x "%PATH%" "%FOLDER%/"`.
- The command runs inside XG's container, so its program must be there.
- The file name comes from the bot. Never pass it to a shell, such as `sh -c`.
- XG asks for your password when you change a handler.
