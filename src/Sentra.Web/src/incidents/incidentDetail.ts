import type { AnalystApi } from '../api/clients';
import type { components } from '../api/generated/analyst';

/** An incident as a person reads it after opening it: its alerts, the latest verdict's reasons, the trail and who decided. */
export type IncidentDetail = components['schemas']['IncidentDetailResponse'];

/** What opening an incident came to. */
export type OpenedIncident =
  | { state: 'loading' }
  | { state: 'none' }
  | { state: 'unanswered' }
  | { state: 'shown'; detail: IncidentDetail };

/** Reads one incident's detail: `none` when the tenant has no such incident, `unanswered` when the API could not say. */
export async function loadDetail(api: AnalystApi, tenantId: string, incidentId: string): Promise<OpenedIncident> {
  const answer = await api
    .GET('/tenants/{tenantId}/incidents/{incidentId}', { params: { path: { tenantId, incidentId } } })
    .catch(() => undefined);
  if (answer?.data) return { state: 'shown', detail: answer.data };
  return answer?.response.status === 404 ? { state: 'none' } : { state: 'unanswered' };
}
