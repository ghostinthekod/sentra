import type { Services } from '../services';
import { ApprovalsTable } from './ApprovalsTable';
import { decide } from './decide';
import { useApprovals } from './useApprovals';
import { useDecisions } from './useDecisions';
import { useNow } from './useNow';

/** The approvals screen: what waits for an analyst's decision, live, with a countdown. */
export function Approvals({ tenantId, services }: { tenantId: string; services: Services }) {
  const view = useApprovals(tenantId, services);
  const now = useNow(services);
  const decisions = useDecisions((actionId, decision) => decide(services.analyst, tenantId, actionId, decision));
  return (
    <ApprovalsTable
      {...view}
      now={now}
      decisionOn={decisions.stateOf}
      decide={(actionId, decision) => void decisions.decideOn(actionId, decision)}
    />
  );
}
