import { useCallback } from 'react';
import {
  MutationKey,
  useMutation,
  useIsFetching,
  useMutationState,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query';
import { api, apiBlob, apiUpload, query } from './client';
import { useUiSettings } from 'Settings/UI/uiSettings';
import { rangeBounds, StatsRange } from 'System/Stats/statsData';
import {
  ApiKey,
  Backup,
  AuthState,
  Bot,
  Channel,
  Command,
  ConfigUpdate,
  Connection,
  DiskSpace,
  FileHandler,
  HealthItem,
  HistoryItem,
  LogFile,
  NetworkDefinition,
  Packet,
  Paged,
  Release,
  SavedSearch,
  Server,
  Stats,
  SystemStatus,
  Task,
  XgConfig,
  XgFile,
  XgNotification,
} from './types';

export function useAuth() {
  return useQuery({
    queryKey: ['auth'],
    queryFn: () => api<AuthState>('GET', '/auth'),
    staleTime: Infinity,
  });
}

export function useLogin() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (credentials: { username: string; password: string; rememberMe: boolean }) =>
      api<void>('POST', '/login', credentials),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['auth'] }),
  });
}

// Sonarr's "Write a reset token to the log": XG never answers the token, only whether it wrote one
export function useRequestPasswordReset() {
  return useMutation({
    mutationFn: () => api<{ tokenUnavailable: boolean }>('POST', '/reset-password/request'),
  });
}

// The token of the log, a username and a new password: every login ends, this browser signs in again
export function useResetPassword() {
  return useMutation({
    mutationFn: (reset: { token: string; username: string; password: string; passwordConfirmation: string }) =>
      api<void>('POST', '/reset-password', reset),
  });
}

export function useLogout() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: () => api<void>('POST', '/logout'),
    onSuccess: () => {
      queryClient.setQueryData(['auth'], { loggedIn: false });
      queryClient.removeQueries({
        predicate: (query) => query.queryKey[0] !== 'auth',
      });
    },
  });
}

export function useSystemStatus() {
  return useQuery({
    queryKey: ['system', 'status'],
    queryFn: () => api<SystemStatus>('GET', '/system/status'),
  });
}

// Asked by the sidebar's badge on every page: slowly, as Sonarr's comes over SignalR
export function useHealth() {
  return useQuery({
    queryKey: ['health'],
    queryFn: () => api<HealthItem[]>('GET', '/health'),
    refetchInterval: 60 * 1000,
  });
}

export function useDiskSpace() {
  return useQuery({
    queryKey: ['diskspace'],
    queryFn: () => api<DiskSpace[]>('GET', '/diskspace'),
  });
}

// The samples of a range up to now, with the bounds they were asked for; a new one
// comes every 5 minutes
export function useStats(range: StatsRange) {
  // the days of week and month start at the zone's midnight: asked again in a new one
  const { timeZone } = useUiSettings();

  return useQuery({
    queryKey: ['stats', range, timeZone],
    queryFn: async () => {
      const bounds = rangeBounds(range, Date.now());
      const search = query({ from: Math.floor(bounds.from / 1000), to: Math.floor(bounds.to / 1000) });
      const stats = await api<Stats>('GET', `/stats${search}`);

      return { bounds, stats };
    },
    // the last answer while the next loads, but not one of another zone, whose days are other hours
    placeholderData: (previous, previousQuery) => (previousQuery?.queryKey[2] === timeZone ? previous : undefined),
    // a new sample every 5 minutes; week and month (a few MB) are asked again only hourly
    refetchInterval: range === 'day' ? 5 * 60 * 1000 : 60 * 60 * 1000,
  });
}

export function useServers() {
  return useQuery({
    queryKey: ['servers'],
    queryFn: () => api<Server[]>('GET', '/servers'),
  });
}

export function useSetServerEnabled() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ guid, enabled }: { guid: string; enabled: boolean }) =>
      api<Server>('PUT', `/servers/${guid}`, { enabled }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['servers'] }),
  });
}

export function useAddServer() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ name, port }: { name: string; port?: number }) =>
      api<Server>('POST', '/servers', { name, port }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['servers'] }),
  });
}

