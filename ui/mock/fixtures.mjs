// Fake answers of /api/v1 for the mock server (made-up hosts, bots and files)
import { readFileSync } from 'fs';

const servers = [
  { guid: 's1', name: 'irc.example-files.org', port: 6667, enabled: true, connected: true },
  { guid: 's2', name: 'irc.example-net.it', port: 6667, enabled: true, connected: false, errorCode: 'connectionRefused' },
  { guid: 's3', name: 'irc.example-old.net', port: 6697, enabled: false, connected: false },
];

// the channels of the servers above; a server's channelCount is counted from them
const channels = [
  ['s1', '#example', true, true, 214, 31, 'Welcome to #example | !list for the bots | no requests in the channel, please'],
  ['s1', '#example-film', true, true, 96, 12, 'Films only. XDCC SEND EX|Film|01 #1 for the first pack'],
  ['s1', '#example-serie', true, true, 88, 9, 'Series: EX|Serie|01 to EX|Serie|04'],
  ['s1', '#example-chat', true, true, 41, 0, ''],
  ['s1', '#example-old', false, false, 0, 0, null],
  ['s1', '#example-vip', true, false, 0, 0, null, 473],
  ['s2', '#example-ita', true, false, 0, 0, null, 474],
  ['s2', '#example-help', true, false, 0, 0, null],
].map(([serverGuid, name, enabled, connected, userCount, botCount, topic, errorCode = null], i) => ({
  guid: `c${i}`, serverGuid, name, enabled, connected, userCount, topic, errorCode, botCount, askForVersion: i === 3,
  messageAfterConnect: i === 1 ? '!rules' : null,
}));
const withCount = (server) => ({ ...server, channelCount: channels.filter((c) => c.serverGuid === server.guid).length });

// the bots of a channel, as many as its botCount: one XG downloads from, one it waits
// for, some offline, one with free slots and one without
function botsOf(channel) {
  const kinds = ['Film', 'Serie', 'Doc'];
  return Array.from({ length: channel.botCount }, (_, i) => ({
    guid: `${channel.guid}b${i}`,
    channelGuid: channel.guid,
    name: `EX|${String(i + 1).padStart(2, '0')}|${kinds[i % 3]}`,
    enabled: true,
    connected: i % 7 !== 3,
    state: i === 0 ? 'active' : i === 1 ? 'waiting' : 'idle',
    queuePosition: i === 1 ? 3 : 0,
    queueTime: i === 1 ? 1260 : 0,
    speed: i === 0 ? 2_400_000 : 0,
    packetCount: 12 + ((i * 37) % 180),
    lastMessage: i === 1 ? 'Queued 3h0m for "Example.Show.1x05", in position 3 of 20. 21m remaining.' : i === 2 ? '** All Slots Full, Added you to the main queue in position 1' : null,
    lastMessageTime: i < 3 ? new Date(Date.now() - (i + 1) * 120_000).toISOString() : null,
    lastContact: i % 7 === 3 && i > 10 ? null : new Date(Date.now() - (i * i + 1) * 300_000).toISOString(),
    infoSpeedCurrent: i % 4 === 2 ? 0 : 180_000 + i * 41_000,
    infoSpeedMax: 3_200_000 + i * 97_000,
    infoSlotCurrent: i === 2 ? 0 : (i % 3) + 1,
    infoSlotTotal: i % 5 === 4 ? 0 : 5,
    infoQueueCurrent: i % 4,
    infoQueueTotal: i % 5 === 4 ? 0 : 20,
    hasNetworkProblems: i === 10,
    offersPassiveDccOnly: i === 5,
  }));
}

// the network definitions XG read at start
const networks = [
  { id: 'examplefiles', file: 'examplefiles.json', name: 'ExampleFiles', host: 'irc.example-files.org', port: 6667, tls: false, channels: ['#example', '#example-film', '#example-serie'], xdccEu: true, search: false, hasNickServPassword: true },
  { id: 'examplenet', file: 'examplenet.json', name: 'ExampleNet', host: 'irc.example-net.it', port: 6667, tls: false, channels: ['#example-ita'], xdccEu: false, search: true, hasNickServPassword: true },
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
  // when the bot started to offer it: minutes, hours and days ago
  lastUpdated: new Date(Date.now() - (i * i + 1) * 1_800_000).toISOString(),
  downloading: i === 2,
}));

// a long release name, to see it wrap on a wide screen and stay one line on a phone
const longName = 'Some.Long.Show.Name.S01E01.The.Episode.Title.Here.ITALiAN.ENGLiSH.1080p.AMZN.WEB.DDP5.1.H.264.mkv';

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
  {
    guid: 'f3', name: longName, size: 2_150_000_000, currentSize: 0,
    speed: 0, timeMissing: 0, botName: 'EX|Serie|02', state: 'incomplete',
    arrJob: { nzoId: 'xg_3', category: 'sonarr', client: 'Sonarr' },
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
  const manual = i % 7 === 2;
  const finished = Date.UTC(2026, 11, 19, 21, 0) - i * 47 * 60_000;
  return {
    id: 57 - i,
    nzoId: manual ? null : `xg_h${i}`,
    name: i === 0 ? longName : show ? `Example.Show.2x${String(10 - (i % 10)).padStart(2, '0')}.iTALiAN.1080p.WEB-DL.x264-EX.mkv` : `Example.Movie.${1990 + i}.iTALiAN.1080p.BluRay.x264-EX.mkv`,
    category: manual ? null : show ? 'sonarr' : 'radarr',
    manual,
    bot: show ? 'EX|Serie|02' : 'EX|Film|03',
    network: 'irc.example-files.org',
    client: i > 50 || manual ? null : show ? 'Sonarr' : 'Radarr',
    status: failed ? 'failed' : 'completed',
    size: 420_000_000 + i * 53_000_000,
    added: new Date(finished - 25 * 60_000).toISOString(),
    completed: new Date(finished).toISOString(),
    duration: 25 * 60,
    failMessage: failed ? failures[i % failures.length] : null,
    storage: failed ? null : `/downloads/${show ? 'sonarr' : 'radarr'}/file${i}.mkv`,
  };
});

