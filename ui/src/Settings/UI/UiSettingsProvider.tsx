// Based on Sonarr's App/ApplyTheme.tsx and Helpers/Hooks/useTheme.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: the UI settings of GET /config for every page,
// and a copy in this browser, which index.html paints the first frame with and the login
// page goes by (it can not read the config yet).
import React, { ReactNode, useEffect, useLayoutEffect, useMemo, useState, useSyncExternalStore } from 'react';
import { useConfig } from 'Api/hooks';
import { setTimeZone } from 'Utilities/Date/dateParts';
import { Theme, UiSettings, UiSettingsContext, uiSettingsOf } from './uiSettings';

// index.html reads it too
export const UI_SETTINGS_KEY = 'xdccgetarr_ui_settings';

function readSaved() {
  try {
    const saved = window.localStorage.getItem(UI_SETTINGS_KEY);

    return saved ? uiSettingsOf(JSON.parse(saved)) : uiSettingsOf(null);
  } catch {
    return uiSettingsOf(null);
  }
}

function save(settings: UiSettings) {
  try {
    window.localStorage.setItem(UI_SETTINGS_KEY, JSON.stringify(settings));
  } catch {
    // private mode, or full: the next load starts from the defaults until the config arrives
  }
}

const DARK = '(prefers-color-scheme: dark)';

const systemIsDark = () => window.matchMedia?.(DARK).matches ?? false;

function subscribeToSystem(onChange: () => void) {
  const query = window.matchMedia?.(DARK);

  query?.addEventListener('change', onChange);

  return () => query?.removeEventListener('change', onChange);
}

// light or dark: Auto follows the system, also when it changes while the page is open,
// and is right from the first render after a switch to it
function useResolvedTheme(theme: Theme) {
  const isSystemDark = useSyncExternalStore(subscribeToSystem, systemIsDark);

  if (theme === 'auto') {
    return isSystemDark ? 'dark' : 'light';
  }

  return theme;
}

interface UiSettingsProviderProps {
  // logged in: before, the config answers 401
  enabled: boolean;
  children: ReactNode;
}

function UiSettingsProvider({ enabled, children }: UiSettingsProviderProps) {
  const { data } = useConfig({ staleTime: Infinity, enabled });
  const [saved] = useState(readSaved);
  const settings = useMemo(() => (data ? uiSettingsOf(data) : saved), [data, saved]);
  const theme = useResolvedTheme(settings.theme);

  // before the pages render, which format every date in it (Sonarr's moment.tz.setDefault);
  // a new zone is a new settings value, which renders them again
  // deliberately during render, not in an effect, so that the first frame has the zone already
  setTimeZone(settings.timeZone);

  useEffect(() => {
    if (data) {
      save(settings);
    }
  }, [data, settings]);

  // at once, without a reload: the variables of the theme follow these attributes
  useLayoutEffect(() => {
    document.documentElement.dataset.theme = theme;
  }, [theme]);

  useLayoutEffect(() => {
    if (settings.enableColorImpairedMode) {
      document.documentElement.dataset.colorImpaired = '';
    } else {
      delete document.documentElement.dataset.colorImpaired;
    }
  }, [settings.enableColorImpairedMode]);

  useLayoutEffect(() => {
    if (settings.headerColor === 'gradient') {
      document.documentElement.dataset.headerColor = settings.headerColor;
    } else {
      delete document.documentElement.dataset.headerColor;
    }
  }, [settings.headerColor]);

  return <UiSettingsContext.Provider value={settings}>{children}</UiSettingsContext.Provider>;
}

export default UiSettingsProvider;
