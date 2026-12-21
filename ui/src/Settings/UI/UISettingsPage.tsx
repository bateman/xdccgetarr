// Based on Sonarr's Settings/UI/UISettings.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-21: XG's fields of Sonarr's page, Dates and Style,
// saved with PUT /config; no Calendar (XG has none) or Language (XG's interface is
// English only). Native selects: the date formats show their sample day without the
// format as a hint.
import React, { useCallback, useState } from 'react';
import { useConfig, useSaveConfig } from 'Api/hooks';
import { ConfigUpdate } from 'Api/types';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import SelectInput, { SelectInputOption } from 'Components/Form/SelectInput';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import SettingsPage from '../SettingsPage';
import settingsStyles from '../Settings.module.css';
import {
  headerColorOptions,
  longDateFormatOptions,
  shortDateFormatOptions,
  themeOptions,
  timeFormatOptions,
  timeZoneOptions,
  UI_SETTINGS_FIELDS,
  UiSettings,
  uiSettingsOf,
} from './uiSettings';

type SelectField = 'shortDateFormat' | 'longDateFormat' | 'timeFormat' | 'timeZone' | 'theme' | 'headerColor';
type CheckField = 'showRelativeDates' | 'enableColorImpairedMode';

function UISettingsPage() {
  const { data: config, isFetching, isFetched, error } = useConfig();
  const save = useSaveConfig();
  // what was chosen, over the settings as XG has them (Sonarr's pending changes)
  const [edits, setEdits] = useState<Partial<UiSettings>>({});

  const settings = config ? { ...uiSettingsOf(config), ...edits } : null;
  const update: ConfigUpdate = {};

  if (config && settings) {
    const saved = uiSettingsOf(config);

    UI_SETTINGS_FIELDS.forEach((name) => {
      if (settings[name] !== saved[name]) {
        (update as Record<string, unknown>)[name] = settings[name];
      }
    });
  }

  const hasPendingChanges = Object.keys(update).length > 0;
  const { mutate, reset, isError, isPending } = save;

  const handleInputChange = useCallback(
    ({ name, value }: { name: string; value: string | boolean }) => {
      if (isError) {
        reset();
      }
      setEdits((current) => ({ ...current, [name]: value }));
    },
    [isError, reset]
  );

  const handleSavePress = useCallback(() => {
    // Ctrl/Cmd+S too: one save at a time
    if (!isPending && Object.keys(update).length > 0) {
      mutate(update, { onSuccess: () => setEdits({}) });
    }
  }, [isPending, update, mutate]);

  const select = (name: SelectField, values: SelectInputOption[]) => (
    <SelectInput id={name} name={name} value={settings?.[name] ?? ''} values={values} onChange={handleInputChange} />
  );

  const check = (name: CheckField) => (
    <CheckInput id={name} name={name} value={settings?.[name] ?? false} onChange={handleInputChange} />
  );

  return (
    <SettingsPage
      title={translate('UiSettings')}
      hasPendingChanges={hasPendingChanges}
      isSaving={isPending}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading scope={translate('Settings')} title={translate('Ui')} />

          {isFetching && !isFetched ? <LoadingIndicator /> : null}

          {!isFetching && error ? <Alert kind={kinds.DANGER}>{translate('UiSettingsLoadError')}</Alert> : null}

          {save.error ? <Alert kind={kinds.DANGER}>Unable to save UI settings: {save.error.message}</Alert> : null}

          {settings && !error ? (
            <div id="uiSettings">
              <FieldSet legend={translate('Dates')} caption={translate('DatesCaption')}>
                <FormRow>
                  <FormLabel name="shortDateFormat">{translate('ShortDateFormat')}</FormLabel>
                  {select('shortDateFormat', shortDateFormatOptions)}
                </FormRow>

                <FormRow>
                  <FormLabel name="longDateFormat">{translate('LongDateFormat')}</FormLabel>
                  {select('longDateFormat', longDateFormatOptions)}
                </FormRow>

                <FormRow>
                  <FormLabel name="timeFormat">{translate('TimeFormat')}</FormLabel>
                  {select('timeFormat', timeFormatOptions)}
                </FormRow>

                <FormRow>
                  <FormLabel name="timeZone">{translate('TimeZone')}</FormLabel>
                  {select('timeZone', timeZoneOptions)}
                </FormRow>

                <FormRow>
                  <FormLabel name="showRelativeDates">{translate('ShowRelativeDates')}</FormLabel>
                  <FormInputHelpText text={translate('ShowRelativeDatesHelpText')} />
                  {check('showRelativeDates')}
                </FormRow>
              </FieldSet>

              <FieldSet legend={translate('Style')} caption={translate('StyleCaption')}>
                <FormRow>
                  <FormLabel name="theme">{translate('Theme')}</FormLabel>
                  <FormInputHelpText text={translate('ThemeHelpText')} />
                  {select('theme', themeOptions)}
                </FormRow>

                <FormRow>
                  <FormLabel name="headerColor">{translate('HeaderColor')}</FormLabel>
                  <FormInputHelpText text={translate('HeaderColorHelpText')} />
                  {select('headerColor', headerColorOptions)}
                </FormRow>

                <FormRow>
                  <FormLabel name="enableColorImpairedMode">{translate('EnableColorImpairedMode')}</FormLabel>
                  <FormInputHelpText text={translate('EnableColorImpairedModeHelpText')} />
                  {check('enableColorImpairedMode')}
                </FormRow>
              </FieldSet>
            </div>
          ) : null}
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default UISettingsPage;
