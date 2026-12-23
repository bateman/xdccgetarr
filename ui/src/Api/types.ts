// The resources of XDCCGetarr's /api/v1 (docs/api.md).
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
  // XG's folder: xg.config, the store, logs/
  appData?: string;
  isNetCore: boolean;
  runtimeVersion: string;
  runtimeName: string;
  isDocker: boolean;
  isContainerized: boolean;
  // 'sqLite', as Sonarr writes it
  databaseType: string;
  databaseVersion: string;
  // the store's schema version
  migrationVersion: number;
  startupPath: string;
}

// A file of System → Log Files, newest first
export interface LogFile {
  filename: string;
  lastWriteTime: string;
  size: number;
}

// A problem of GET /health, as Sonarr's health checks
export interface HealthItem {
  // the check that found it: ServerCheck, ChannelCheck, ApiKeyCheck, FolderCheck, PasswordResetTokenCheck
  source: string;
  // a notice says something worth knowing, as Sonarr's
  type: 'notice' | 'warning' | 'error';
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
  id: number;
  // the job of the app; null for a download started in XG
  nzoId?: string | null;
  name: string;
  category: string;
  // the User-Agent name of the *arr that added it; null for older jobs
  client?: string | null;
  // started in XG's own pages
  manual: boolean;
  bot?: string | null;
  network?: string | null;
  status: 'completed' | 'failed' | 'active';
  size: number;
  added?: string | null;
  completed?: string | null;
  // seconds from added to completed
  duration?: number | null;
  // only for failed downloads
  failMessage?: string | null;
  // the file path, only for completed downloads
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
  | 'botSubmittedWrongData'
  | 'downloadsPaused'
  | 'downloadsResumed'
  | 'packetTooBig';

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
  // why it failed, as XG logged it; null when the event says it all
  reason?: string | null;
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
// GET /auth: whether this browser may use XG, and whether it needs the login page
export interface AuthState {
  loggedIn: boolean;
  authenticationMethod?: AuthenticationMethod;
  // false when the security settings let this browser in (no logout then)
  loginRequired?: boolean;
  // for a browser that is in: XG still has the web password every XG starts with, and asks
  // for one of the owner's own first (Sonarr's Authentication Required)
  passwordIsDefault?: boolean;
}

// Settings › General › Security, as Sonarr's: the login page, the browser's own
// password prompt, or none because a proxy in front of XG does the login
export type AuthenticationMethod = 'forms' | 'basic' | 'external';
export type AuthenticationRequired = 'enabled' | 'disabledForLocalAddresses' | 'disabledForLocalhost';
// how strict the certificates of xdcc.eu, IRC on TLS, the IP lookup and the webhooks are checked
export type CertificateValidation = 'enabled' | 'disabledForLocalAddresses' | 'disabled';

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
  // Host: saved at once, in effect after a restart
  bindAddress: string;
  urlBase: string;
  instanceName: string;
  // in effect at once: empty, or XG's external URL, which Connect links to
  applicationUrl: string;
  // Backups: relative to XG's data folder or absolute; days
  backupFolder: string;
  backupInterval: number;
  backupRetention: number;
  // days the history keeps a download, 0 for ever
  historyMaxAge: number;
  // Security: in effect at once
  authenticationMethod: AuthenticationMethod;
  // the username of the login, changed with the current password only (PUT /password)
  username: string;
  authenticationRequired: AuthenticationRequired;
  // the reverse proxies whose X-Forwarded-For XG believes
  trustedNetworks: string[];
  // the hosts XG answers under, in effect at once; empty or *: any host
  allowedHosts: string[];
  // for the next TLS connection
  certificateValidation: CertificateValidation;
  // Logging, in effect at once: the level of the log files, and the MB a file grows to before it rolls
  logLevel: 'info' | 'debug' | 'trace';
  logSizeLimit: number;
  // UI, the same in every browser: Sonarr's moment formats, its themes and header colours
  shortDateFormat: string;
  longDateFormat: string;
  timeFormat: string;
  // an IANA zone of Sonarr's list (Utilities/Date/timeZones.json), '' for the browser's
  timeZone: string;
  showRelativeDates: boolean;
  theme: 'auto' | 'light' | 'dark';
  headerColor: 'fullColor' | 'gradient';
  enableColorImpairedMode: boolean;
  // Downloads, in effect at once: a folder below readyPath per category, and one for every other category
  categoryFolders: CategoryFolder[];
  allCategoryFolders: boolean;
  // Sonarr's Minimum Free Space, in MB, at least 100: below it the downloads pause
  minimumFreeSpace: number;
  // passive DCC: ports XG listens on, the file with them, the public IPv4 address and the service to look it up
  passiveDccPorts: string;
  passiveDccPortsFile: string;
  passiveDccAddress: string;
  passiveDccAddressUrl: string;
  // read only: what the last lookup found
  passiveDccDetectedAddress?: string | null;
  // the fields set by XG__AUTH__*, XG__SERVER__*, XG__LOG__LEVEL, XG_CATEGORY_FOLDERS or XG_PASSIVE_DCC_* in the environment: read-only here
  fromEnvironment?: string[];
  // this browser as XG sees it, and the trusted proxy that named it
  clientAddress?: string | null;
  proxyAddress?: string | null;
}

