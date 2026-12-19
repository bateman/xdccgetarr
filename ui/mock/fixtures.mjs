// Fake answers of /api/v1 for the mock server (made-up hosts, bots and files)
const servers = [
  { guid: 's1', name: 'irc.example-files.org', port: 6667, enabled: true, connected: true, channelCount: 6 },
  { guid: 's2', name: 'irc.example-net.it', port: 6667, enabled: true, connected: false, errorCode: 'connectionRefused', channelCount: 2 },
  { guid: 's3', name: 'irc.example-old.net', port: 6697, enabled: false, connected: false, channelCount: 0 },
];

const packets = Array.from({ length: 63 }, (_, i) => ({
  guid: `p${i}`,
  botGuid: `b${i % 4}`,
  botName: `EX|Film|0${(i % 4) + 1}`,
  channelName: '#example',
  serverName: 'irc.example-files.org',
  id: 100 + i,
  name: `Example.Movie.${2000 + i}.iTALiAN.1080p.WEB-DL.x264-EX.mkv`,
  size: 1_500_000_000 + i * 37_000_000,
  enabled: i === 2,
  connected: i % 5 !== 0,
  lastMentioned: new Date(Date.UTC(2026, 11, 19, 12, i)).toISOString(),
  downloading: i === 2,
}));

const files = [
  {
    guid: 'f1', name: 'Example.Movie.2002.iTALiAN.1080p.WEB-DL.x264-EX.mkv', size: 1_574_000_000, currentSize: 612_000_000,
    speed: 2_400_000, timeMissing: 400, packetGuid: 'p2', botName: 'EX|Film|03', state: 'downloading',
    arrJob: { nzoId: 'xg_1', category: 'radarr', client: 'Radarr' },
  },
  {
    guid: 'f2', name: 'Example.Show.1x05.ITA.WEBRip.x264-EX.mkv', size: 420_000_000, currentSize: 0,
    speed: 0, timeMissing: 0, botName: 'EX|Serie|01', state: 'incomplete',
  },
];

// newest first, as XG sends it; every fifth one failed
const failures = [
  "The bot EX|Film|02 did not answer XG's requests for 15 minutes",
  'XG could not open the file transfer from the bot, even after asking again 3 times',
  'The bot only offers passive DCC transfers',
];
const history = Array.from({ length: 57 }, (_, i) => {
  const failed = i % 5 === 3;
  const show = i % 2 === 0;
  const finished = Date.UTC(2026, 11, 19, 21, 0) - i * 47 * 60_000;
  return {
    nzoId: `xg_h${i}`,
    name: show ? `Example.Show.2x${String(10 - (i % 10)).padStart(2, '0')}.iTALiAN.1080p.WEB-DL.x264-EX.mkv` : `Example.Movie.${1990 + i}.iTALiAN.1080p.BluRay.x264-EX.mkv`,
    category: show ? 'sonarr' : 'radarr',
    client: i > 50 ? null : show ? 'Sonarr' : 'Radarr',
    status: failed ? 'failed' : 'completed',
    size: 420_000_000 + i * 53_000_000,
    added: new Date(finished - 25 * 60_000).toISOString(),
    completed: new Date(finished).toISOString(),
    failMessage: failed ? failures[i % failures.length] : null,
    storage: failed ? null : `/downloads/${show ? 'sonarr' : 'radarr'}/file${i}.mkv`,
  };
});

// [type, object 1, its parent, object 2]: a packet of its bot, a channel of its server
const events = [
  ['packetCompleted', 'Example.Movie.2002.iTALiAN.1080p.WEB-DL.x264-EX.mkv', 'EX|Film|03'],
  ['botConnected', 'Example.Movie.2002.iTALiAN.1080p.WEB-DL.x264-EX.mkv', 'EX|Film|03'],
  ['packetRequested', 'Example.Movie.2002.iTALiAN.1080p.WEB-DL.x264-EX.mkv', 'EX|Film|03'],
  ['channelJoined', '#example', 'irc.example-files.org'],
  ['serverConnected', 'irc.example-files.org'],
  ['serverConnectFailed', 'irc.example-net.it'],
  ['channelBanned', '#example-ita', 'irc.example-net.it'],
  ['botConnectFailed', 'Example.Show.1x05.ITA.WEBRip.x264-EX.mkv', 'EX|Serie|01'],
  ['packetFileMismatch', 'Example.Show.1x06.ITA.WEBRip.x264-EX.mkv', 'EX|Serie|01', 'Example.Show.1x06.ITA.WEBRip.x264-EX (1).mkv'],
  ['channelParted', '#example-old', 'irc.example-files.org'],
  ['fileFinishFailed', 'Example.Movie.1999.iTALiAN.720p.BluRay.x264-EX.mkv'],
  ['packetRemoved', 'Example.Movie.1998.iTALiAN.720p.BluRay.x264-EX.mkv', 'EX|Film|02'],
];
const notifications = Array.from({ length: 74 }, (_, i) => {
  const [type, objectName1, parentName1 = null, objectName2 = null] = events[i % events.length];
  return {
    guid: `n${i}`, type, time: new Date(Date.UTC(2026, 11, 19, 21, 30) - i * 11 * 60_000).toISOString(),
    objectName1, parentName1, objectName2, parentName2: null,
  };
});