// [type, object 1, its parent, object 2]: a packet of its bot, a channel of its server
const events = [
  ['packetRequested', longName, 'EX|Serie|02'],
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
  ['downloadsPaused'],
  ['downloadsResumed'],
];
// XG's levels of the types (V1/Lists.cs, Level)
const levels = {
  info: ['packetCompleted', 'packetRequested', 'fileCompleted', 'serverConnected', 'channelJoined', 'botConnected', 'downloadsResumed'],
  warning: ['packetIncomplete', 'packetNameDifferent', 'packetRemoved', 'downloadsPaused'],
  error: ['packetBroken', 'packetFileMismatch', 'fileFinishFailed', 'serverConnectFailed', 'channelJoinFailed', 'channelBanned', 'channelKicked', 'botConnectFailed', 'botSubmittedWrongData', 'packetTooBig'],
};
const levelOf = (type) => Object.keys(levels).find((level) => levels[level].includes(type)) ?? 'debug';
// what XG logged for the failures, as the events answer it
const reasons = {
  serverConnectFailed: 'Could not connect to: irc.example-net.it:6697 Connection refused',
  botConnectFailed: 'attempt 3 of 3 failed (Connection refused 203.0.113.9:4021), disabling packet',
  packetFileMismatch: 'rollback check failed: the 102400 bytes sent from 734003200 on differ from the part already downloaded',
  downloadsPaused: 'Less than 100 MB free on /config/temp/: 87 MB free',
  downloadsResumed: '/config/temp/: 4096 MB free',
  fileFinishFailed: "cant move the file to /downloads/Example.Movie.1999.iTALiAN.720p.BluRay.x264-EX.mkv: Access to the path '/downloads/Example.Movie.1999.iTALiAN.720p.BluRay.x264-EX.mkv' is denied.",
};
const notifications = Array.from({ length: 74 }, (_, i) => {
  const [type, objectName1 = null, parentName1 = null, objectName2 = null] = events[i % events.length];
  return {
    guid: `n${i}`, type, level: levelOf(type), time: new Date(Date.UTC(2026, 11, 19, 21, 30) - i * 11 * 60_000).toISOString(),
    objectName1, parentName1, objectName2, parentName2: null, reason: reasons[type] ?? null,
  };
});

// the choices of Settings › UI, XG's default first
const uiChoices = {
  shortDateFormat: ['MMM D YYYY', 'DD MMM YYYY', 'MM/D/YYYY', 'MM/DD/YYYY', 'DD/MM/YYYY', 'YYYY-MM-DD'],
  longDateFormat: ['dddd, MMMM D YYYY', 'dddd, D MMMM YYYY'],
  timeFormat: ['HH:mm', 'h(:mm)a'],
  // the browser's, then Sonarr's zones: the list the UI shows and XG checks
  timeZone: ['', ...JSON.parse(readFileSync(new URL('../src/Utilities/Date/timeZones.json', import.meta.url), 'utf8')).map((zone) => zone.key)],
  theme: ['auto', 'light', 'dark'],
  headerColor: ['fullColor', 'gradient'],
};

// the settings without secrets, as GET /config answers them
const config = {
  autoRegisterNickserv: false,
  fileHandlers: [
    { regex: '\\.(rar|zip)$', process: { command: '/usr/bin/unrar', arguments: 'x "%PATH%" "%FOLDER%/"', next: { command: '/bin/rm', arguments: '"%PATH%"', next: null } } },
    { regex: '\\.mkv$', process: { command: '/usr/local/bin/notify-arr', arguments: '%FILENAME%', next: null } },
  ],
  ircNick: 'xg-example', ircPasswordSet: true, ircRegisterEmail: 'xg@example.org',
  maxDownloadSpeedInKB: 0, readyPath: '/downloads/', tempPath: '/config/temp/',
  useWebserver: true, webserverPort: 5556, maxDownloads: 3,
  bindAddress: '*', urlBase: '', instanceName: 'XDCCGetarr', applicationUrl: '', logLevel: 'info', logSizeLimit: 1,
  backupFolder: 'Backups', backupInterval: 7, backupRetention: 28, historyMaxAge: 365,
  // Settings › UI: XG's defaults
  shortDateFormat: 'MMM D YYYY', longDateFormat: 'dddd, MMMM D YYYY', timeFormat: 'HH:mm', timeZone: '', showRelativeDates: true,
  theme: 'auto', headerColor: 'fullColor', enableColorImpairedMode: false,
  authenticationMethod: 'forms', authenticationRequired: 'enabled', certificateValidation: 'enabled',
  username: 'xdccgetarr',
  trustedNetworks: [],
  allowedHosts: [],
  // Settings › Downloads
  categoryFolders: [{ category: 'tv', folder: 'tv' }, { category: 'movies', folder: 'Movies/XDCC' }],
  allCategoryFolders: false,
  minimumFreeSpace: 100,
  passiveDccPorts: '50000-50004', passiveDccPortsFile: '', passiveDccAddress: '', passiveDccAddressUrl: '',
  passiveDccDetectedAddress: '203.0.113.7',
  // what XG__AUTH__*, XG__SERVER__*, XG_CATEGORY_FOLDERS or XG_PASSIVE_DCC_* set in the environment: XG keeps them out of a PUT
  fromEnvironment: [],
  // the browser as XG sees it, behind no proxy
  clientAddress: '192.168.1.20', proxyAddress: null,
};

// as XG (AllowedHosts): whether the list lets the host in; empty or * for any
function allowsHost(hosts, host) {
  return hosts.length === 0 || hosts.includes('*') || hosts.some((entry) => entry === host || (entry.startsWith('*.') && host.endsWith(entry.slice(1))));
}

const LOCAL_ADDRESSES = '10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, 169.254.0.0/16 or a local IPv6 network';

