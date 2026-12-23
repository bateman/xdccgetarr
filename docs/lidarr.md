# Lidarr

## Connect it

**Through Prowlarr:** add Lidarr under Settings › Apps, and give the XG indexer the category *Audio* (3000). If you added the indexer before XG had that category, restart Prowlarr, then open the indexer and save it again.

**Without Prowlarr:** in Lidarr, Settings › Indexers › + › *Newznab*, with the URL `http://YOUR-SERVER:5556/newznab`, the API path `/api`, your XG key and the category *Audio*.

**Download client:** *SABnzbd*, as in the [README](../README.md#connect-the-arr-apps), with the category `music`.

## Unpack the albums

Albums on XDCC usually come as one `.zip` or `.rar`. Neither XG nor Lidarr unpacks them: use [Unpackerr](https://github.com/Unpackerr/unpackerr). In its `lidarr` section set:

- `url` and `api_key` of Lidarr;
- `protocols = "torrent,TorrentDownloadProtocol,usenet,UsenetDownloadProtocol"`, as it only looks at torrents by default;
- `paths` with the folder of the music downloads, as Unpackerr sees it.

## Quality

Lidarr reads the quality from the release name. Without `FLAC`, `MP3`, `320` or the like it is *Unknown*, which only the profile *Any* accepts. Use *Any*, or a profile of your own with *Unknown* in it.

## Good to know

- Each music download gets a folder of its own, because Lidarr imports folders. When Lidarr removes the download, that whole folder goes. For other categories, see [`XG_JOB_FOLDER_CATEGORIES`](environment.md).
- Every word of the artist and of the album must be in the file name.
- Videos never go to Lidarr, and songs never to Sonarr or Radarr. An archive can be either, so a search returns it to all of them.
- After you save the indexer, Lidarr may say *Indexers unavailable due to failures*. It means that no music was online when it tested XG. The message goes away at its next RSS sync.
- To have a network's bots asked for music, give a bot group the category `music` in its [network file](networks.md).
