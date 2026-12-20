// The search of XG, after Sonarr's AddSeries/AddNewSeries/AddNewSeries.tsx: the
// packets XG knows are searched as the term is typed; the networks only when asked,
// as Sonarr's interactive search asks the indexers. The term, and the networks
// when asked, are in the URL (?term=…&mode=networks).
import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { query } from 'Api/client';
import { useAskNetworks, useIsAskingNetworks } from 'Api/hooks';
import TextInput from 'Components/Form/TextInput';
import Icon from 'Components/Icon';
import SpinnerButton from 'Components/Link/SpinnerButton';
import IconButton from 'Components/Link/IconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import useDebounce from 'Helpers/Hooks/useDebounce';
import { icons } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import KnownPackets from './KnownPackets';
import NetworkResults from './NetworkResults';
import styles from './SearchPage.module.css';

// one letter matches nearly every packet
const MIN_TERM_LENGTH = 2;

function SearchPage() {
  const askNetworks = useAskNetworks();
  // navigate, not setSearchParams: that one changes with the URL, and would run
  // the effect below again with the term from before Back
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const term = (searchParams.get('term') ?? '').trim();
  const isNetworksMode = searchParams.get('mode') === 'networks';
  const [text, setText] = useState(term);
  const searchInputRef = useRef<HTMLInputElement>(null);
  const typed = text.trim();
  // the rows stay while the networks are asked again: the button spins instead
  const isAsking = useIsAskingNetworks(typed);
  const debouncedTerm = useDebounce(typed, typed ? 300 : 0);
  // the term this page last put in the URL, or found there
  const urlTerm = useRef(term);

  // Back, Forward or the sidebar's link changed the URL: the box follows it
  useEffect(() => {
    if (term !== urlTerm.current) {
      urlTerm.current = term;
      setText(term);
    }
  }, [term]);

  // the typing paused: the known packets are searched for the new term
  useEffect(() => {
    if (debouncedTerm !== urlTerm.current) {
      urlTerm.current = debouncedTerm;
      navigate({ search: query({ term: debouncedTerm }) }, { replace: true });
    }
  }, [debouncedTerm, navigate]);

  const handleSearchInputChange = useCallback(({ value }: InputChanged<string>) => {
    setText(value);
  }, []);

  const handleClearPress = useCallback(() => {
    setText('');
    searchInputRef.current?.focus();
  }, []);

  const canSearch = typed.length >= MIN_TERM_LENGTH;

  // every press asks again: the bots may have answered more since
  const handleAskNetworksPress = useCallback(() => {
    if (!canSearch) {
      return;
    }

    askNetworks(typed);

    if (!isNetworksMode || term !== typed) {
      urlTerm.current = typed;
      // a new history entry: Back shows the known packets again
      navigate({ search: query({ term: typed, mode: 'networks' }) });
    }
  }, [askNetworks, canSearch, isNetworksMode, navigate, term, typed]);

  let results: React.ReactNode;

  if (!canSearch) {
    results = (
      <div className={styles.emptyState}>
        <div className={styles.emptyTitle}>
          It's easy to find a release, just start typing the name of the release
          you want to download.
        </div>
        <div className={styles.emptyBody}>
          The packets XG knows are searched as you type. Ask the networks to
          search their bots and xdcc.eu too, as a Prowlarr search does.
        </div>
      </div>
    );
  } else if (typed !== term) {
    // as Sonarr's: loading from the first key, not only once the typing pauses
    results = <LoadingIndicator />;
  } else if (isNetworksMode) {
    results = <NetworkResults term={term} onAskNetworksPress={handleAskNetworksPress} />;
  } else {
    results = (
      <KnownPackets key={term} term={term} onAskNetworksPress={handleAskNetworksPress} />
    );
  }

  return (
    <PageContent title="Search">
      <PageContentBody>
        <PageHeading
          scope="XDCC"
          title="Search"
          actions={
            <SpinnerButton
              isSpinning={isAsking}
              isDisabled={!canSearch}
              onPress={handleAskNetworksPress}
            >
              Ask the networks
            </SpinnerButton>
          }
        />

        <div className={styles.searchSticky} role="search">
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
        </div>

        {results}
      </PageContentBody>
    </PageContent>
  );
}

export default SearchPage;