// as XG (SecurityChange): what must be confirmed before a security change is saved
function securityWarnings(next, host) {
  const warnings = [];
  if (next.allowedHosts.join(',') !== config.allowedHosts.join(',') && !allowsHost(next.allowedHosts, host)) {
    warnings.push(`The host this page was opened under (${host}) is not in the new Allowed Hosts: XG will answer 400 to everything under it, this page included. Only editing xg.config undoes it.`);
  }
  if (next.authenticationMethod !== config.authenticationMethod && next.authenticationMethod === 'external') {
    warnings.push('Authentication becomes External: XG asks nobody for a password. Only safe behind a proxy that does the login, with XG reachable through that proxy only.');
  }
  if (next.authenticationMethod !== config.authenticationMethod && next.authenticationMethod === 'basic') {
    warnings.push('Authentication becomes Basic: the browser asks for the username and the web password in a window of its own, and there is no logout.');
  }
  const wider = next.authenticationRequired !== config.authenticationRequired && next.authenticationRequired !== 'enabled' &&
    (config.authenticationRequired === 'enabled' || next.authenticationRequired === 'disabledForLocalAddresses');
  if (next.authenticationMethod !== 'external' && wider) {
    warnings.push(next.authenticationRequired === 'disabledForLocalAddresses'
      ? `Authentication is no longer required from local addresses: anyone in ${LOCAL_ADDRESSES} uses XG without a password, and so does whoever a trusted proxy names as one.`
      : 'Authentication is no longer required from this host itself: whatever runs on it uses XG without a password.');
  }
  const openToRebinding = (policy) => policy.authenticationMethod !== 'external' && policy.authenticationRequired !== 'enabled' && allowsHost(policy.allowedHosts, 'any.example');
  if (openToRebinding(next) && !openToRebinding(config)) {
    warnings.push(`Any host is allowed while the login is skipped for ${next.authenticationRequired === 'disabledForLocalhost' ? 'this host itself' : 'local addresses'}: any site a browser on your network opens can point a name of its own at XG and use it without a password (DNS rebinding). Set Allowed Hosts to the names you open XG under.`);
  }
  if (next.authenticationMethod !== 'external' && next.authenticationRequired !== 'enabled') {
    const added = next.trustedNetworks.filter((network) => !config.trustedNetworks.includes(network));
    if (added.length > 0) {
      warnings.push(`XG believes X-Forwarded-For from ${added.join(', ')} too: whoever is there can name a local address and skip the login. Add only your reverse proxy.`);
    }
  }
  const strictness = ['enabled', 'disabledForLocalAddresses', 'disabled'];
  if (strictness.indexOf(next.certificateValidation) > strictness.indexOf(config.certificateValidation)) {
    warnings.push(next.certificateValidation === 'disabled'
      ? 'Certificate Validation becomes Disabled: no certificate is checked, so anyone between XG and xdcc.eu, an IRC server on TLS, the IP lookup or a webhook can read and change what XG sends, the NickServ password and webhook tokens included.'
      : 'Certificate Validation becomes Disabled for Local Addresses: certificates of servers that resolve to local addresses only are no longer checked, so anyone on your network who poses as such a server, or makes a server\'s name resolve to a local address, can read and change what XG sends it, the NickServ password and webhook tokens included.');
  }
  return warnings;
}

// made-up keys, in the shape of XG's (a guid)
const apiKeys = [
  { id: 'k1', name: 'Prowlarr', key: '3f2b8c1e-5d4a-4c7b-9e1f-0a6d2b7c8e91', enabled: true, successCount: 1287, errorCount: 3 },
  { id: 'k2', name: 'Radarr', key: '8a1d4e7c-2b9f-4f3a-b6c5-d0e9f8a7b6c5', enabled: true, successCount: 412, errorCount: 0 },
  { id: 'k3', name: 'Sonarr', key: 'c4e7a1b2-9d8f-4e6c-a5b3-f1e2d3c4b5a6', enabled: false, successCount: 0, errorCount: 12 },
];

// the saved searches: a term and the size a packet must exceed (bytes)
const searches = [
  { guid: 'q1', name: 'example movie', size: 0 },
  { guid: 'q2', name: 'example movie', size: 2_147_483_648 },
  { guid: 'q3', name: 'example show 1x05', size: 0 },
];


// as XG (ChannelMessage): one line of at most 400 bytes, empty for none
function channelMessage(body) {
  const message = body?.messageAfterConnect;
  if (message === undefined || message === null) return {};
  // eslint-disable-next-line no-control-regex
  if (typeof message !== 'string' || /[\u0000-\u001f\u007f-\u009f]/.test(message) || Buffer.byteLength(message) > 400) {
    return { status: 400, message: 'messageAfterConnect must be one line of at most 400 bytes in UTF-8, without control characters' };
  }
  return { value: message.trim() ? message : null };
}

// The Stats page's samples (GET /stats), every 5 minutes for the last 35 days: XG was
// off for 3 hours last night and for 2 days two weeks ago; irc.example-net.it was down
// for 2.5 hours this morning and is down again now (as /health says); irc.example-old.net
// was enabled until 10 days ago
const STATS_INTERVAL = 300;
// System → Backup: a scheduled and a manual backup; a restore answers, the mock does not restart
const backups = [
  { id: 1834729115, name: 'xg_2026.12.21_0725.zip', type: 'scheduled', size: 1_482_311, time: '2026-12-21T06:25:30Z' },
  { id: 772041893, name: 'xg_2026.12.14_0725.zip', type: 'manual', size: 1_401_977, time: '2026-12-14T06:25:12Z' },
].map((b) => ({ ...b, path: `/system/backup/${b.id}/file` }));

