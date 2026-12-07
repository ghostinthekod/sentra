import { useMemo } from 'react';
import { useLiveList } from '../live/useLiveList';
import type { Services } from '../services';
import { heldActionListOf } from './liveHeldActionList';

/** The tenant's held response actions, kept current for as long as the component is on screen. */
export function useApprovals(tenantId: string, { analyst, openApprovalFeed }: Pick<Services, 'analyst' | 'openApprovalFeed'>) {
  return useLiveList(useMemo(() => heldActionListOf(analyst, tenantId, openApprovalFeed), [analyst, tenantId, openApprovalFeed]));
}
