import { lastAsked } from './lastAsked';

/**
 * Loads a list each time it is asked to, and hands on only the answer to the last load. A change heard while a load is
 * on its way may be newer than the list that comes back, so it is applied on top. A refused or unreachable load is
 * tried again after the pause, as the API may be right after a connection came back.
 */
export function listLoads<T>(
  listed: () => Promise<T[] | undefined>,
  withChanged: (list: readonly T[], changed: T) => T[],
  { loaded, unanswered }: { loaded: (items: T[]) => void; unanswered: () => void },
  pause: number,
) {
  const loads = lastAsked();
  let heardWhileLoading: T[] | undefined;
  let nextLoad: ReturnType<typeof setTimeout> | undefined;

  const load = async () => {
    clearTimeout(nextLoad);
    const isLatest = loads.ask();
    const heard: T[] = (heardWhileLoading = []);
    const items = await listed();
    if (!isLatest()) return;
    heardWhileLoading = undefined;
    if (!items) {
      unanswered();
      nextLoad = setTimeout(() => void load(), pause);
      return;
    }
    loaded(heard.reduce(withChanged, items));
  };

  return {
    load,
    heard: (item: T) => heardWhileLoading?.push(item),
    /** Drops the load on its way and the one waiting to be tried again. */
    stop: () => {
      loads.ask();
      clearTimeout(nextLoad);
    },
  };
}