// System → Tasks: XG's recurring jobs with their default intervals, times relative to now;
// the queue holds the scheduled runs of the last 2 hours (of those every 5 minutes or
// less often) and what POST /command started, which ends 2 seconds later
const taskList = [
  { id: 1, name: 'Remove Offline Bots', taskName: 'RemoveOfflineBots', interval: 20, last: -8 * 60, duration: 0.004, canRunNow: true },
  { id: 2, name: 'Stats Sample', taskName: 'StatsSample', interval: 5, last: -3 * 60, duration: 0.012, canRunNow: false },
  { id: 3, name: 'Backup', taskName: 'Backup', interval: 7 * 24 * 60, last: -14 * 3600, duration: 0.84, canRunNow: true },
  { id: 4, name: 'Process IRC Queues', taskName: 'ProcessIrcQueues', interval: 5 / 60, last: -2, duration: 0.001, canRunNow: false },
  { id: 5, name: 'Update Search Index', taskName: 'UpdateSearchIndex', interval: 1, last: -35, duration: 0.18, canRunNow: true },
  { id: 6, name: 'Check Silent Bots', taskName: 'CheckSilentBots', interval: 1, last: -20, duration: 0.002, canRunNow: true },
];
const taskRuns = [];
let lastCommandId = 0;
const iso = (ms) => new Date(ms).toISOString();
{
  const now = Date.now();
  const runs = [];
  for (const task of taskList) {
    for (let at = now + task.last * 1000; at > now - 2 * 3600_000 && task.interval >= 5; at -= task.interval * 60_000) {
      runs.push({ task, at });
    }
  }
  runs.sort((a, b) => a.at - b.at);
  for (const { task, at } of runs) {
    taskRuns.push({ id: ++lastCommandId, task, trigger: 'scheduled', queued: at, started: at, ended: at + task.duration * 1000 });
  }
}

const loaded = Date.now();

function taskResource(task, now) {
  const intervalMs = task.interval * 60_000;
  // its schedule goes on from when the mock started; a run now moves it, as in XG
  const manual = taskRuns.filter((r) => r.task === task && r.trigger === 'manual' && r.ended <= now).at(-1);
  const base = manual ? manual.ended : loaded + task.last * 1000;
  const started = base + Math.max(0, Math.floor((now - base) / intervalMs)) * intervalMs;
  const fromRun = manual && started === base;
  const ended = fromRun ? manual.ended : started + task.duration * 1000;
  return {
    id: task.id,
    name: task.name,
    taskName: task.taskName,
    interval: task.interval,
    lastExecution: iso(ended),
    lastStartTime: iso(fromRun ? manual.started : started),
    lastDuration: fromRun ? Math.round(manual.ended - manual.started) / 1000 : task.duration,
    nextExecution: iso(started + intervalMs),
    canRunNow: task.canRunNow,
    isRunning: taskRuns.some((r) => r.task === task && r.ended > now),
  };
}

function commandResource(run, now) {
  const ended = run.ended <= now;
  return {
    id: run.id,
    name: run.task.taskName,
    commandName: run.task.name,
    message: ended ? 'Completed' : null,
    body: {},
    status: ended ? 'completed' : 'started',
    trigger: run.trigger,
    queued: iso(run.queued),
    started: iso(run.started),
    ended: ended ? iso(run.ended) : null,
    duration: ended ? Math.round(run.ended - run.started) / 1000 : null,
  };
}

// an empty zip: the end of central directory record only
const emptyZip = new Uint8Array([0x50, 0x4b, 0x05, 0x06, ...new Array(18).fill(0)]);

const stats = (() => {
  const step = STATS_INTERVAL * 1000;
  const now = Math.floor(Date.now() / step) * step;
  const hours = (h) => h * 3600 * 1000;
  const off = [[now - hours(15), now - hours(12)], [now - hours(24 * 15), now - hours(24 * 13)]];
  let seed = 7;
  const random = () => ((seed = (seed * 16807) % 2147483647) / 2147483647);
  const samples = [];
  for (let time = now - hours(24 * 35); time <= now; time += step) {
    if (off.some(([start, end]) => time > start && time < end)) continue;
    const ago = now - time;
    const hour = new Date(time).getHours();
    // downloads come in bursts, more in the evening: a few MB/s while one runs
    const busy = random() < (hour >= 18 || hour < 1 ? 0.55 : 0.25);
    const bytesReceived = busy ? Math.round((0.8 + random() * 3.2) * 1_000_000 * STATS_INTERVAL) : random() < 0.3 ? Math.round(random() * 40_000_000) : 0;
    const networks = [
      { guid: 's1', name: 'irc.example-files.org', connected: !(ago > hours(30) && ago < hours(30.4)) },
      { guid: 's2', name: 'irc.example-net.it', connected: !((ago > hours(4.5) && ago < hours(7)) || ago < hours(0.8)) },
    ];
    if (ago > hours(24 * 10)) networks.push({ guid: 's3', name: 'irc.example-old.net', connected: true });
    const days = (hours(24 * 35) - ago) / hours(24);
    samples.push({
      time: new Date(time).toISOString().replace('.000Z', 'Z'),
      bytesReceived,
      botsOnline: Math.round(46 + 6 * Math.sin(time / hours(5)) + random() * 4) - (networks[1].connected ? 0 : 9),
      packets: Math.round(3800 + days * 14 + 60 * Math.sin(time / hours(9))),
      networks,
    });
  }
  return samples;
})();

