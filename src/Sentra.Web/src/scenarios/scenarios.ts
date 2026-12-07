import type { IngestionApi } from '../api/clients';
import catalogue from './scenarios.json';

/** One alert of a scenario. `ageMinutes` is how long before the run the alert happened. */
export type ScenarioAlert = (typeof catalogue)[number]['alerts'][number];

/** A fixed burst of alerts about one user or device. The simulator sends the same ones; a test there keeps the two alike. */
export type Scenario = { name: string; description: string; alerts: ScenarioAlert[] };

/** One sending of a scenario: its id makes the alerts new ones, and `at` is the moment their ages count back from. */
export type Run = { id: string; at: Date };

/** What the Ingestion API answered for one alert. */
export type SentAlert = { sourceAlertId: string; outcome: string };

function atLeastOne<T>(items: readonly T[]): readonly [T, ...T[]] {
  const [first, ...rest] = items;
  if (first === undefined) throw new Error('The scenario catalogue holds no scenario.');
  return [first, ...rest];
}

/** The scenarios on offer; the panel starts at the first. */
export const scenarios: readonly [Scenario, ...Scenario[]] = atLeastOne(catalogue);

export const newRun = (): Run => ({ id: Date.now().toString(36), at: new Date() });

/** Posts the alerts of a scenario to the Ingestion API one after the other, the way an alert source would. */
export async function sendScenario(api: IngestionApi, tenantId: string, scenario: Scenario, run: Run): Promise<SentAlert[]> {
  const sent: SentAlert[] = [];
  for (const alert of scenario.alerts) {
    sent.push(await sendAlert(api, tenantId, alert, run));
  }
  return sent;
}

async function sendAlert(api: IngestionApi, tenantId: string, alert: ScenarioAlert, run: Run): Promise<SentAlert> {
  const sourceAlertId = `${alert.sourceAlertId}-${run.id}`;
  const { data, response } = await api.POST('/tenants/{tenantId}/alerts', {
    params: { path: { tenantId } },
    body: {
      sourceAlertId,
      entity: { kind: alert.entityKind, id: alert.entityId },
      title: alert.title,
      severity: alert.severity,
      occurredAt: new Date(run.at.getTime() - alert.ageMinutes * 60_000).toISOString(),
    },
  });
  return { sourceAlertId, outcome: data?.status ?? `refused (${String(response.status)})` };
}
