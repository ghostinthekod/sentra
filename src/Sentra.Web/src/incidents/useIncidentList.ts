import { useMemo } from 'react';
import { useLiveList } from '../live/useLiveList';
import type { Services } from '../services';
import { incidentListOf } from './liveIncidentList';

/** The tenant's incident list, kept current for as long as the component is on screen. */
export function useIncidentList(tenantId: string, { analyst, openIncidentFeed }: Pick<Services, 'analyst' | 'openIncidentFeed'>) {
  return useLiveList(useMemo(() => incidentListOf(analyst, tenantId, openIncidentFeed), [analyst, tenantId, openIncidentFeed]));
}
