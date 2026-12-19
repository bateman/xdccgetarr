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
  time?: string | null;
  objectName1?: string | null;
  parentName1?: string | null;
  objectName2?: string | null;
  parentName2?: string | null;
}
