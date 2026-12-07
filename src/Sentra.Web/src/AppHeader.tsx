import { approvalsAddress, incidentsAddress, type Screen } from './navigation/screens';
import { isTenant, tenants, type Tenant } from './tenants';

type Props = { tenantId: Tenant; screen: Screen; choose: (tenant: Tenant) => void };

/** The app's name, the screens there are, and the tenant being looked at: the sidebar. */
export function AppHeader({ tenantId, screen, choose }: Props) {
  const onApprovals = screen.kind === 'approvals';
  return (
    <header className="app-header">
      <h1 className="brand">
        <span className="logo" aria-hidden="true" />
        Sentra
      </h1>
      <nav aria-label="Screens" className="screens">
        <a href={incidentsAddress} aria-current={onApprovals ? undefined : 'page'}>
          Incidents
        </a>
        <a href={approvalsAddress} aria-current={onApprovals ? 'page' : undefined}>
          Approvals
        </a>
      </nav>
      <label className="tenant">
        Tenant
        <select
          value={tenantId}
          onChange={event => {
            if (isTenant(event.target.value)) choose(event.target.value);
          }}
        >
          {tenants.map(tenant => (
            <option key={tenant}>{tenant}</option>
          ))}
        </select>
      </label>
    </header>
  );
}
