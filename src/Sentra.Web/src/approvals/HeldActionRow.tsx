import { asMinutes, secondsLeft, type HeldAction } from './heldActionList';
import type { Decision } from './decide';
import type { DecisionState } from './useDecisions';

export type RowProps = {
  action: HeldAction;
  now: Date;
  decision: DecisionState;
  decide: (decision: Decision) => void;
};

/** What has become of the action, said as it happens: its decision, or that it expired. */
function Outcome({ action, left }: { action: HeldAction; left: number | undefined }) {
  if (action.status === 'approved' || action.status === 'rejected') {
    return <>{action.decidedBy ? `${action.status} by ${action.decidedBy}` : action.status}</>;
  }
  if (action.status === 'expired' || left === 0) return <span className="state state-expired">expired</span>;
  return null;
}

/** The time left to decide, kept out of the spoken region so it is not read out every second. */
function TimeLeft({ left }: { left: number | undefined }) {
  return <>{left === undefined ? 'no time limit known' : asMinutes(left)}</>;
}

type ButtonsProps = { what: string; awaiting: boolean; decision: DecisionState; decide: (decision: Decision) => void };

/** Approve and reject, pressable while the action awaits a decision and none is on its way or taken. */
function DecisionButtons({ what, awaiting, decision, decide }: ButtonsProps) {
  const pressable = awaiting && decision !== 'sending' && decision !== 'sent';
  return (
    <span className="decide">
      <button type="button" className="approve" aria-label={`Approve ${what}`} disabled={!pressable} onClick={() => decide('approve')}>
        Approve
      </button>
      <button type="button" className="reject" aria-label={`Reject ${what}`} disabled={!pressable} onClick={() => decide('reject')}>
        Reject
      </button>
    </span>
  );
}

const sentText: Partial<Record<DecisionState, string>> = { sending: 'Sending…', sent: 'Decision sent.' };

const failureText: Partial<Record<DecisionState, string>> = {
  refused: 'Not decided: it was decided already or has expired.',
  unanswered: 'The Analyst API could not be reached. Try again.',
};

/** How this browser's decision on the action went. */
function DecisionNote({ decision }: { decision: DecisionState }) {
  return (
    <>
      <span role="status">{sentText[decision]}</span>
      {failureText[decision] && (
        <p role="alert" className="failure">
          {failureText[decision]}
        </p>
      )}
    </>
  );
}

/** One held action: what it would do, the time left to decide, and the buttons to decide with. */
export function HeldActionRow({ action, now, decision, decide }: RowProps) {
  const left = action.approvalDeadline ? secondsLeft(action.approvalDeadline, now) : undefined;
  const held = action.status === 'awaiting-approval';
  const awaiting = held && left !== 0;

  return (
    <tr>
      <td className="action-name">{action.action}</td>
      <td>
        <span className="kind">{action.entityKind}</span>
      </td>
      <td className="target">{action.entityId}</td>
      <td className="description">{action.reason}</td>
      <td className="time-left">
        <span aria-live="polite">
          <Outcome action={action} left={left} />
        </span>
        {awaiting && <TimeLeft left={left} />}
      </td>
      <td>
        {held && (
          <DecisionButtons
            what={`${action.action} on ${action.entityId}`}
            awaiting={awaiting}
            decision={decision}
            decide={decide}
          />
        )}
        <DecisionNote decision={decision} />
      </td>
    </tr>
  );
}
