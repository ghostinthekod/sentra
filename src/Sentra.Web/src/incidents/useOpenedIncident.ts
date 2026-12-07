import { useEffect, useState } from 'react';
import type { AnalystApi } from '../api/clients';
import { loadDetail, type OpenedIncident } from './incidentDetail';
import type { Incident } from './incidentList';

/**
 * The detail of the incident the user opened. `listed` is the incident's row in the live list:
 * the feed replaces it whenever the incident changes, and the detail is then read again.
 */
export function useOpenedIncident(api: AnalystApi, tenantId: string, incidentId: string, listed: Incident | undefined): OpenedIncident {
  const [opened, setOpened] = useState<OpenedIncident>({ state: 'loading' });

  useEffect(() => {
    let current = true;
    void loadDetail(api, tenantId, incidentId).then(loaded => {
      // An answer that arrives after the user moved on, or after a newer one was asked for, is not shown.
      if (current) setOpened(loaded);
    });
    return () => {
      current = false;
    };
  }, [api, tenantId, incidentId, listed]);

  return opened;
}
