// The search of XG, after Sonarr's AddSeries/AddNewSeries/AddNewSeries.tsx: the
// packets XG knows are searched as the term is typed; the networks only with the
// Search button or Enter, as Sonarr's interactive search asks the indexers. The
// term, and the networks when asked, are in the URL (?term=…&mode=networks); a
// saved search adds its size (&size=, bytes), until the term is typed again.
import React, { FormEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { query } from 'Api/client';
import { useAskNetworks, useIsAskingNetworks, useSavedSearches } from 'Api/hooks';
import TextInput from 'Components/Form/TextInput';
import Icon from 'Components/Icon';
import SpinnerButton from 'Components/Link/SpinnerButton';
import IconButton from 'Components/Link/IconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import PageMenuButton from 'Components/Menu/PageMenuButton';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { CustomFilter } from 'Filters/Filter';
import useDebounce from 'Helpers/Hooks/useDebounce';
import { align, icons } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import formatBytes from 'Utilities/Number/formatBytes';
import KnownPackets, { FILTERS } from './KnownPackets';
import NetworkResults from './NetworkResults';
import SearchFilterModal from './SearchFilterModal';
import { setSearchOptions, useSearchOptions } from './searchOptionsStore';
import styles from './SearchPage.module.css';

// one letter matches nearly every packet
const MIN_TERM_LENGTH = 2;

// a size of the URL: whole bytes, anything else is no size
function sizeOf(text: string | null) {
  return text && /^\d{1,15}$/.test(text) ? Number(text) : 0;
}

function SearchPage() {
  const askNetworks = useAskNetworks();
  // navigate, not setSearchParams: that one changes with the URL, and would run
  // the effect below again with the term from before Back
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const term = (searchParams.get('term') ?? '').trim();
  const size = sizeOf(searchParams.get('size'));
  const isNetworksMode = searchParams.get('mode') === 'networks';
  const [text, setText] = useState(term);
  const searchInputRef = useRef<HTMLInputElement>(null);
  const typed = text.trim();
  // the rows stay while the networks are asked again: the button spins instead
  const isAsking = useIsAskingNetworks(typed);
  const debouncedTerm = useDebounce(typed, typed ? 300 : 0);
  // the term this page last put in the URL, or found there
  const urlTerm = useRef(term);
  const { selectedFilterKey } = useSearchOptions();
  const { data: savedSearches } = useSavedSearches();

  // the saved searches as Sonarr's custom filters; the size tells two of a term apart
  const customFilters = useMemo<CustomFilter[]>(
    () =>
      (savedSearches ?? []).map((search) => ({
        id: search.guid,
        label: search.size > 0 ? `${search.name} (> ${formatBytes(search.size)})` : search.name,
        term: search.name,
        size: search.size,
      })),
    [savedSearches]
  );
  const selectedCustomFilter = customFilters.find((filter) => filter.term === term && filter.size === size);

  // Back, Forward or the sidebar's link changed the URL: the box follows it
  useEffect(() => {
    if (term !== urlTerm.current) {
      urlTerm.current = term;
      setText(term);
    }
  }, [term]);

  // the typing paused: the known packets are searched for the new term, of any size.
  // Also when Enter was pressed and the text put back before the pause
  useEffect(() => {
    if (debouncedTerm === typed && debouncedTerm !== urlTerm.current) {
      urlTerm.current = debouncedTerm;
      navigate({ search: query({ term: debouncedTerm }) }, { replace: true });
    }
  }, [debouncedTerm, navigate, typed]);

  const handleSearchInputChange = useCallback(({ value }: InputChanged<string>) => {
    setText(value);
  }, []);

  const handleClearPress = useCallback(() => {
    setText('');
    searchInputRef.current?.focus();
  }, []);

  // a saved search: its term in the box, and a history entry, as asking the networks
  const handleSavedSearchSelect = useCallback(
    (savedTerm: string, savedSize: number) => {
      urlTerm.current = savedTerm;
      setText(savedTerm);
      navigate({ search: query({ term: savedTerm, size: savedSize || undefined }) });
    },
    [navigate]
  );

  const handleFilterSelect = useCallback(
    (key: string | number) => {
      const saved = customFilters.find((filter) => filter.id === key);

      if (saved) {
        handleSavedSearchSelect(saved.term, saved.size);
      } else {
        setSearchOptions({ selectedFilterKey: String(key) });
      }
    },
    [customFilters, handleSavedSearchSelect]
  );

  const canSearch = typed.length >= MIN_TERM_LENGTH;

  // every press asks again: the bots may have answered more since
  const handleSearchPress = useCallback(() => {
    if (!canSearch || isAsking) {
      return;
    }

    askNetworks(typed);

    if (!isNetworksMode || term !== typed) {
      urlTerm.current = typed;
      // a new history entry: Back shows the known packets again
      navigate({ search: query({ term: typed, mode: 'networks' }) });
    }
  }, [askNetworks, canSearch, isAsking, isNetworksMode, navigate, term, typed]);

  // Enter in the box
  const handleSubmit = useCallback(
    (event: FormEvent) => {
      event.preventDefault();
      handleSearchPress();
    },
    [handleSearchPress]
  );

  let results: React.ReactNode;

  if (!canSearch) {
    results = (
      <div className={styles.emptyState}>
        <div className={styles.emptyTitle}>Known files are listed as you type.</div>
        <div className={styles.emptyBody}>Press Search to look on the networks too.</div>
      </div>
    );
  } else if (typed !== term) {
    // as Sonarr's: loading from the first key, not only once the typing pauses
    results = <LoadingIndicator />;
  } else if (isNetworksMode) {
    results = <NetworkResults term={term} />;
  } else {
    results = <KnownPackets key={`${term}\n${size}`} term={term} size={size} />;
  }

  return (
    <PageContent title="Search">
      <PageContentBody>
        <PageHeading
          scope="XDCC"
          title="Search"
          actions={
            <>
              {/* the known packets' filters and the saved searches; the networks' answer has its own */}
              {isNetworksMode ? null : (
                <FilterMenu
                  alignMenu={align.RIGHT}
                  selectedFilterKey={selectedFilterKey}
                  selectedCustomFilterKey={selectedCustomFilter?.id}
                  filters={FILTERS}
                  customFilters={customFilters}
                  buttonComponent={PageMenuButton}
                  filterModalConnectorComponent={SearchFilterModal}
                  filterModalConnectorComponentProps={{
                    term: canSearch ? typed : '',
                    size,
                    onSavedSearchSelect: handleSavedSearchSelect,
                  }}
                  onFilterSelect={handleFilterSelect}
                />
              )}

              <SpinnerButton
                isSpinning={isAsking}
                isDisabled={!canSearch}
                onPress={handleSearchPress}
              >
                Search
              </SpinnerButton>
            </>
          }
        />

        <form className={styles.searchSticky} role="search" onSubmit={handleSubmit}>
          <div className={styles.searchWrap}>
            <Icon className={styles.searchIcon} name={icons.SEARCH} size={18} />

            <TextInput
              ref={searchInputRef}
              className={styles.searchInput}
              name="packetSearch"
              value={text}
              placeholder="eg. Alice in Borderland 2x05"
              aria-label="Search term"
              autoFocus={true}
              autoComplete="off"
              onChange={handleSearchInputChange}
            />

            {text ? (
              <IconButton
                className={styles.clearLookupButton}
                name={icons.REMOVE}
                title="Clear search"
                aria-label="Clear search"
                onPress={handleClearPress}
              />
            ) : null}
          </div>
        </form>

        {results}
      </PageContentBody>
    </PageContent>
  );
}

export default SearchPage;
