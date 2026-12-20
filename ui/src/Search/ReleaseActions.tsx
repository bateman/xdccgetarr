// Copied from Sonarr's InteractiveSearch/ReleaseActions.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-20: the grab button only (XG has no override
// of a release), and disabled for a packet XG has in its queue already.
import React from 'react';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import { icons, kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './ReleaseActions.module.css';

function getDownloadIcon(
  isGrabbing: boolean,
  isGrabbed: boolean,
  grabError?: string
) {
  if (isGrabbing) {
    return icons.SPINNER;
  } else if (isGrabbed) {
    return icons.DOWNLOADING;
  } else if (grabError) {
    return icons.DOWNLOADING;
  }

  return icons.DOWNLOAD;
}

function getDownloadKind(isGrabbed: boolean, grabError?: string) {
  if (isGrabbed) {
    return kinds.SUCCESS;
  }

  if (grabError) {
    return kinds.DANGER;
  }

  return kinds.DEFAULT;
}

function getDownloadTooltip(
  isGrabbing: boolean,
  isGrabbed: boolean,
  grabError?: string
) {
  if (isGrabbing) {
    return '';
  } else if (isGrabbed) {
    return translate('AddedToDownloadQueue');
  } else if (grabError) {
    return grabError;
  }

  return translate('AddToDownloadQueue');
}

interface ReleaseActionsProps {
  title: string;
  isGrabbing: boolean;
  isGrabbed: boolean;
  isDisabled?: boolean;
  grabError?: string;
  onGrabPress: () => void;
}

function ReleaseActions({
  title,
  isGrabbing,
  isGrabbed,
  isDisabled = false,
  grabError,
  onGrabPress,
}: ReleaseActionsProps) {
  const tooltip = getDownloadTooltip(isGrabbing, isGrabbed, grabError);

  return (
    <div className={styles.actions}>
      <SpinnerIconButton
        className={styles.actionButton}
        name={getDownloadIcon(isGrabbing, isGrabbed, grabError)}
        kind={getDownloadKind(isGrabbed, grabError)}
        title={tooltip}
        aria-label={`${tooltip || translate('AddToDownloadQueue')}: ${title}`}
        isDisabled={isDisabled}
        isSpinning={isGrabbing}
        onPress={onGrabPress}
      />
    </div>
  );
}

export default ReleaseActions;
