import type { FeedStatus } from './feed';

const statusText: Record<FeedStatus, string> = {
  connecting: 'Connecting…',
  live: 'Live',
  reconnecting: 'Reconnecting…',
};

/** Whether what a screen shows is live, or waiting for its feed. */
export function FeedStatusBadge({ status }: { status: FeedStatus }) {
  return (
    <span role="status" className={`feed feed-${status}`}>
      {statusText[status]}
    </span>
  );
}
