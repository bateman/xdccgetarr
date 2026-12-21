// Based on Sonarr's App/ApplyTheme.tsx and Helpers/Hooks/useTheme.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: the UI settings of GET /config for every page,
// and a copy in this browser, which index.html paints the first frame with and the login
// page goes by (it can not read the config yet).
import React, { ReactNode, useEffect, useLayoutEffect, useMemo, useState } from 'react';
import { useUiConfig } from 'Api/hooks';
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

const systemIsDark = () => window.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false;

// light or dark: Auto follows the system, also when it changes while the page is open
function useResolvedTheme(theme: Theme) {
  const [isSystemDark, setIsSystemDark] = useState(systemIsDark);

  useEffect(() => {
    if (theme !== 'auto') {
      return;
    }

    const query = window.matchMedia?.('(prefers-color-scheme: dark)');
    const apply = () => setIsSystemDark(systemIsDark());

    apply();
    query?.addEventListener('change', apply);

    return () => {
      query?.removeEventListener('change', apply);
    };
  }, [theme]);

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
  const { data } = useUiConfig(enabled);
  const [saved] = useState(readSaved);
  const settings = useMemo(() => (data ? uiSettingsOf(data) : saved), [data, saved]);
  const theme = useResolvedTheme(settings.theme);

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
