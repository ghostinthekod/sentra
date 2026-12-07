import { ScenarioSender } from '../scenarios/ScenarioSender';
import type { Services } from '../services';
import { IncidentCounts } from './IncidentCounts';
import { IncidentDetailView } from './IncidentDetailView';
import { IncidentTable } from './IncidentTable';
import { useIncidentList } from './useIncidentList';
import { useOpenedIncident } from './useOpenedIncident';
import type { Incident } from './incidentList';

type Props = { tenantId: string; services: Services; openedId: string | undefined };

type OpenedProps = { tenantId: string; services: Services; incidentId: string; listed: Incident | undefined };

function OpenedIncident({ services, tenantId, incidentId, listed }: OpenedProps) {
  return <IncidentDetailView opened={useOpenedIncident(services.analyst, tenantId, incidentId, listed)} />;
}

/**
 * The tenant's incidents: the live list, or one incident opened from it. The list is kept while an incident is open,
 * so the incident's detail is read again whenever the list hears that it changed.
 */
export function Incidents({ tenantId, services, openedId }: Props) {
  const view = useIncidentList(tenantId, services);

  if (openedId) {
    return (
      <OpenedIncident
        // Another incident starts from loading, not from what the last one showed.
        key={openedId}
        services={services}
        tenantId={tenantId}
        incidentId={openedId}
        listed={view.items.find(incident => incident.id === openedId)}
      />
    );
  }

  return (
    <>
      <IncidentCounts incidents={view.items} />
      <ScenarioSender tenantId={tenantId} services={services} />
      <IncidentTable {...view} />
    </>
  );
}
