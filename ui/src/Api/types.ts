// The resources of XDCCGetarr's /api/v1 (README, "Web API v1").
export interface Paged<T> {
  page: number;
  pageSize: number;
  sortKey?: string;
  sortDirection?: 'ascending' | 'descending';
  totalRecords: number;
  records: T[];
}

export interface SystemStatus {
  version: string;
  startTime: string;
  uptimeSeconds: number;
  runtime?: string;
}

// A problem of GET /health, as Sonarr's health checks
export interface HealthItem {
  // the check that found it: ServerCheck, ChannelCheck, ApiKeyCheck, FolderCheck
  source: string;
  type: 'warning' | 'error';
  message: string;
}

// The space of a folder XG writes to (GET /diskspace); sizes are null with an error
export interface DiskSpace {
  path: string;
  label: string;
  freeSpace: number | null;
  totalSpace: number | null;
  error?: string | null;
}

export interface Server {
  guid: string;
  name: string;
  port: number;
  enabled: boolean;
  connected: boolean;
  // camelCase enum name (connectionRefused, ...), null when there is none
  errorCode?: string | null;
  channelCount: number;
}

export interface Channel {
  guid: string;
  serverGuid: string;
  name: string;
  enabled: boolean;
  connected: boolean;
  userCount: number;
  topic?: string | null;
  // the IRC numeric of the last error (474: banned), null when there is none
  errorCode?: number | null;
  botCount: number;
  askForVersion: boolean;
  // what XG says in the channel after every join, null for nothing
  messageAfterConnect?: string | null;
}

export interface Packet {
  guid: string;
  botGuid: string;
  botName: string;
  channelName: string;
  serverName: string;
  id: number;
  name: string;
  size: number;
  enabled: boolean;
  connected: boolean;
  // dates are null when it never happened
  lastUpdated?: string | null;
  lastMentioned?: string | null;
  downloading: boolean;
  // percent, 0-100
  progress?: number | null;
}

export interface Release {
  guid: string;
  title: string;
  size: number;
  botName: string;
  channelName: string;
  serverName: string;
  packetId: number;
  // seconds, null when not known
  age?: number | null;
}

export interface ArrJob {
  nzoId: string;
  category: string;
  // from the User-Agent of the *arr that added it; null for older jobs
  client?: string | null;
}

export interface XgFile {
  guid: string;
  name: string;
  size: number;
  currentSize: number;
  speed: number;
  timeMissing: number;
  packetGuid?: string;
  botName?: string;
  state: 'downloading' | 'incomplete';
  arrJob?: ArrJob | null;
}

export interface HistoryItem {
  nzoId: string;
  name: string;
  category: string;
  // the User-Agent name of the *arr that added it; null for older jobs
  client?: string | null;
  status: 'completed' | 'failed' | 'active';
  size: number;
  added?: string | null;
  completed?: string | null;
  // only for failed jobs
  failMessage?: string | null;
  // the file path, only for completed jobs
  storage?: string | null;
}

// Notification.Types of XG, camelCase
export type NotificationType =
  | 'none'
  | 'packetCompleted'
  | 'packetIncomplete'
  | 'packetBroken'
  | 'packetFileMismatch'
  | 'packetNameDifferent'
  | 'packetRequested'
  | 'packetRemoved'
  | 'fileCompleted'
  | 'fileFinishFailed'
  | 'serverConnected'
  | 'serverConnectFailed'
  | 'channelJoined'
  | 'channelJoinFailed'
  | 'channelBanned'
  | 'channelParted'
  | 'channelKicked'
  | 'botConnected'
  | 'botConnectFailed'
  | 'botSubmittedWrongData';

// object 1 is a packet (its parent the bot), a channel (the server), a server or a file
export interface XgNotification {
  guid: string;
  type: NotificationType;
  // how bad it was; debug for what nobody needs to see (a channel parted)
  level: 'info' | 'warning' | 'error' | 'debug';
  time?: string | null;
  objectName1?: string | null;
  parentName1?: string | null;
  objectName2?: string | null;
  parentName2?: string | null;
}