export function useDeleteServer() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (guid: string) => api<void>('DELETE', `/servers/${guid}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['servers'] }),
  });
}

export function useChannels(serverGuid: string) {
  return useQuery({
    queryKey: ['channels', serverGuid],
    queryFn: () => api<Channel[]>('GET', `/channels${query({ server: serverGuid })}`),
  });
}

// A channel changes its server's channelCount
function useInvalidateChannels() {
  const queryClient = useQueryClient();

  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: ['channels'] }),
      queryClient.invalidateQueries({ queryKey: ['servers'] }),
    ]);
}

export function useAddChannel() {
  const invalidate = useInvalidateChannels();

  return useMutation({
    // the message only when there is one: XG keeps none by default
    mutationFn: (channel: { serverGuid: string; name: string; messageAfterConnect?: string }) =>
      api<Channel>('POST', '/channels', channel),
    onSuccess: invalidate,
  });
}

export function useUpdateChannel() {
  const invalidate = useInvalidateChannels();

  return useMutation({
    // an empty message clears it
    mutationFn: ({
      guid,
      ...change
    }: {
      guid: string;
      enabled?: boolean;
      askForVersion?: boolean;
      messageAfterConnect?: string;
    }) =>
      api<Channel>('PUT', `/channels/${guid}`, change),
    onSuccess: invalidate,
  });
}

export function useDeleteChannel() {
  const invalidate = useInvalidateChannels();

  return useMutation({
    mutationFn: (guid: string) => api<void>('DELETE', `/channels/${guid}`),
    onSuccess: invalidate,
  });
}

export function useNetworkDefinitions() {
  return useQuery({
    queryKey: ['networks'],
    queryFn: () => api<NetworkDefinition[]>('GET', '/networks'),
  });
}

export interface PacketQuery {
  term: string;
  page: number;
  pageSize: number;
  sortKey: string;
  sortDirection: 'ascending' | 'descending';
  offline: boolean;
  // bytes a packet must be larger than, as a saved search has it; 0 for any
  size?: number;
}

export function usePackets(params: PacketQuery) {
  return useQuery({
    queryKey: ['packets', params],
    queryFn: () =>
      api<Paged<Packet>>('GET', `/packets${query({ ...params, size: params.size || undefined })}`),
    enabled: params.term.trim().length > 1,
    // a page, a sort or the bots filter keep the rows until the new ones come (a
    // new term mounts the list again, with its loading indicator)
    placeholderData: (previous) => previous,
  });
}

// Asking the networks (live search, xdcc.eu) like a Prowlarr search does sends the
// term to IRC bots and to xdcc.eu: only when the user presses Search or Enter, never
// on every keystroke, nor because a link or a reload has ?mode=networks. Never retried
// either: a failed ask is asked again only by another press
const releasesQuery = (term: string) => ({
  queryKey: ['release', term],
  queryFn: () => api<Release[]>('GET', `/release${query({ term })}`),
  retry: false,
});

// What the networks answered, from the cache only: nothing until asked
export function useReleases(term: string) {
  return useQuery({ ...releasesQuery(term), enabled: false });
}

// Asks them, again on every press: the bots may have answered more since. A failed
// ask keeps the last answer: useReleases has both, and the page shows the error
// above it
export function useAskNetworks() {
  const queryClient = useQueryClient();

  return useCallback(
    (term: string) => {
      queryClient.fetchQuery({ ...releasesQuery(term), staleTime: 0 }).catch(() => undefined);
    },
    [queryClient]
  );
}

// The networks are being asked for this term (another term's ask does not block it)
export function useIsAskingNetworks(term: string) {
  return useIsFetching({ queryKey: ['release', term] }) > 0;
}

// One per row, as Sonarr's useGrabRelease: each row spins, succeeds or fails
// alone. The packet's icon turns to "downloading" and the queue gets the file
export function useDownloadPacket() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (guid: string) =>
      api<unknown>('PUT', `/packets/${guid}`, { enabled: true }),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: ['files'] }),
        queryClient.invalidateQueries({ queryKey: ['packets'] }),
      ]),
  });
}

// One per row too; a release is a packet XG knows now, enabled by the grab
export function useGrabRelease() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (guid: string) => api<unknown>('POST', '/release', { guid }),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: ['files'] }),
        queryClient.invalidateQueries({ queryKey: ['packets'] }),
      ]),
  });
}

// Downloads change every second: polled while the page is open, unless a modal
// of the page is open (as Sonarr's queue stops refreshing)
export function useFiles({ isPaused = false } = {}) {
  return useQuery({
    queryKey: ['files'],
    queryFn: () => api<XgFile[]>('GET', '/files'),
    refetchInterval: isPaused ? false : 2000,
  });
}

export const REMOVE_FILE: MutationKey = ['files', 'remove'];

export function useRemoveFile() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationKey: REMOVE_FILE,
    mutationFn: (guid: string) => api<void>('DELETE', `/files/${guid}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['files'] }),
  });
}

// The guids a mutation of this key is running for, one row each: a row spins
// alone, and two rows pressed one after the other both spin
export function usePendingGuids(mutationKey: MutationKey) {
  return useMutationState({
    filters: { mutationKey, status: 'pending' },
    select: (mutation) => mutation.state.variables as string,
  });
}

export interface HistoryQuery {
  page: number;
  pageSize: number;
  sortKey: string;
  sortDirection: 'ascending' | 'descending';
  // all, completed or failed
  filter: string;
}

