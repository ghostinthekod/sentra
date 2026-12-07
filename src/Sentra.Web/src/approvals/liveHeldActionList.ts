import type { AnalystApi } from '../api/clients';
import type { OpenFeed } from '../live/feed';
import type { LiveList } from '../live/liveList';
import { withChangedAction, type HeldAction } from './heldActionList';

/** How a tenant's held actions are kept: loaded from the Analyst API, changed by its approvals hub. */
export const heldActionListOf = (api: AnalystApi, tenantId: string, openFeed: OpenFeed<HeldAction>): LiveList<HeldAction> => ({
  load: () =>
    api.GET('/tenants/{tenantId}/response-actions', { params: { path: { tenantId } } }).then(
      answer => answer.data,
      () => undefined,
    ),
  openFeed: listener => openFeed(tenantId, listener),
  withChanged: withChangedAction,
});