// A file handler runs its processes, one after the other, on every finished file whose
// full path matches the regex; PUT /config/filehandlers replaces all of them.
export interface FileHandlerProcess {
  command?: string | null;
  arguments?: string | null;
  next?: FileHandlerProcess | null;
}

export interface FileHandler {
  regex?: string | null;
  process?: FileHandlerProcess | null;
}

// The settings without secrets: the *PasswordSet flags instead of the passwords
export interface XgConfig {
  autoRegisterNickserv: boolean;
  fileHandlers: FileHandler[];
  ircNick?: string | null;
  ircPasswordSet: boolean;
  ircRegisterEmail?: string | null;
  // per download, in units of 1000 bytes per second; 0 for no limit
  maxDownloadSpeedInKB: number;
  readyPath?: string | null;
  tempPath?: string | null;
  useWebserver: boolean;
  webserverPort: number;
  // 0 for no limit
  maxDownloads: number;
}

// A PUT /config: a field left out keeps its value, and so does an empty password
export type ConfigUpdate = Partial<
  Omit<XgConfig, 'fileHandlers' | 'ircPasswordSet'>
> & {
  ircPassword?: string;
};

export interface ApiKey {
  // names the key in URLs without giving it away (proxies log URLs)
  id: string;
  name: string;
  // what Prowlarr, Sonarr and Radarr send
  key: string;
  enabled: boolean;
  successCount: number;
  errorCount: number;
}

// A network definition loaded at start (README, "Network definitions and search")
export interface NetworkDefinition {
  id: string;
  file: string;
  name: string;
  host: string;
  port: number;
  tls: boolean;
  channels: string[];
  // looked up on xdcc.eu, or by asking the bots
  xdccEu: boolean;
  search: boolean;
  // the same for every network: the settings have one NickServ password
  hasNickServPassword: boolean;
}

// A saved search of XG: the term, and the size in bytes a
// packet must be larger than, 0 for any
export interface SavedSearch {
  guid: string;
  name: string;
  size: number;
}

// A bot of a channel (GET /bots?channel=): what XG knows of it, and what the bot
// itself announced (the info* fields, 0 while it said nothing)
export interface Bot {
  guid: string;
  channelGuid: string;
  name: string;
  enabled: boolean;
  // in the channel now
  connected: boolean;
  // XG downloads from it (active), or waits in its queue (waiting)
  state: 'idle' | 'active' | 'waiting';
  // XG's place in the bot's queue, and the seconds the bot said it would take
  queuePosition: number;
  queueTime: number;
  // bytes per second of XG's downloads from it
  speed: number;
  packetCount: number;
  lastMessage?: string | null;
  lastMessageTime?: string | null;
  lastContact?: string | null;
  // bytes per second the bot sends to everybody, and its record
  infoSpeedCurrent: number;
  infoSpeedMax: number;
  // free slots of all, queued downloads of the queue's length
  infoSlotCurrent: number;
  infoSlotTotal: number;
  infoQueueCurrent: number;
  infoQueueTotal: number;
  hasNetworkProblems: boolean;
  // XG cannot take a passive DCC transfer
  offersPassiveDccOnly: boolean;
}

// GET /stats: the samples XG takes every 5 minutes while it runs; a gap is time XG was off
export interface StatsNetwork {
  guid: string;
  name: string | null;
  connected: boolean;
}

export interface StatsSample {
  time: string;
  // bytes received since the sample before
  bytesReceived: number;
  botsOnline: number;
  packets: number;
  // the networks enabled at the time: a disabled one is missing
  networks: StatsNetwork[];
}

export interface Stats {
  from: string;
  to: string;
  intervalSeconds: number;
  samples: StatsSample[];
}
