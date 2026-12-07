import type { AnalystApi } from '../api/clients';

export type Decision = 'approve' | 'reject';

/** What became of a decision sent: taken, refused by the API, or never answered. */
export type DecisionAnswer = 'sent' | 'refused' | 'unanswered';

/**
 * Sends an analyst's decision on a held action. The API names the analyst from the sign-in, so the request names
 * nobody. The API refuses with a client error, as when the action was decided already or has expired; a server error
 * or no answer at all says nothing about the action.
 */
export async function decide(api: AnalystApi, tenantId: string, actionId: string, decision: Decision): Promise<DecisionAnswer> {
  const params = { path: { tenantId, actionId } };
  const sent =
    decision === 'approve'
      ? api.POST('/tenants/{tenantId}/response-actions/{actionId}/approve', { params })
      : api.POST('/tenants/{tenantId}/response-actions/{actionId}/reject', { params });
  return sent.then(
    ({ response }) => (response.ok ? 'sent' : response.status < 500 ? 'refused' : 'unanswered'),
    () => 'unanswered',
  );
}
