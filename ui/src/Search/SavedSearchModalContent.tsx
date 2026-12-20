// A saved search in Sonarr's custom filter builder (Components/Filter/Builder/
// FilterBuilderModalContent.tsx): the term is its label, the size its only filter.
// A new one starts from the search on the page.
import React, { useState } from 'react';
import { useSaveSavedSearch } from 'Api/hooks';
import Alert from 'Components/Alert';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import TextInput from 'Components/Form/TextInput';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { CustomFilter } from 'Filters/Filter';
import { kinds } from 'Helpers/Props';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import styles from './SavedSearchModalContent.module.css';

const UNITS: Record<string, number> = { '': 0, b: 0, k: 1, m: 2, g: 3, t: 4 };

// "700 MB", "1.5gb", "734003200": bytes, with binary units as Sonarr's filter builder
// and the old interface; empty is any size; null when it is no size
export function parseSize(text: string) {
  const match = text.trim().replace(',', '.').match(/^(\d+(?:\.\d+)?)\s*(?:([bkmgt])(?:i?b)?)?$/i);

  if (!text.trim()) {
    return 0;
  }

  if (!match) {
    return null;
  }

  const bytes = Math.round(Number(match[1]) * Math.pow(1024, UNITS[(match[2] ?? '').toLowerCase()]));

  return Number.isSafeInteger(bytes) ? bytes : null;
}

interface SavedSearchModalContentProps {
  // the one to edit; none: a new one, from the page's search
  customFilter?: CustomFilter;
  term: string;
  size: number;
  onSaved: (term: string, size: number) => void;
  onCancelPress: () => void;
  onModalClose: () => void;
}

function SavedSearchModalContent({
  customFilter,
  term,
  size,
  onSaved,
  onCancelPress,
  onModalClose,
}: SavedSearchModalContentProps) {
  const save = useSaveSavedSearch(customFilter?.id ?? null);
  const initialSize = customFilter?.size ?? size;
  const initialSizeText = initialSize ? formatBytes(initialSize) : '';
  const [label, setLabel] = useState(customFilter?.term ?? term);
  const [sizeText, setSizeText] = useState(initialSizeText);
  const [isLabelMissing, setIsLabelMissing] = useState(false);

  // unchanged, it keeps its bytes: the text is rounded
  const newSize = sizeText === initialSizeText ? initialSize : parseSize(sizeText);

  const handleSavePress = () => {
    if (!label.trim()) {
      setIsLabelMissing(true);

      return;
    }

    if (newSize === null) {
      return;
    }

    save.mutate(
      { name: label.trim(), size: newSize },
      {
        onSuccess: (search) => {
          onSaved(search.name, search.size);
          onModalClose();
        },
      }
    );
  };

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{translate('CustomFilter')}</ModalHeader>

      <ModalBody>
        {save.error ? (
          <Alert className={styles.error} kind={kinds.DANGER}>
            {save.error.message}
          </Alert>
        ) : null}

        <div className={styles.labelContainer}>
          <label className={styles.label} htmlFor="savedSearchTerm">
            Term
          </label>

          <div className={styles.labelInputContainer}>
            <TextInput
              id="savedSearchTerm"
              name="savedSearchTerm"
              value={label}
              hasError={isLabelMissing}
              autoFocus={true}
              onChange={({ value }) => {
                setLabel(value);
                setIsLabelMissing(false);
              }}
            />
            <FormInputHelpText text={isLabelMissing ? 'Term is required' : undefined} isError={true} />
          </div>
        </div>

        <div className={styles.labelContainer}>
          <label className={styles.label} htmlFor="savedSearchSize">
            Larger Than
          </label>

          <div className={styles.labelInputContainer}>
            <TextInput
              id="savedSearchSize"
              name="savedSearchSize"
              value={sizeText}
              placeholder="Any size"
              hasError={newSize === null}
              onChange={({ value }) => setSizeText(value)}
            />
            <FormInputHelpText
              text={newSize === null ? 'A size, e.g. 700 MB or 1.5 GB' : 'e.g. 700 MB or 1.5 GB; empty for any size'}
              isError={newSize === null}
            />
          </div>
        </div>
      </ModalBody>

      <ModalFooter>
        <Button onPress={onCancelPress}>{translate('Cancel')}</Button>

        <SpinnerButton isSpinning={save.isPending} isDisabled={newSize === null} onPress={handleSavePress}>
          {translate('Save')}
        </SpinnerButton>
      </ModalFooter>
    </ModalContent>
  );
}

export default SavedSearchModalContent;