// unix seconds or an ISO date, as XG reads them (V1/Stats.cs)
function statsTime(value) {
  if (/^\d+$/.test(value)) return Number(value) * 1000;
  return value.length >= 10 && /^\d/.test(value) ? Date.parse(/[zZ]|[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`) : NaN;
}

function paged(records, params, sortKey, sortDirection = 'descending') {
  const page = Number(params.get('page') ?? 1);
  const pageSize = Number(params.get('pageSize') ?? 50);
  return { page, pageSize, sortKey, sortDirection, totalRecords: records.length, records: records.slice((page - 1) * pageSize, page * pageSize) };
}

// the packets whose name has every word of the term
function matching(params) {
  const term = (params.get('term') ?? '').toLowerCase().split(/\s+/);
  return packets.filter((p) => term.every((t) => p.name.toLowerCase().includes(t)));
}

// as XG (Paging.ParseChoice): a missing parameter is the default, an unknown one a 400
function choice(params, name, fallback, choices) {
  const value = params.get(name)?.trim() || fallback;
  return choices.includes(value) ? { value } : { status: 400, message: `${name} must be one of ${choices.join(', ')}` };
}

// sorted like a list of XG: newest first unless asked otherwise
function sortBy(records, value, descending) {
  return [...records].sort((a, b) => {
    const [x, y] = [value(a), value(b)];
    const order = typeof x === 'string' ? x.localeCompare(y, undefined, { sensitivity: 'base' }) : x - y;
    return descending ? -order : order;
  });
}

const logLine = (time, level, logger, message) => `${time}|${level}|${logger}|${message}\n`;
const logFiles = [
  {
    filename: 'xg.txt',
    lastWriteTime: '2026-12-21T07:34:43Z',
    text:
      logLine('2026-12-21 07:34:43.1', 'INFO', 'XG.Business.App', 'Load() 1008 objects') +
      logLine('2026-12-21 07:34:44.0', 'INFO', 'XG.Plugin.Webserver.Kestrel.KestrelHost', 'Start() listening on * port 5556'),
  },
  {
    filename: 'xg.1.txt',
    lastWriteTime: '2026-12-20T23:59:12Z',
    text: logLine('2026-12-20 23:59:12.4', 'INFO', 'XG.Business.App', 'OnShutdown() triggered by SIGTERM'),
  },
  {
    filename: 'xg.2.txt',
    lastWriteTime: '2026-12-18T11:12:05Z',
    text: logLine('2026-12-18 11:12:05.9', 'INFO', 'XG.Business.App', 'Load() 1002 objects'),
  },
  {
    filename: 'xg.debug.txt',
    lastWriteTime: '2026-12-21T07:35:02Z',
    text: logLine('2026-12-21 07:35:02.7', 'DEBUG', 'XG.Plugin.Irc.IrcConnection', 'WriteLine(NickServ [credentials redacted])'),
  },
];

const discordFields = [
  { name: 'webHookUrl', label: 'Webhook URL', helpText: 'Discord channel webhook url', type: 'url', privacy: 'apiKey', required: true, value: '' },
  { name: 'username', label: 'Username', helpText: 'The username to post as, defaults to Discord webhook default', type: 'textbox', privacy: 'userName', required: false, value: '' },
  { name: 'avatar', label: 'Avatar', helpText: 'Link to an image, e.g. https://example.com/xg.png, shown as the picture of these messages in Discord; empty keeps the webhook\'s own', type: 'url', privacy: 'normal', required: false, value: '' },
  { name: 'author', label: 'Author', helpText: 'Override the embed author that shows for this notification. Blank is instance name', type: 'textbox', privacy: 'normal', required: false, value: '' },
];
const webhookFields = [
  { name: 'url', label: 'Webhook URL', helpText: null, type: 'url', privacy: 'normal', required: true, value: '' },
  { name: 'method', label: 'Method', helpText: 'Which HTTP method to use submit to the Webservice', type: 'select', privacy: 'normal', required: false, value: 'POST', selectOptions: ['POST', 'PUT'] },
  { name: 'username', label: 'Username', helpText: null, type: 'textbox', privacy: 'userName', required: false, value: '' },
  { name: 'password', label: 'Password', helpText: null, type: 'password', privacy: 'password', required: false, value: '' },
];
const noTriggers = { onGrab: false, onDownload: false, onFailure: false, onHealthIssue: false, onHealthRestored: false, includeHealthWarnings: false };
const connectSchema = [
  { id: 0, name: 'Discord', implementation: 'Discord', implementationName: 'Discord', ...noTriggers, fields: discordFields },
  { id: 0, name: 'Webhook', implementation: 'Webhook', implementationName: 'Webhook', ...noTriggers, fields: webhookFields },
];
const connections = [
  {
    id: 1, name: 'Homelab alerts', implementation: 'Discord', implementationName: 'Discord',
    ...noTriggers, onDownload: true, onFailure: true, onHealthIssue: true, onHealthRestored: true,
    fields: discordFields.map((f) => (f.name === 'webHookUrl' ? { ...f, value: 'https://discord.com/********' } : f.name === 'username' ? { ...f, value: 'XG' } : f)),
  },
];

export function fixtures(method, route, body) {
  const [path, search = ''] = route.split('?');
  const params = new URLSearchParams(search);

  if (method === 'GET' && path === '/system/status') {
    return { version: '4.0.0.0', startTime: '2026-12-19T18:49:45Z', uptimeSeconds: 93780, runtime: '.NET 10.0.6', appData: '/config/.config/XG/',
      isNetCore: true, runtimeVersion: '10.0.6', runtimeName: '.NET', isDocker: true, isContainerized: true,
      databaseType: 'sqLite', databaseVersion: '3.50.4', migrationVersion: 1, startupPath: '/app' };
  }
  // what XG's checks find in the servers and channels above
  if (method === 'GET' && path === '/health') {
    return [
      { source: 'ServerCheck', type: 'warning', message: 'Servers not connected: irc.example-net.it (connectionRefused)' },
      { source: 'ChannelCheck', type: 'warning', message: 'Channels that refused the join: #example-vip on irc.example-files.org (invite only), #example-ita on irc.example-net.it (banned)' },
    ];
  }
  // the folders of config above: one more than 90% full, the other more than 80%
  if (method === 'GET' && path === '/diskspace') {
    return [
      { path: config.tempPath, label: 'Temporary Folder', freeSpace: 14_200_000_000, totalSpace: 250_000_000_000 },
      { path: config.readyPath, label: 'Download Folder', freeSpace: 1_610_000_000_000, totalSpace: 11_900_000_000_000 },
    ];
  }
  if (method === 'GET' && path === '/stats') {
    const to = params.get('to') ? statsTime(params.get('to')) : Date.now();
    const from = params.get('from') ? statsTime(params.get('from')) : to - 24 * 3600 * 1000;
    if (Number.isNaN(to)) return { status: 400, message: 'to must be unix seconds or an ISO 8601 date' };
    if (Number.isNaN(from)) return { status: 400, message: 'from must be unix seconds or an ISO 8601 date' };
    if (from > to) return { status: 400, message: 'from must not be after to' };
    if (to - from > 35 * 24 * 3600 * 1000) return { status: 400, message: 'the range must not be longer than 35 days' };
    const samples = stats.filter((s) => Date.parse(s.time) >= from && Date.parse(s.time) <= to);
    return { from: new Date(from).toISOString(), to: new Date(to).toISOString(), intervalSeconds: STATS_INTERVAL, firstSample: stats[0]?.time ?? null, samples };
  }
  if (method === 'GET' && path === '/servers') return servers.map(withCount);
  if (method === 'POST' && path === '/servers') {
    const name = String(body?.name ?? '').trim();
    if (!name || /\s/.test(name)) return { status: 400, message: 'name is required, without spaces' };
    if (servers.some((s) => s.name === name)) return { status: 400, message: 'There is a server with this name already' };
    const added = { guid: `s${Date.now()}`, name, port: body?.port ?? (name.startsWith('ircs://') ? 6697 : 6667), enabled: true, connected: false, errorCode: null };
    servers.push(added);
    return withCount(added);
  }
  const server = path.match(/^\/servers\/(\w+)$/);
  if (server) {
    const found = servers.find((s) => s.guid === server[1]);
    if (!found) return undefined;
    if (method === 'PUT' && typeof body?.enabled === 'boolean') found.enabled = body.enabled;
    if (method === 'DELETE') {
      servers.splice(servers.indexOf(found), 1);
      channels.splice(0, channels.length, ...channels.filter((c) => c.serverGuid !== found.guid));
      return { status: 204 };
    }
    return withCount(found);
  }
  if (method === 'GET' && path === '/channels') {
    const guid = params.get('server');
    if (guid && !servers.some((s) => s.guid === guid)) return undefined;
    return channels.filter((c) => !guid || c.serverGuid === guid).sort((a, b) => a.name.localeCompare(b.name));
  }
  if (method === 'POST' && path === '/channels') {
    const name = String(body?.name ?? '').trim();
    if (!servers.some((s) => s.guid === body?.serverGuid)) return { status: 404, message: 'Unknown server' };
    if (!name.replace(/^#/, '') || /\s/.test(name)) return { status: 400, message: 'name is required, without spaces' };
    const channelName = name.startsWith('#') ? name : `#${name}`;
    if (channels.some((c) => c.serverGuid === body.serverGuid && c.name === channelName)) return { status: 400, message: 'The server has this channel already' };
    const message = channelMessage(body);
    if (message.status) return message;
    const added = { guid: `c${Date.now()}`, serverGuid: body.serverGuid, name: channelName, enabled: true, connected: false, userCount: 0, topic: null, errorCode: null, botCount: 0, askForVersion: false, messageAfterConnect: message.value ?? null };
    channels.push(added);
    return added;
  }
  const channel = path.match(/^\/channels\/(\w+)$/);
  if (channel) {
    const found = channels.find((c) => c.guid === channel[1]);
    if (!found) return undefined;
    if (method === 'PUT') {
      // checked before anything changes, as XG
      const message = channelMessage(body);
      if (message.status) return message;
      if (typeof body?.enabled === 'boolean') found.enabled = body.enabled;
      if (typeof body?.askForVersion === 'boolean') found.askForVersion = body.askForVersion;
      if ('value' in message) found.messageAfterConnect = message.value;
    }
    if (method === 'DELETE') {
      channels.splice(channels.indexOf(found), 1);
      return { status: 204 };
    }
    return found;
  }
  if (method === 'GET' && path === '/bots') {
    const found = channels.find((c) => c.guid === params.get('channel'));
    return found ? botsOf(found).sort((a, b) => a.name.localeCompare(b.name)) : undefined;
  }
  if (method === 'GET' && path === '/networks') return networks;
  if (method === 'GET' && path === '/packets') {
    // as XG: an unknown sort key is a 400, offline bots only when asked for
    const sortKey = params.get('sortKey') ?? 'name';
    if (!['name', 'id', 'size', 'lastUpdated', 'lastMentioned'].includes(sortKey)) return { status: 400, message: 'sortKey must be one of name, id, size, lastUpdated, lastMentioned' };
    const page = Number(params.get('page') ?? 1);
    const pageSize = Number(params.get('pageSize') ?? 50);
    const found = matching(params).filter((p) => (p.connected || params.get('offline') === 'true') && p.size > Number(params.get('size') ?? 0));
    const direction = params.get('sortDirection') === 'descending' ? -1 : 1;
    found.sort((a, b) => (a[sortKey] < b[sortKey] ? -1 : a[sortKey] > b[sortKey] ? 1 : 0) * direction);
    return { page, pageSize, totalRecords: found.length, records: found.slice((page - 1) * pageSize, page * pageSize) };
  }
  const packet = path.match(/^\/packets\/(\w+)$/);
  if (method === 'PUT' && packet) return packets.find((p) => p.guid === packet[1]);
  if (method === 'GET' && path === '/release') {
    // the networks answer for the online bots only, as XG
    return matching(params).filter((p) => p.connected).slice(0, 8).map((p) => ({
      guid: p.guid, title: p.name, size: p.size, botName: p.botName, channelName: p.channelName, serverName: p.serverName, packetId: p.id,
      age: Math.round((Date.now() - Date.parse(p.lastUpdated)) / 1000),
    }));
  }
  // a bot that left between the search and the grab
  if (method === 'POST' && path === '/release') return body?.guid === 'p3' ? { status: 404, message: 'Unknown packet' } : {};
  if (method === 'GET' && path === '/files') return files;
  const file = path.match(/^\/files\/(\w+)$/);
  if (method === 'DELETE' && file) {
    const found = files.findIndex((f) => f.guid === file[1]);
    if (found < 0) return undefined;
    files.splice(found, 1);
    return { status: 204 };
  }
  if (method === 'GET' && path === '/history') {
    const sortKey = choice(params, 'sortKey', 'completed', ['completed', 'name', 'client', 'bot', 'network', 'size', 'duration']);
    const sortDirection = choice(params, 'sortDirection', 'descending', ['ascending', 'descending']);
    const filter = choice(params, 'filter', 'all', ['all', 'completed', 'failed', 'manual']);
    const invalid = [sortKey, sortDirection, filter].find((c) => c.status);
    if (invalid) return invalid;
    const jobs = history.filter((j) => filter.value === 'all' || (filter.value === 'manual' ? j.manual : j.status === filter.value));
    return paged(sortBy(jobs, (j) => j[sortKey.value] ?? '', sortDirection.value === 'descending'), params, sortKey.value, sortDirection.value);
  }
  if (method === 'DELETE' && path === '/history') {
    history.length = 0;
    return { status: 204 };
  }
  if (method === 'GET' && path === '/system/task') {
    const now = Date.now();
    return taskList.map((task) => taskResource(task, now)).sort((a, b) => a.name.localeCompare(b.name));
  }
  const taskMatch = path.match(/^\/system\/task\/(\d+)$/);
  if (method === 'GET' && taskMatch) {
    const task = taskList.find((t) => String(t.id) === taskMatch[1]);
    return task ? taskResource(task, Date.now()) : { status: 404, message: 'Unknown task' };
  }
  if (method === 'GET' && path === '/command') {
    const now = Date.now();
    // as XG: the runs going first, then newest first; the last 50
    return taskRuns
      .slice(-50)
      .map((run) => commandResource(run, now))
      .sort((a, b) => (a.status === 'started') === (b.status === 'started') ? b.id - a.id : a.status === 'started' ? -1 : 1);
  }
  if (method === 'POST' && path === '/command') {
    const now = Date.now();
    const task = taskList.find((t) => t.taskName.toLowerCase() === String(body?.name ?? '').toLowerCase());
    if (!task) return { status: 404, message: 'Unknown task' };
    if (!task.canRunNow) return { status: 400, message: 'This task can not be run on demand' };
    const going = taskRuns.find((r) => r.task === task && r.ended > now);
    if (going) return commandResource(going, now);
    const run = { id: ++lastCommandId, task, trigger: 'manual', queued: now, started: now, ended: now + 2000 };
    taskRuns.push(run);
    return commandResource(run, now);
  }
  if (method === 'GET' && path === '/system/backup') {
    return backups;
  }
  if (method === 'POST' && path === '/system/backup') {
    const now = new Date();
    const stem = `xg_${now.toISOString().slice(0, 16).replace('T', '_').replaceAll('-', '.').replace(':', '')}`;
    // as XG: a second one in the same minute gets _(1), _(2), …
    let name = `${stem}.zip`;
    for (let n = 1; backups.some((b) => b.type === 'manual' && b.name === name); n++) name = `${stem}_(${n}).zip`;
    const backup = { id: now.getTime() % 2_000_000_000, name, type: 'manual', size: 1_490_000, time: now.toISOString() };
    backup.path = `/system/backup/${backup.id}/file`;
    backups.unshift(backup);
    return backup;
  }
  const backupMatch = path.match(/^\/system\/backup\/(\d+)(\/file)?$/);
  if (backupMatch && method === 'GET' && backupMatch[2]) {
    return backups.some((b) => String(b.id) === backupMatch[1]) ? { bytes: emptyZip, contentType: 'application/zip' } : { status: 404, message: 'no such backup' };
  }
  if (backupMatch && method === 'DELETE' && !backupMatch[2]) {
    const index = backups.findIndex((b) => String(b.id) === backupMatch[1]);
    if (index < 0) return { status: 404, message: 'no such backup' };
    backups.splice(index, 1);
    return { status: 204 };
  }
  if (method === 'POST' && path === '/system/backup/restore/upload') {
    return body?.zip?.length ? { status: 400, message: 'It is no XG backup: it holds neither xgobjects.sqlite nor xg.config' } : { status: 400, message: 'The body must be the zip of a backup' };
  }
  if (method === 'POST' && /^\/system\/backup\/restore\/\d+$/.test(path)) {
    // the web password of the mock, as XG asks for its own
    return body?.password === 'test' ? { restartRequired: true } : { status: 401, body: { message: 'The password is wrong', passwordRequired: true } };
  }
  // System → Log Files: the current file, two rolled ones (an older one shows its date), the debug file
  if (method === 'GET' && path === '/log/file') {
    return logFiles.map(({ text, ...file }) => ({ ...file, size: text.length }));
  }
  if (method === 'GET' && path.startsWith('/log/file/')) {
    const file = logFiles.find((f) => f.filename === decodeURIComponent(path.slice('/log/file/'.length)));
    return file ? { text: file.text } : { status: 404, message: 'no such log file' };
  }
  if (method === 'DELETE' && path === '/log/file') {
    logFiles.splice(0, logFiles.length);
    return { status: 204 };
  }
  if (method === 'GET' && path === '/notifications') {
    const sortDirection = choice(params, 'sortDirection', 'descending', ['ascending', 'descending']);
    const level = choice(params, 'level', 'all', ['all', 'info', 'warning', 'error']);
    const invalid = [sortDirection, level].find((c) => c.status);
    if (invalid) return invalid;
    const found = notifications.filter((n) => level.value === 'all' || n.level === level.value);
    return paged(sortBy(found, (n) => n.time, sortDirection.value === 'descending'), params, 'time', sortDirection.value);
  }
  if (method === 'DELETE' && path === '/notifications') {
    notifications.splice(0, notifications.length);
    return { status: 204 };
  }
  if (method === 'GET' && path === '/config') return config;
  if (method === 'PUT' && path === '/config') {
    // as XG: the file handlers and the flags are not changed, an empty password keeps the old one
    const { fileHandlers, ircPasswordSet, ircPassword, clientAddress, proxyAddress, confirm, fromEnvironment, passiveDccDetectedAddress, ...rest } = body ?? {};
    const setByEnvironment = config.fromEnvironment.find((name) => name in rest && JSON.stringify(rest[name]) !== JSON.stringify(config[name]));
    if (setByEnvironment) return { status: 400, message: `${setByEnvironment} is set from the environment: change it there` };
    // as XG (UiOptions): Sonarr's choices only
    const wrongChoice = Object.entries(uiChoices).find(([name, values]) => name in rest && !values.includes(rest[name]));
    if (wrongChoice?.[0] === 'timeZone') return { status: 400, message: `timeZone ${rest.timeZone} is not one of the time zones of Settings › UI` };
    if (wrongChoice) return { status: 400, message: `${wrongChoice[0]} must be one of ${wrongChoice[1].join(', ')}` };
    // as XG (CategoryFolders): a folder below the Download Folder
    const wrongFolder = (rest.categoryFolders ?? []).find((row) => !row?.folder?.trim() || /^[/\\~]/.test(row.folder) || row.folder.split(/[/\\]/).includes('..'));
    if (wrongFolder) return { status: 400, message: `categoryFolders: the folder '${wrongFolder.folder}' must be relative to the Download Folder: not absolute, and without '..'` };
    delete rest.allowedNetworks;
    delete rest.trustedHostNames;
    const warnings = securityWarnings({ ...config, ...rest }, 'localhost');
    if (warnings.length > 0 && !confirm) {
      return { status: 400, body: { message: 'Confirm these changes with confirm: true: ' + warnings.join(' '), confirmationRequired: true, changes: warnings } };
    }
    Object.assign(config, rest);
    if (ircPassword) config.ircPasswordSet = true;
    return config;
  }
  // as XG (FileHandlerUpdate): a regex and commands with arguments, replacing all of them
  if (method === 'PUT' && path === '/config/filehandlers') {
    const handlers = body?.fileHandlers;
    // the web password again, as XG asks it (the mock's is test)
    if (body?.password !== 'test') {
      return { status: 401, body: { message: body?.password ? 'The password is wrong' : 'The web password is needed to change the file handlers', passwordRequired: true } };
    }
    const steps = (process) => (process ? [process, ...steps(process.next)] : []);
    if (!Array.isArray(handlers)) return { status: 400, message: 'fileHandlers is required, a list' };
    const wrong = handlers.findIndex((h) => !h?.regex?.trim() || !h.process || steps(h.process).some((p) => !p.command?.trim() || !p.arguments?.trim()));
    if (wrong >= 0) return { status: 400, message: `fileHandlers[${wrong}] needs a regex and commands with arguments` };
    config.fileHandlers = handlers;
    return config;
  }
  // the login of the mock stays xdccgetarr and "test", for the next pass of the screenshots
  if (method === 'PUT' && path === '/password') {
    // xgisgreat: the default, which the Authentication Required modal sends (cookie mockDefault=1)
    if (body?.currentPassword !== 'test' && body?.currentPassword !== 'xgisgreat') return { status: 400, message: 'The current password is wrong' };
    if (body?.newPassword === 'xgisgreat') return { status: 400, message: "newPassword must not be XG's default password" };
    if (body?.username !== undefined && (!String(body.username).trim() || String(body.username).includes(':'))) {
      return { status: 400, message: "username must not be empty or contain ':'" };
    }
    return body?.newPassword?.trim() || (body?.newPassword === undefined && body?.username !== undefined)
      ? { status: 204 }
      : { status: 400, message: 'newPassword must not be empty' };
  }
  if (method === 'GET' && path === '/searches') return [...searches].sort((a, b) => a.name.localeCompare(b.name));
  // as XG (SavedSearches): a term, the same term and size only once
  if ((method === 'POST' && path === '/searches') || (method === 'PUT' && path.startsWith('/searches/'))) {
    const found = method === 'PUT' ? searches.find((s) => `/searches/${s.guid}` === path) : null;
    if (method === 'PUT' && !found) return undefined;
    const name = String(body?.name ?? found?.name ?? '').trim();
    const size = body?.size ?? found?.size ?? 0;
    if (!name) return { status: 400, message: 'name is required' };
    const same = searches.find((s) => s.name === name && s.size === size);
    if (same && same !== found) return method === 'POST' ? same : { status: 400, message: 'There is a saved search with this term and size already' };
    const search = found ?? { guid: `q${Date.now()}` };
    Object.assign(search, { name, size });
    if (!found) searches.push(search);
    return search;
  }
  if (method === 'DELETE' && path.startsWith('/searches/')) {
    const found = searches.findIndex((s) => `/searches/${s.guid}` === path);
    if (found < 0) return undefined;
    searches.splice(found, 1);
    return { status: 204 };
  }
  // Settings › Connect: a Discord connection; the token never answered whole, as XG
  if (method === 'GET' && path === '/notification/schema') return connectSchema;
  if (method === 'GET' && path === '/notification') return connections;
  // the web password for every change and for the Test of a saved one, as the file handlers (mock: 'test')
  const connectDenied = () =>
    body?.password !== 'test'
      ? { status: 401, body: { message: body?.password ? 'The password is wrong' : 'The web password is needed to change the connections', passwordRequired: true } }
      : null;
  if (method === 'POST' && path === '/notification/test') {
    if (body?.id) {
      const denied = connectDenied();
      if (denied) return denied;
    }
    return body?.fields?.some((f) => f.value?.includes('fail')) ? { status: 400, message: 'The server answered 404 Not Found' } : {};
  }
  if (method === 'POST' && path === '/notification') {
    const denied = connectDenied();
    if (denied) return denied;
    const added = { ...body, id: Math.max(0, ...connections.map((c) => c.id)) + 1 };
    const { password: _p, ...kept } = added;
    connections.push(kept);
    return kept;
  }
  const connection = path.match(/^\/notification\/(\d+)$/);
  if (connection) {
    const index = connections.findIndex((c) => c.id === Number(connection[1]));
    if (index < 0) return { status: 404, message: 'Unknown connection' };
    if (method === 'PUT' || method === 'DELETE') {
      const denied = connectDenied();
      if (denied) return denied;
    }
    if (method === 'PUT') {
      const { password: _p, ...kept } = body;
      connections[index] = { ...kept, id: connections[index].id };
      return connections[index];
    }
    if (method === 'DELETE') {
      connections.splice(index, 1);
      return { status: 204 };
    }
  }
  if (method === 'GET' && path === '/apikeys') return [...apiKeys].sort((a, b) => a.name.localeCompare(b.name));
  if (method === 'POST' && path === '/apikeys') {
    const name = String(body?.name ?? '').trim();
    if (!name) return { status: 400, message: 'name is required' };
    if (apiKeys.some((k) => k.name === name)) return { status: 400, message: 'There is an api key with this name already' };
    const apiKey = { id: `k${Date.now()}`, name, key: crypto.randomUUID(), enabled: false, successCount: 0, errorCount: 0 };
    apiKeys.push(apiKey);
    return apiKey;
  }
  const apiKey = path.match(/^\/apikeys\/(\w+)$/);
  if (apiKey) {
    const found = apiKeys.find((k) => k.id === apiKey[1]);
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
