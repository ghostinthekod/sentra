import type { Incident } from './incidentList';
import { stateCounts, type IncidentState } from './stateCounts';

const stateName: Record<IncidentState, string> = {
  open: 'Open',
  'auto-resolved': 'Auto-resolved',
  escalated: 'Escalated',
  closed: 'Closed',
};

/**
 * One card per state, with how many of the tenant's incidents are in it. Not a live region, like the list beneath it:
 * every incident the feed tells of would be read out twice, and the list is where a change is looked for.
 */
export function IncidentCounts({ incidents }: { incidents: readonly Incident[] }) {
  return (
    <ul aria-label="Incidents by state" className="state-counts">
      {stateCounts(incidents).map(({ state, count }) => (
        <li key={state} className={`state-count state-count-${state}`}>
          <span>{stateName[state]}</span> <b>{count}</b>
        </li>
      ))}
    </ul>
  );
}
