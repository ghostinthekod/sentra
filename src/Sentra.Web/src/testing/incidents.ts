import type { IncidentDetail } from '../incidents/incidentDetail';
import type { Incident } from '../incidents/incidentList';

/** An incident as the Analyst API lists it, with what a test cares about set. */
export const incident = (id: string, changes: Partial<Incident> = {}): Incident => ({
  id,
  entityKind: 'user',
  entityId: 'alice@contoso.example',
  state: 'open',
  verdict: null,
  confidence: null,
  outcome: null,
  openedAt: '2026-12-06T09:00:00Z',
  changedAt: '2026-12-06T09:00:00Z',
  ...changes,
});

/** An incident's detail as the Analyst API gives it, with what a test cares about set. */
export const detailOf = (listed: Incident, changes: Partial<IncidentDetail> = {}): IncidentDetail => ({
  incident: listed,
  alerts: [],
  reasons: [],
  trail: [],
  decidedBy: null,
  ...changes,
});
