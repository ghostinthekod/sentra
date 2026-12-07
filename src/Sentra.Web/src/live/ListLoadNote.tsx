import type { ListLoad } from './liveList';

/** What a list says when it is loading, when it could not be loaded, and when it has nothing. */
export type ListLoadTexts = { loading: string; unanswered: string; none: string };

type Props = { load: ListLoad; isEmpty: boolean; texts: ListLoadTexts };

/**
 * What a list says under its rows: that it is loading, that it could not be loaded, or that it has nothing. "Nothing"
 * only once the API answered, so a list that has not loaded never passes for an empty one.
 */
export function ListLoadNote({ load, isEmpty, texts }: Props) {
  if (load === 'loading') {
    return (
      <p role="status" className="empty">
        {texts.loading}
      </p>
    );
  }

  if (load === 'unanswered') {
    return (
      <p role="alert" className="empty">
        {texts.unanswered}
      </p>
    );
  }

  return isEmpty ? <p className="empty">{texts.none}</p> : null;
}
