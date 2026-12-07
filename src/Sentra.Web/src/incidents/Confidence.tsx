import type { Incident } from './incidentList';
import { percentText } from './verdictText';

type Props = Pick<Incident, 'verdict' | 'confidence'>;

/** The verdict's confidence as a bar, for the eye only: the text beside it says the same. */
export function ConfidenceBar({ verdict, confidence }: Props) {
  if (!verdict || confidence === null) return null;
  return (
    <span aria-hidden="true" className={`confidence-bar verdict-${verdict}`}>
      <i style={{ width: percentText(confidence) }} />
    </span>
  );
}

/** The verdict's confidence as a ring, for the eye only: the text beside it says the same. */
export function ConfidenceRing({ verdict, confidence }: Props) {
  if (!verdict || confidence === null) return null;
  return (
    <span
      aria-hidden="true"
      className={`confidence-ring verdict-${verdict}`}
      style={{ background: `conic-gradient(currentColor ${percentText(confidence)}, var(--line) 0)` }}
    >
      <b>{percentText(confidence)}</b>
    </span>
  );
}
