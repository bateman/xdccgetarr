/* modified for XDCCGetarr on 2026-12-20: no zustand, a module store on useSyncExternalStore; the lists of XG. */
import { useEffect, useSyncExternalStore } from 'react';
import { useNavigationType } from 'react-router-dom';

interface PageStore {
  events: number;
  history: number;
  queue: number;
}

let pageStore: PageStore = {
  events: 1,
  history: 1,
  queue: 1,
};

const listeners = new Set<() => void>();

const setPage = (kind: keyof PageStore, page: number) => {
  if (pageStore[kind] !== page) {
    pageStore = { ...pageStore, [kind]: page };
    listeners.forEach((listener) => listener());
  }
};

const subscribe = (listener: () => void) => {
  listeners.add(listener);

  return () => {
    listeners.delete(listener);
  };
};

const usePage = (kind: keyof PageStore) => {
  const navigationType = useNavigationType();

  const goToPage = (page: number) => {
    setPage(kind, page);
  };

  useEffect(() => {
    if (navigationType === 'PUSH') {
      setPage(kind, 1);
    }
  }, [navigationType, kind]);

  return {
    page: useSyncExternalStore(subscribe, () => pageStore[kind]),
    goToPage,
  };
};

export default usePage;

export const resetPage = (kind: keyof PageStore) => {
  setPage(kind, 1);
};
