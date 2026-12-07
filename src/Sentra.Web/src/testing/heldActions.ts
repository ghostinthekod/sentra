import type { HeldAction } from '../approvals/heldActionList';

/** A held response action as the Analyst API lists it, with what a test cares about set. */
export const heldAction = (id: string, changes: Partial<HeldAction> = {}): HeldAction => ({
  id,
  incidentId: `incident-${id}`,
  action: 'isolate-device',
  entityKind: 'device',
  entityId: 'laptop-17',
  reason: "The tenant's guardrail policy holds isolating a device for an analyst's approval.",
  heldAt: '2026-12-06T10:00:00Z',
  approvalDeadline: '2026-12-06T10:15:00Z',
  status: 'awaiting-approval',
  decidedBy: null,
  ...changes,
});
