import type { components } from '../api/generated/analyst';

/** An incident as the Analyst API lists it. */
export type Incident = components['schemas']['IncidentResponse'];

const changedLaterThan = (listed: Incident, other: Incident) => Date.parse(listed.changedAt) > Date.parse(other.changedAt);

/**
 * The list with a changed incident in it: in the place of the row with its id, or on top when it is new.
 * Two changes to one incident can arrive in the wrong order, so a row that changed later stays.
 */
export function withChanged(list: readonly Incident[], changed: Incident): Incident[] {
  const replaced = (listed: Incident) => (listed.id === changed.id && !changedLaterThan(listed, changed) ? changed : listed);
  return list.some(listed => listed.id === changed.id) ? list.map(replaced) : [changed, ...list];
}
