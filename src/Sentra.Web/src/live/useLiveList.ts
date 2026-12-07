import { useEffect, useState } from 'react';
import { watchLiveList, type LiveList, type LiveListView } from './liveList';

/**
 * A tenant's list, kept current for as long as the component is on screen. The list to keep is memoized by the caller;
 * a component that shows another tenant's list is mounted afresh, so the view starts empty.
 */
export function useLiveList<T>(list: LiveList<T>): LiveListView<T> {
  const [view, setView] = useState<LiveListView<T>>({ items: [], status: 'connecting' });

  useEffect(() => watchLiveList(list, setView), [list]);

  return view;
}
