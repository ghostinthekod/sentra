import type { FeedStatus, OpenFeed } from './feed';
import { listLoads } from './listLoads';

/**
 * Whether the list was loaded: not yet, yes, or the last load got no answer and is tried again. An empty list means
 * "none" only once it is loaded.
 */
export type ListLoad = 'loading' | 'loaded' | 'unanswered';

/** What the screen shows of a tenant's list. */
export type LiveListView<T> = { items: T[]; status: FeedStatus; load: ListLoad };

/** A list before its feed joined and before its first load answered. */
export const notLoadedYet = <T>(): LiveListView<T> => ({ items: [], status: 'connecting', load: 'loading' });

/** How one list is kept: how to load it, and how a told change goes into it. */
export type LiveList<T> = {
  load: () => Promise<T[] | undefined>;
  openFeed: (listener: Parameters<OpenFeed<T>>[1]) => ReturnType<OpenFeed<T>>;
  withChanged: (list: readonly T[], changed: T) => T[];
};

/**
 * Keeps a tenant's list current: loads it each time the feed has joined, so also after a dropped
 * connection, and applies every change the feed tells of. Returns how to stop.
 */
export function watchLiveList<T>(
  { load, openFeed, withChanged }: LiveList<T>,
  show: (view: LiveListView<T>) => void,
  pauseBeforeLoadingAgain = 3000,
): () => void {
  let view = notLoadedYet<T>();
  let stopped = false;

  const update = (changes: Partial<LiveListView<T>>) => {
    if (stopped) return;
    view = { ...view, ...changes };
    show(view);
  };

  const loads = listLoads(
    load,
    withChanged,
    { loaded: items => update({ items, load: 'loaded' }), unanswered: () => update({ load: 'unanswered' }) },
    pauseBeforeLoadingAgain,
  );

  const feed = openFeed({
    changed: item => {
      loads.heard(item);
      update({ items: withChanged(view.items, item) });
    },
    joined: () => void loads.load(),
    status: status => update({ status }),
  });

  return () => {
    stopped = true;
    loads.stop();
    feed.stop();
  };
}
