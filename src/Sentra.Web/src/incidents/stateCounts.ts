import type { Incident } from './incidentList';

/** The states an incident in the list can be in, in the order an incident goes through them. */
export const incidentStates = ['open', 'auto-resolved', 'escalated', 'closed'] as const;

export type IncidentState = (typeof incidentStates)[number];

export type StateCount = { state: IncidentState; count: number };

/** How many of the listed incidents are in each state. */
export const stateCounts = (incidents: readonly Incident[]): StateCount[] =>
  incidentStates.map(state => ({ state, count: incidents.filter(incident => incident.state === state).length }));
