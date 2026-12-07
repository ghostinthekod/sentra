import { useState } from 'react';
import type { Services } from '../services';
import { sendScenario, type Scenario, type SentAlert } from './scenarios';

/** How the last sending of a scenario went. */
export type Sending = { kind: 'idle' } | { kind: 'sending' } | { kind: 'sent'; alerts: SentAlert[] } | { kind: 'unreachable' };

/** Sends a scenario's alerts as the tenant's, and keeps how the sending went. */
export function useScenarioSending(tenantId: string, { ingestion, newRun }: Pick<Services, 'ingestion' | 'newRun'>) {
  const [sending, setSending] = useState<Sending>({ kind: 'idle' });

  const send = async (scenario: Scenario) => {
    setSending({ kind: 'sending' });
    try {
      setSending({ kind: 'sent', alerts: await sendScenario(ingestion, tenantId, scenario, newRun()) });
    } catch {
      setSending({ kind: 'unreachable' });
    }
  };

  return { sending, send };
}
