import { FeedStatusBadge } from '../live/FeedStatusBadge';
import { ListLoadNote, type ListLoadTexts } from '../live/ListLoadNote';
import type { LiveListView } from '../live/liveList';
import type { Decision } from './decide';
import type { HeldAction } from './heldActionList';
import { HeldActionRow } from './HeldActionRow';
import type { DecisionState } from './useDecisions';

type Props = LiveListView<HeldAction> & {
  now: Date;
  decisionOn: (actionId: string) => DecisionState;
  decide: (actionId: string, decision: Decision) => void;
};

const texts: ListLoadTexts = {
  loading: 'Loading the actions awaiting approval…',
  unanswered: 'The actions awaiting approval could not be loaded. Trying again…',
  none: 'No actions wait for a decision.',
};

/** The tenant's response actions held for an analyst's decision. */
export function ApprovalsTable({ items, status, load, now, decisionOn, decide }: Props) {
  return (
    <section aria-labelledby="approvals-heading">
      <header className="section-header">
        <h2 id="approvals-heading">Actions awaiting approval</h2>
        <FeedStatusBadge status={status} />
      </header>
      <table>
        <thead>
          <tr>
            <th>Action</th>
            <th>Kind</th>
            <th>Target</th>
            <th>Why held</th>
            <th>Time left</th>
            <th>Decision</th>
          </tr>
        </thead>
        <tbody>
          {items.map(action => (
            <HeldActionRow
              key={action.id}
              action={action}
              now={now}
              decision={decisionOn(action.id)}
              decide={decision => decide(action.id, decision)}
            />
          ))}
        </tbody>
      </table>
      <ListLoadNote load={load} isEmpty={items.length === 0} texts={texts} />
    </section>
  );
}
