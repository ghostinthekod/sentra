import type { AnalystApi } from '../api/clients';
import type { OpenFeed } from '../live/feed';
import type { LiveList } from '../live/liveList';
import { withChanged, type Incident } from './incidentList';

/** How a tenant's incident list is kept: loaded from the Analyst API, changed by its incidents hub. */
export const incidentListOf = (api: AnalystApi, tenantId: string, openFeed: OpenFeed<Incident>): LiveList<Incident> => ({
  load: () =>
    api.GET('/tenants/{tenantId}/incidents', { params: { path: { tenantId } } }).then(
      answer => answer.data,
      () => undefined,
    ),
  openFeed: listener => openFeed(tenantId, listener),
  withChanged,
});