// the settings without secrets, as GET /config answers them
const config = {
  autoRegisterNickserv: false, elasticSearchHost: '', elasticSearchPort: 0,
  fileHandlers: [
    { regex: '\\.(rar|zip)$', process: { command: '/usr/bin/unrar', arguments: 'x %PATH%%FILE% %PATH%', next: { command: '/bin/rm', arguments: '%PATH%%FILE%', next: null } } },
  ],
  ircNick: 'xg-example', ircPasswordSet: true, ircRegisterEmail: 'xg@example.org', jabberPasswordSet: false, jabberServer: '', jabberUser: '',
  maxDownloadSpeedInKB: 0, readyPath: '/downloads/', tempPath: '/config/temp/', useElasticSearch: false, useJabberClient: false,
  useWebserver: true, webserverPort: 5556, maxDownloads: 3,
};

// made-up keys, in the shape of XG's (a guid)
const apiKeys = [
  { guid: 'k1', name: 'Prowlarr', key: '3f2b8c1e-5d4a-4c7b-9e1f-0a6d2b7c8e91', enabled: true, successCount: 1287, errorCount: 3 },
  { guid: 'k2', name: 'Radarr', key: '8a1d4e7c-2b9f-4f3a-b6c5-d0e9f8a7b6c5', enabled: true, successCount: 412, errorCount: 0 },
  { guid: 'k3', name: 'Sonarr', key: 'c4e7a1b2-9d8f-4e6c-a5b3-f1e2d3c4b5a6', enabled: false, successCount: 0, errorCount: 12 },
];


function paged(records, params, sortKey) {
  const page = Number(params.get('page') ?? 1);
  const pageSize = Number(params.get('pageSize') ?? 50);
  return { page, pageSize, sortKey, sortDirection: 'descending', totalRecords: records.length, records: records.slice((page - 1) * pageSize, page * pageSize) };
}

export function fixtures(method, route, body) {
  const [path, search = ''] = route.split('?');
  const params = new URLSearchParams(search);

  if (method === 'GET' && path === '/system/status') {
    return { version: '3.3.3.2', startTime: '2026-12-19T18:49:45Z', uptimeSeconds: 93780, runtime: 'Mono 6.12.0.200' };
  }
  if (method === 'GET' && path === '/servers') return servers;
  const server = path.match(/^\/servers\/(\w+)$/);
  if (method === 'PUT' && server) {
    const found = servers.find((s) => s.guid === server[1]);
    if (found && typeof body?.enabled === 'boolean') found.enabled = body.enabled;
    return found;
  }
  if (method === 'GET' && path === '/packets') {
    // as XG: an unknown sort key is a 400
    const sortKey = params.get('sortKey') ?? 'name';
    if (!['name', 'id', 'size', 'lastUpdated', 'lastMentioned'].includes(sortKey)) return { status: 400, message: 'sortKey must be one of name, id, size, lastUpdated, lastMentioned' };
    const page = Number(params.get('page') ?? 1);
    const pageSize = Number(params.get('pageSize') ?? 50);
    const term = (params.get('term') ?? '').toLowerCase().split(/\s+/);
    const found = packets.filter((p) => term.every((t) => p.name.toLowerCase().includes(t)));
    return { page, pageSize, totalRecords: found.length, records: found.slice((page - 1) * pageSize, page * pageSize) };
  }
  const packet = path.match(/^\/packets\/(\w+)$/);
  if (method === 'PUT' && packet) return packets.find((p) => p.guid === packet[1]);
  if (method === 'GET' && path === '/release') {
    return packets.slice(0, 5).map((p) => ({
      guid: p.guid, title: p.name, size: p.size, botName: p.botName, channelName: p.channelName, serverName: p.serverName, packetId: p.id,
    }));
  }
  if (method === 'POST' && path === '/release') return {};
  if (method === 'GET' && path === '/files') return files;
  if (method === 'GET' && path === '/history') return paged(history, params, 'completed');
  if (method === 'GET' && path === '/notifications') return paged(notifications, params, 'time');
  if (method === 'GET' && path === '/config') return config;
  if (method === 'PUT' && path === '/config') {
    // as XG: the file handlers and the flags are not changed, an empty password keeps the old one
    const { fileHandlers, ircPasswordSet, jabberPasswordSet, ircPassword, jabberPassword, ...rest } = body ?? {};
    Object.assign(config, rest);
    if (ircPassword) config.ircPasswordSet = true;
    if (jabberPassword) config.jabberPasswordSet = true;
    return config;
  }
  if (method === 'GET' && path === '/apikeys') return [...apiKeys].sort((a, b) => a.name.localeCompare(b.name));
  if (method === 'POST' && path === '/apikeys') {
    const name = String(body?.name ?? '').trim();
    if (!name) return { status: 400, message: 'name is required' };
    if (apiKeys.some((k) => k.name === name)) return { status: 400, message: 'There is an api key with this name already' };
    const apiKey = { guid: `k${Date.now()}`, name, key: crypto.randomUUID(), enabled: false, successCount: 0, errorCount: 0 };
    apiKeys.push(apiKey);
    return apiKey;
  }
  const apiKey = path.match(/^\/apikeys\/(\w+)$/);
  if (apiKey) {
    const found = apiKeys.find((k) => k.guid === apiKey[1]);
    if (!found) return undefined;
    if (method === 'PUT' && typeof body?.enabled === 'boolean') found.enabled = body.enabled;
    if (method === 'DELETE') {
      apiKeys.splice(apiKeys.indexOf(found), 1);
      return { status: 204 };
    }
    return found;
  }
  return undefined;
}
