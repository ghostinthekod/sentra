import type { Services } from '../services';
import { ScenarioPanel } from './ScenarioPanel';
import { useScenarioSending } from './useScenarioSending';

type Props = { tenantId: string; services: Pick<Services, 'ingestion' | 'newRun'> };

/** Sends the scenarios as test alerts of the tenant. */
export function ScenarioSender({ tenantId, services }: Props) {
  const { sending, send } = useScenarioSending(tenantId, services);
  return <ScenarioPanel sending={sending} send={scenario => void send(scenario)} />;
}
