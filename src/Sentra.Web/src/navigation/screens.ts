/** What the app shows, as its address after "#" says. */
export type Screen = { kind: 'incidents' } | { kind: 'incident'; incidentId: string } | { kind: 'approvals' };

export const incidentsAddress = '#/';
export const approvalsAddress = '#/approvals';

/** The address of an incident's detail inside the app. */
export const incidentAddress = (incidentId: string) => `#/incidents/${incidentId}`;

/** The screen an address names; the incident list for any address it does not know. */
export function screenOf(hash: string): Screen {
  if (hash === approvalsAddress) return { kind: 'approvals' };
  const incidentId = /^#\/incidents\/([^/]+)$/.exec(hash)?.[1];
  return incidentId ? { kind: 'incident', incidentId } : { kind: 'incidents' };
}
