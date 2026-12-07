import { useState } from 'react';
import { AppHeader } from './AppHeader';
import { Approvals } from './approvals/Approvals';
import { Incidents } from './incidents/Incidents';
import { incidentsAddress } from './navigation/screens';
import { useScreen } from './navigation/useScreen';
import type { Services } from './services';
import { tenants, type Tenant } from './tenants';

export function App({ services }: { services: Services }) {
  const [tenantId, setTenantId] = useState<Tenant>(tenants[0]);
  const { screen, go } = useScreen();

  // An opened incident belongs to the tenant it was opened under, so another tenant starts at its list.
  const choose = (tenant: Tenant) => {
    if (screen.kind === 'incident') go(incidentsAddress);
    setTenantId(tenant);
  };

  return (
    <div className="shell">
      <AppHeader tenantId={tenantId} screen={screen} choose={choose} />
      {/* Each tenant's screen is mounted afresh, so nothing of the tenant before shows while the new one loads. */}
      <main key={tenantId}>
        {screen.kind === 'approvals' ? (
          <Approvals tenantId={tenantId} services={services} />
        ) : (
          <Incidents tenantId={tenantId} services={services} openedId={screen.kind === 'incident' ? screen.incidentId : undefined} />
        )}
      </main>
    </div>
  );
}
