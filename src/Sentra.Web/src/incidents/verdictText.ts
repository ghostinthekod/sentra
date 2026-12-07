import type { Incident } from './incidentList';

/** A confidence as people read it: 0.72 is "72%". */
export const percentText = (confidence: number) => `${String(Math.round(confidence * 100))}%`;

/** The verdict as the list and the detail show it: "suspicious (72%)", or nothing before triage. */
export const verdictText = ({ verdict, confidence }: Pick<Incident, 'verdict' | 'confidence'>) =>
  verdict && confidence !== null ? `${verdict} (${percentText(confidence)})` : (verdict ?? '');
