/* modified for XDCCGetarr on 2026-12-20: XG's settings pages, with summaries of what they hold. */
import React from 'react';
import Icon, { IconName } from 'Components/Icon';
import Link from 'Components/Link/Link';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { icons } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import SettingsPage from './SettingsPage';
import styles from './Settings.module.css';

interface SectionEntry {
  to: string;
  iconName: IconName;
  title: string;
  summary: string;
}

function buildSections(): SectionEntry[] {
  return [
    {
      to: '/settings/downloads',
      iconName: icons.DOWNLOAD,
      title: 'Downloads',
      summary: 'Download folders, a folder per category, passive DCC',
    },
    {
      to: '/settings/connect',
      iconName: icons.CONNECT,
      title: 'Connect',
      summary: 'Discord and webhooks: what XG tells, and when',
    },
    {
      to: '/settings/general',
      iconName: icons.ADVANCED_SETTINGS,
      title: translate('General'),
      summary: 'Speed limit, IRC nick and NickServ, host, security, logging, backups',
    },
    {
      to: '/settings/ui',
      iconName: icons.VIEW,
      title: translate('Ui'),
      summary: 'Date and color impaired options',
    },
    {
      to: '/settings/apikeys',
      iconName: icons.NETWORK,
      title: 'API Keys',
      summary: 'The keys Prowlarr, Sonarr and Radarr log in to XG with',
    },
  ];
}

function Settings() {
  const sections = buildSections();

  return (
    <SettingsPage title={translate('Settings')} showSave={false}>
      <PageContentBody className={styles.body}>
        <div className={styles.section}>
          <PageHeading title={translate('Settings')} />

          <div className={styles.grid}>
            {sections.map((section) => (
              <Link key={section.to} className={styles.card} to={section.to}>
                <div className={styles.cardHead}>
                  <span className={styles.cardIcon}>
                    <Icon name={section.iconName} size={16} />
                  </span>
                  <h2 className={styles.cardTitle}>{section.title}</h2>
                </div>
                <p className={styles.cardSummary}>{section.summary}</p>
              </Link>
            ))}
          </div>
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default Settings;