// XG's own history of downloads; the filter only when it leaves some out
export function useHistory({ filter, ...params }: HistoryQuery) {
  const search = { ...params, filter: filter === 'all' ? undefined : filter };

  return useQuery({
    queryKey: ['history', search],
    queryFn: () => api<Paged<HistoryItem>>('GET', `/history${query(search)}`),
    placeholderData: (previous) => previous,
  });
}

export function useClearHistory() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: () => api<void>('DELETE', '/history'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['history'] }),
  });
}

export interface NotificationQuery {
  page: number;
  pageSize: number;
  sortDirection: 'ascending' | 'descending';
  // all, info, warning or error
  level: string;
}

// What happened on IRC and to the downloads, by time
export function useNotifications({ level, ...params }: NotificationQuery) {
  const search = { ...params, level: level === 'all' ? undefined : level };

  return useQuery({
    queryKey: ['notifications', search],
    queryFn: () => api<Paged<XgNotification>>('GET', `/notifications${query(search)}`),
    placeholderData: (previous) => previous,
  });
}

export function useClearNotifications() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: () => api<void>('DELETE', '/notifications'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['notifications'] }),
  });
}

// options: Settings › UI on every page reads it once (staleTime Infinity), kept current by
// the saves and the settings pages, and not before the login (enabled)
export function useConfig(options: { staleTime?: number; enabled?: boolean } = {}) {
  return useQuery({
    queryKey: ['config'],
    queryFn: () => api<XgConfig>('GET', '/config'),
    ...options,
  });
}

export function useSaveConfig() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (update: ConfigUpdate) => api<XgConfig>('PUT', '/config', update),
    onSuccess: (config) => queryClient.setQueryData(['config'], config),
  });
}

// The keys are secrets of the user: only the Settings page asks for them
export function useApiKeys() {
  return useQuery({
    queryKey: ['apikeys'],
    queryFn: () => api<ApiKey[]>('GET', '/apikeys'),
  });
}

// A new key starts disabled: enabled right after, when asked to
export function useAddApiKey() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async ({ name, enabled }: { name: string; enabled: boolean }) => {
      const apiKey = await api<ApiKey>('POST', '/apikeys', { name });

      // when only the enabling fails the key is there, disabled: the modal closes on it
      return enabled
        ? api<ApiKey>('PUT', `/apikeys/${encodeURIComponent(apiKey.id)}`, { enabled: true }).catch(
            () => apiKey
          )
        : apiKey;
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['apikeys'] }),
  });
}

export function useSetApiKeyEnabled() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, enabled }: { id: string; enabled: boolean }) =>
      // the id, never the key: the URL ends up in the access log of the proxy
      api<ApiKey>('PUT', `/apikeys/${encodeURIComponent(id)}`, { enabled }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['apikeys'] }),
  });
}

export function useDeleteApiKey() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: string) => api<void>('DELETE', `/apikeys/${encodeURIComponent(id)}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['apikeys'] }),
  });
}

// The saved searches, the custom filters of the Search page (Sonarr's useCustomFilters)
export function useSavedSearches() {
  return useQuery({
    queryKey: ['searches'],
    queryFn: () => api<SavedSearch[]>('GET', '/searches'),
    staleTime: 30 * 1000,
  });
}

// A new one (guid null) or a change; XG answers a search it has already with it
export function useSaveSavedSearch(guid: string | null) {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (search: { name: string; size: number }) =>
      guid === null
        ? api<SavedSearch>('POST', '/searches', search)
        : api<SavedSearch>('PUT', `/searches/${guid}`, search),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['searches'] }),
  });
}

export function useDeleteSavedSearch(guid: string) {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: () => api<void>('DELETE', `/searches/${guid}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['searches'] }),
  });
}

// The username, the web password or both, with the current password. Takes effect at
// once: XG answers with the cookie of the new ones, so this browser stays logged in;
// every other one has to log in again
export function useChangePassword() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (change: { currentPassword: string; newPassword?: string; username?: string }) =>
      api<void>('PUT', '/password', change),
    // GET /config shows the username
    onSuccess: (_data, change) =>
      change.username !== undefined ? queryClient.invalidateQueries({ queryKey: ['config'] }) : undefined,
  });
}

// Replaces every file handler: commands XG runs on the finished files
export function useSaveFileHandlers() {
  const queryClient = useQueryClient();

  return useMutation({
    // the web password again: a file handler runs a command line after every download
    mutationFn: ({ fileHandlers, password }: { fileHandlers: FileHandler[]; password: string }) =>
      api<XgConfig>('PUT', '/config/filehandlers', { fileHandlers, password }),
    onSuccess: (config) => queryClient.setQueryData(['config'], config),
  });
}

