// The states of Sonarr's AddNewSeries.tsx around its results: the results label,
// nothing found, and the failed search.
import React from 'react';
import styles from './SearchPage.module.css';

export function ResultsLabel({ count }: { count: number }) {
  return (
    <div className={styles.resultsLabel}>
      {count === 1 ? `${count} Result` : `${count} Results`}
    </div>
  );
}

export function NoResults({ term, children }: { term: string; children: React.ReactNode }) {
  return (
    <div className={styles.emptyState}>
      <div className={styles.emptyTitle}>Couldn't find any results for '{term}'</div>
      <div className={styles.emptyBody}>{children}</div>
    </div>
  );
}

export function SearchError({ error }: { error: Error | null }) {
  return (
    <div className={styles.emptyState}>
      <div className={styles.emptyTitle}>Failed to load search results, please try again.</div>
      {error ? <p className={styles.error}>{error.message}</p> : null}
    </div>
  );
}
