import type { AnalystApi } from '../api/clients';

export type Decision = 'approve' | 'reject';

/** What became of a decision sent: taken, refused by the API, or never answered. */
export type DecisionAnswer = 'sent' | 'refused' | 'unanswered';

// The API takes the analyst from the request body, not the token (ADR 0024), so every decision from the web app names this analyst.
export const analystName = 'analyst in the web app';

/**
 * Sends an analyst's decision on a held action. The API refuses with a client error, as when the action was decided
 * already or has expired; a server error or no answer at all says nothing about the action.
 */
export async function decide(api: AnalystApi, tenantId: string, actionId: string, decision: Decision): Promise<DecisionAnswer> {
  const params = { path: { tenantId, actionId } };
  const body = { analyst: analystName };
  const sent =
    decision === 'approve'
      ? api.POST('/tenants/{tenantId}/response-actions/{actionId}/approve', { params, body })
      : api.POST('/tenants/{tenantId}/response-actions/{actionId}/reject', { params, body });
  return sent.then(
    ({ response }) => (response.ok ? 'sent' : response.status < 500 ? 'refused' : 'unanswered'),
    () => 'unanswered',
  );
}