// The bots of a channel, while its modal is open: their state changes, as the queue's
export function useBots(channelGuid: string, isOpen: boolean) {
  return useQuery({
    queryKey: ['bots', channelGuid],
    queryFn: () => api<Bot[]>('GET', `/bots${query({ channel: channelGuid })}`),
    enabled: isOpen,
    refetchInterval: isOpen ? 5000 : false,
  });
}

// System › Tasks, as Sonarr's: the scheduled tasks, and the queue of their runs (its commands).
// XG pushes no command updates: the queue is asked every second while a run is going.
export const isCommandExecuting = (command?: Command) =>
  !!command && (command.status === 'queued' || command.status === 'started');

export function useTasks() {
  return useQuery({
    queryKey: ['system', 'task'],
    queryFn: () => api<Task[]>('GET', '/system/task'),
    // every second while a task runs: a run the queue does not hold ends only here
    refetchInterval: (query) => (query.state.data?.some((task) => task.isRunning) ? 1000 : 30 * 1000),
  });
}

export function useCommands() {
  return useQuery({
    queryKey: ['command'],
    queryFn: () => api<Command[]>('GET', '/command'),
    refetchInterval: (query) => (query.state.data?.some(isCommandExecuting) ? 1000 : 10 * 1000),
  });
}

// The run of a task the row shows, as Sonarr's useCommand: the one going, else the newest
export function useCommand(taskName: string) {
  const { data } = useCommands();
  const commands = (data ?? []).filter((command) => command.name === taskName);

  return commands.find(isCommandExecuting) ?? commands.sort((a, b) => b.id - a.id)[0];
}

export function useExecuteCommand() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (name: string) => api<Command>('POST', '/command', { name }),
    onSuccess: (command) => {
      queryClient.setQueryData<Command[]>(['command'], (commands = []) => [
        command,
        ...commands.filter((other) => other.id !== command.id),
      ]);
    },
  });
}

// System → Backup
export function useBackups() {
  return useQuery({
    queryKey: ['system', 'backup'],
    queryFn: () => api<Backup[]>('GET', '/system/backup'),
  });
}

export function useBackupNow() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: () => api<Backup>('POST', '/system/backup'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['system', 'backup'] }),
  });
}

export function useDeleteBackup() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: number) => api<void>('DELETE', `/system/backup/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['system', 'backup'] }),
  });
}

interface RestoreAnswer {
  restartRequired: boolean;
}

// a backup of the list by its id, or an uploaded zip, with the web password (a restore
// replaces the file handlers too); XG restarts after it
export function useRestoreBackup() {
  return useMutation({
    mutationFn: ({ password, ...what }: ({ id: number } | { file: Blob }) & { password: string }) =>
      'id' in what
        ? api<RestoreAnswer>('POST', `/system/backup/restore/${what.id}`, { password })
        : apiUpload<RestoreAnswer>('/system/backup/restore/upload', what.file, password),
  });
}

// a backup's zip, with the web password (it holds the API keys and the passwords)
export function useDownloadBackup() {
  return useMutation({
    mutationFn: ({ path, password }: { path: string; password: string }) => apiBlob(path, password),
  });
}

// System → Log Files: the files of XG's logs folder, and Clear
export function useLogFiles() {
  return useQuery({
    queryKey: ['log', 'files'],
    queryFn: () => api<LogFile[]>('GET', '/log/file'),
  });
}

export function useClearLogFiles() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: () => api<void>('DELETE', '/log/file'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['log', 'files'] }),
  });
}

// Settings › Connect: the connections, the providers' templates, save, delete, test
export function useConnections() {
  return useQuery({
    queryKey: ['connections'],
    queryFn: () => api<Connection[]>('GET', '/notification'),
  });
}

export function useConnectionSchema() {
  return useQuery({
    queryKey: ['connections', 'schema'],
    queryFn: () => api<Connection[]>('GET', '/notification/schema'),
    staleTime: Infinity,
  });
}

// without an id a new one; the web password every time, as for the file handlers
export function useSaveConnection() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ connection, password }: { connection: Connection; password: string }) =>
      connection.id
        ? api<Connection>('PUT', `/notification/${connection.id}`, { ...connection, password })
        : api<Connection>('POST', '/notification', { ...connection, password }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['connections'] }),
  });
}

export function useDeleteConnection() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, password }: { id: number; password: string }) => api<void>('DELETE', `/notification/${id}`, { password }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['connections'] }),
  });
}

export function useTestConnection() {
  return useMutation({
    // a saved one (an id) uses its saved secrets: the web password too
    mutationFn: ({ connection, password }: { connection: Connection; password?: string }) =>
      api<Record<string, never>>('POST', '/notification/test', password ? { ...connection, password } : connection),
  });
}
