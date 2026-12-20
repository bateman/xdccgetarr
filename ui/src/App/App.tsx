import {
  MutationCache,
  QueryCache,
  QueryClient,
  QueryClientProvider,
} from '@tanstack/react-query';
import React from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { ApiError } from 'Api/client';
import { useAuth } from 'Api/hooks';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Page from 'Components/Page/Page';
import PlaceholderPage from 'Components/Page/PlaceholderPage';
import LoginPage from 'Login/LoginPage';
import HistoryPage from 'Activity/HistoryPage';
import QueuePage from 'Activity/QueuePage';
import ChannelsPage from 'Network/ChannelsPage';
import NetworksPage from 'Network/NetworksPage';
import SearchPage from 'Search/SearchPage';
import ApiKeysPage from 'Settings/ApiKeysPage';
import GeneralSettingsPage from 'Settings/GeneralSettingsPage';
import EventsPage from 'System/EventsPage';
import StatusPage from 'System/StatusPage';

// The UI is served under /v2/ until it replaces the old one (vite.config.ts)
export const BASENAME = import.meta.env.BASE_URL.replace(/\/$/, '');

export function createQueryClient() {
  // A 401 from any read or change means the cookie expired: back to the login
  // page (a wrong password is a 401 too, on the login page already)
  const onError = (error: Error) => {
    if (error instanceof ApiError && error.status === 401) {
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

export function AppRoutes() {
  const { data, isLoading } = useAuth();

  if (isLoading) {
    return <LoadingIndicator />;
  }

  if (!data?.loggedIn) {
    return <LoginPage />;
  }

  return (
    <Page>
      <Routes>
        <Route path="/" element={<SearchPage />} />
        <Route path="/networks" element={<NetworksPage />} />
        <Route path="/networks/:serverGuid" element={<ChannelsPage />} />
        <Route path="/activity/queue" element={<QueuePage />} />
        <Route path="/activity/history" element={<HistoryPage />} />
        <Route path="/settings" element={<Navigate to="/settings/general" replace={true} />} />
        <Route path="/settings/general" element={<GeneralSettingsPage />} />
        <Route path="/settings/apikeys" element={<ApiKeysPage />} />
        <Route path="/system/status" element={<StatusPage />} />
        <Route path="/system/events" element={<EventsPage />} />
        <Route path="*" element={<PlaceholderPage title="This page" />} />
      </Routes>
    </Page>
  );
}

function App() {
  const [queryClient] = React.useState(createQueryClient);

  return (
    <QueryClientProvider client={queryClient}>
      <BrowserRouter basename={BASENAME}>
        <AppRoutes />
      </BrowserRouter>
    </QueryClientProvider>
  );
}

export default App;
