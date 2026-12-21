import {
  MutationCache,
  QueryCache,
  QueryClient,
  QueryClientProvider,
} from '@tanstack/react-query';
import React from 'react';
import { createBrowserRouter, Navigate, Route, RouteObject, RouterProvider, Routes, useSearchParams } from 'react-router-dom';
import { ApiError } from 'Api/client';
import { useAuth } from 'Api/hooks';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Page from 'Components/Page/Page';
import NotFoundPage from 'Components/Page/NotFoundPage';
import LoginPage from 'Login/LoginPage';
import HistoryPage from 'Activity/HistoryPage';
import QueuePage from 'Activity/QueuePage';
import ChannelsPage from 'Network/ChannelsPage';
import NetworksPage from 'Network/NetworksPage';
import SearchPage from 'Search/SearchPage';
import ApiKeysPage from 'Settings/ApiKeysPage';
import Settings from 'Settings/Settings';
import DownloadsSettingsPage from 'Settings/Downloads/DownloadsSettingsPage';
import ConnectSettingsPage from 'Settings/ConnectSettingsPage';
import GeneralSettingsPage from 'Settings/GeneralSettingsPage';
import UISettingsPage from 'Settings/UI/UISettingsPage';
import UiSettingsProvider from 'Settings/UI/UiSettingsProvider';
import AuthenticationRequiredModal from 'FirstRun/AuthenticationRequiredModal';
import BackupsPage from 'System/Backup/BackupsPage';
import EventsPage from 'System/EventsPage';
import LogFilesPage from 'System/LogFilesPage';
import StatsPage from 'System/StatsPage';
import StatusPage from 'System/StatusPage';
import TasksPage from 'System/Tasks/TasksPage';
import { URL_BASE } from 'Utilities/instance';

// The path XG serves the UI at: its URL base, '' for /
export const BASENAME = URL_BASE;

export function createQueryClient() {
  // A 401 from any read or change means the cookie expired: back to the login
  // page (a wrong password is a 401 too, on the login page already)
  const onError = (error: Error) => {
    // but the web password asked again (file handlers): the browser is still logged in
    if (error instanceof ApiError && error.status === 401 && !error.body?.passwordRequired) {
      queryClient.setQueryData(['auth'], { loggedIn: false });
    }
  };

  const queryClient: QueryClient = new QueryClient({
    queryCache: new QueryCache({ onError }),
    // a change can fix or cause a health issue: the sidebar badge would wait its 60 s
    mutationCache: new MutationCache({
      onError,
      onSuccess: () => queryClient.invalidateQueries({ queryKey: ['health'] }),
    }),
    defaultOptions: {
      queries: {
        retry: (count, error) =>
          !(error instanceof ApiError && error.status < 500) && count < 2,
        refetchOnWindowFocus: false,
      },
    },
  });

  return queryClient;
}

function LoggedInRoutes() {
  const { data, isLoading } = useAuth();
  const [searchParams] = useSearchParams();

  if (isLoading) {
    return <LoadingIndicator />;
  }

  // Sonarr's /login?resetPassword=true: the reset panels also where no login is needed
  if (!data?.loggedIn || searchParams.get('resetPassword') === 'true') {
    return <LoginPage />;
  }

  return (
    <Page>
      <Routes>
        <Route path="/" element={<SearchPage />} />
        <Route path="/login" element={<Navigate to="/" replace={true} />} />
        <Route path="/networks" element={<NetworksPage />} />
        <Route path="/networks/:serverGuid" element={<ChannelsPage />} />
        <Route path="/activity/queue" element={<QueuePage />} />
        <Route path="/activity/history" element={<HistoryPage />} />
        <Route path="/settings" element={<Settings />} />
        <Route path="/settings/downloads" element={<DownloadsSettingsPage />} />
        <Route path="/settings/connect" element={<ConnectSettingsPage />} />
        <Route path="/settings/general" element={<GeneralSettingsPage />} />
        <Route path="/settings/ui" element={<UISettingsPage />} />
        <Route path="/settings/apikeys" element={<ApiKeysPage />} />
        <Route path="/system/status" element={<StatusPage />} />
        <Route path="/system/tasks" element={<TasksPage />} />
        <Route path="/system/events" element={<EventsPage />} />
        <Route path="/system/backup" element={<BackupsPage />} />
        <Route path="/system/logs/files" element={<LogFilesPage />} />
        <Route path="/system/stats" element={<StatsPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Routes>
      <AuthenticationRequiredModal isOpen={!!data.passwordIsDefault} />
    </Page>
  );
}

// The theme and the date formats of Settings › UI around every page, the login page too
export function AppRoutes() {
  const { data } = useAuth();

  return (
    <UiSettingsProvider enabled={!!data?.loggedIn}>
      <LoggedInRoutes />
    </UiSettingsProvider>
  );
}

// A data router, for useBlocker (the settings ask before leaving unsaved changes);
// the pages keep their <Routes> under one catch-all route
export const ROUTES: RouteObject[] = [{ path: '*', element: <AppRoutes /> }];

function App() {
  const [queryClient] = React.useState(createQueryClient);
  const [router] = React.useState(() => createBrowserRouter(ROUTES, { basename: BASENAME }));

  return (
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  );
}

export default App;
