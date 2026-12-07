import type { FeedStatus, OpenFeed } from './feed';
import { listLoads } from './listLoads';

/** What the screen shows of a tenant's list. */
export type LiveListView<T> = { items: T[]; status: FeedStatus };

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
  let view: LiveListView<T> = { items: [], status: 'connecting' };
  let stopped = false;

  const update = (changes: Partial<LiveListView<T>>) => {
    if (stopped) return;
    view = { ...view, ...changes };
    show(view);
  };

  const loads = listLoads(load, withChanged, items => update({ items }), pauseBeforeLoadingAgain);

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