// A row of Settings › Downloads › Category Folders: folder relative to the Download Folder
export interface CategoryFolder {
  category: string;
  folder: string;
}

// A PUT /config: a field left out keeps its value, and so does an empty password
export type ConfigUpdate = Partial<
  Omit<
    XgConfig,
    'fileHandlers' | 'ircPasswordSet' | 'clientAddress' | 'proxyAddress' | 'fromEnvironment' | 'passiveDccDetectedAddress' | 'username'
  >
> & {
  ircPassword?: string;
  // a security change that could lock this browser out, or lets more in, is saved with it only
  confirm?: boolean;
};

// The 400 of PUT /config for such a change: what it would do
export interface ConfirmationRequired {
  message: string;
  confirmationRequired: true;
  changes: string[];
}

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

// A network definition loaded at start (docs/networks.md)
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
  // the oldest sample kept, in any range; null before the first
  firstSample: string | null;
  samples: StatsSample[];
}

// A field of a connection of Settings › Connect, as Sonarr's provider fields
export interface ConnectField {
  name: string;
  label: string;
  helpText?: string | null;
  type: 'url' | 'textbox' | 'password' | 'select';
  privacy: 'normal' | 'userName' | 'password' | 'apiKey';
  required: boolean;
  // a password, a Discord webhook's token or a URL's query comes masked; sent back so, it stays
  value: string;
  selectOptions?: string[];
}

// A connection of Settings › Connect (GET /notification), or a provider's template (/notification/schema)
export interface Connection {
  id: number;
  name: string;
  implementation: string;
  implementationName: string;
  onGrab: boolean;
  onDownload: boolean;
  onFailure: boolean;
  onHealthIssue: boolean;
  onHealthRestored: boolean;
  includeHealthWarnings: boolean;
  fields: ConnectField[];
}

// A backup of System → Backup, as Sonarr's: newest first
export type BackupType = 'manual' | 'scheduled';

export interface Backup {
  id: number;
  name: string;
  // the zip, below /api/v1
  path: string;
  type: BackupType;
  size: number;
  time: string;
}

// A scheduled task of System › Tasks, as Sonarr's: interval in minutes, lastDuration in seconds;
// lastExecution and lastStartTime null before its first run since XG started
export interface Task {
  id: number;
  name: string;
  taskName: string;
  interval: number;
  lastExecution: string | null;
  lastStartTime: string | null;
  lastDuration: number | null;
  nextExecution: string | null;
  // XG's: whether POST /command may run it now, and whether a run is going
  canRunNow: boolean;
  isRunning: boolean;
}

export type CommandStatus = 'queued' | 'started' | 'completed' | 'failed';

// A run of a task in the queue, as Sonarr's commands: name is the task's taskName
export interface Command {
  id: number;
  name: string;
  commandName: string;
  message: string | null;
  body: Record<string, unknown>;
  status: CommandStatus;
  trigger: 'manual' | 'scheduled';
  queued: string;
  started: string | null;
  ended: string | null;
  // seconds
  duration: number | null;
}
