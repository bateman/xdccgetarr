// Based on Sonarr's Settings/UI/UISettings.tsx and useUiSettings.ts (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: the fields XG has (no calendar or language),
// saved in xg.config through GET/PUT /config; the values reach the pages through a
// context (UiSettingsProvider) instead of a query per component. Sonarr's time zones are
// in timeZones.json, which XG checks a PUT against too.
import { createContext, useContext } from 'react';
import { XgConfig } from 'Api/types';
import { SelectInputOption } from 'Components/Form/SelectInput';
import { DEFAULT_DATE_FORMATS, DateFormats } from 'Utilities/Date/dateFormats';
import { formatDate } from 'Utilities/Date/dateParts';
import timeZones from 'Utilities/Date/timeZones.json';
import translate from 'Utilities/String/translate';

export type Theme = 'auto' | 'light' | 'dark';
export type HeaderColor = 'fullColor' | 'gradient';

export interface UiSettings extends DateFormats {
  // an IANA zone of timeZoneOptions, '' for the browser's
  timeZone: string;
  theme: Theme;
  headerColor: HeaderColor;
  enableColorImpairedMode: boolean;
}

export const UI_SETTINGS_FIELDS = [
  'shortDateFormat',
  'longDateFormat',
  'timeFormat',
  'timeZone',
  'showRelativeDates',
  'theme',
  'headerColor',
  'enableColorImpairedMode',
] as const;

export const DEFAULT_UI_SETTINGS: UiSettings = {
  ...DEFAULT_DATE_FORMATS,
  timeZone: '',
  theme: 'auto',
  headerColor: 'fullColor',
  enableColorImpairedMode: false,
};

// Sonarr's sample day for its format choices, the same day in every zone
const sample = Date.UTC(2014, 2, 25);

const createDateFormatOption = (format: string): SelectInputOption => ({
  key: format,
  value: formatDate(sample, format, 'UTC'),
});

export const shortDateFormatOptions: SelectInputOption[] = [
  'MMM D YYYY',
  'DD MMM YYYY',
  'MM/D/YYYY',
  'MM/DD/YYYY',
  'DD/MM/YYYY',
  'YYYY-MM-DD',
].map(createDateFormatOption);

export const longDateFormatOptions: SelectInputOption[] = ['dddd, MMMM D YYYY', 'dddd, D MMMM YYYY'].map(
  createDateFormatOption
);

export const timeFormatOptions: SelectInputOption[] = [
  { key: 'h(:mm)a', value: '5pm/5:30pm' },
  { key: 'HH:mm', value: '17:00/17:30' },
];

export const timeZoneOptions: SelectInputOption[] = [{ key: '', value: translate('SystemDefault') }, ...timeZones];

// Must stay in sync with the theme selectors in Styles/Themes/themes.css.
export const themeOptions: SelectInputOption[] = ['auto', 'light', 'dark'].map((theme) => ({
  key: theme,
  value: theme.charAt(0).toUpperCase() + theme.slice(1),
}));

export const headerColorOptions: SelectInputOption[] = [
  { key: 'fullColor', value: translate('FullColor') },
  { key: 'gradient', value: translate('Gradient') },
];

const CHOICES: Record<string, SelectInputOption[]> = {
  shortDateFormat: shortDateFormatOptions,
  longDateFormat: longDateFormatOptions,
  timeFormat: timeFormatOptions,
  timeZone: timeZoneOptions,
  theme: themeOptions,
  headerColor: headerColorOptions,
};

// The UI settings of a config (or of the copy this browser keeps), each one a choice of the page or the default
export function uiSettingsOf(config?: Partial<Record<keyof UiSettings, unknown>> | Partial<XgConfig> | null): UiSettings {
  const settings = { ...DEFAULT_UI_SETTINGS };

  if (!config) {
    return settings;
  }

  const values = config as Record<string, unknown>;
  const target = settings as unknown as Record<string, unknown>;

  UI_SETTINGS_FIELDS.forEach((name) => {
    const value = values[name];
    const choices = CHOICES[name];

    if (choices ? choices.some((option) => option.key === value) : typeof value === 'boolean') {
      target[name] = value;
    }
  });

  return settings;
}

export const UiSettingsContext = createContext<UiSettings>(DEFAULT_UI_SETTINGS);

// The UI settings as XG has them; the defaults outside UiSettingsProvider (tests)
export function useUiSettings() {
  return useContext(UiSettingsContext);
}
