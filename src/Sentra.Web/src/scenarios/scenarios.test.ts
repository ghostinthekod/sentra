import { ingestionApi } from '../api/clients';
import { fakeApi } from '../testing/fakeApi';
import { scenarios, sendScenario } from './scenarios';

const phishing = scenarios.find(scenario => scenario.name === 'phishing')!;
const run = { id: 'r1', at: new Date('2026-12-06T10:00:00Z') };

describe('sending a scenario', () => {
  it('posts each alert to the tenant on the Ingestion API, in order', async () => {
    const api = fakeApi(() => ({ status: 202, body: { status: 'accepted' } }));

    await sendScenario(ingestionApi(api.fetch), 'contoso', phishing, run);

    expect(api.calls.map(call => `${call.method} ${call.path}`)).toEqual(Array(3).fill('POST /api/ingestion/tenants/contoso/alerts'));
    expect(api.calls[0]!.body).toEqual({
      sourceAlertId: 'phishing-1-r1',
      entity: { kind: 'user', id: 'alice@contoso.example' },
      title: 'Phishing mail delivered and opened',
      severity: 'medium',
      occurredAt: '2026-12-06T09:48:00.000Z',
    });
  });

  it('adds the run to every source alert id, so a second run sends new alerts', async () => {
    const api = fakeApi(() => ({ status: 202, body: { status: 'accepted' } }));

    await sendScenario(ingestionApi(api.fetch), 'contoso', phishing, { ...run, id: 'r2' });

    expect(api.calls.map(call => call.body)).toMatchObject([
      { sourceAlertId: 'phishing-1-r2' },
      { sourceAlertId: 'phishing-2-r2' },
      { sourceAlertId: 'phishing-3-r2' },
    ]);
  });

  it('tells what the Ingestion API answered for each alert', async () => {
    const answers = [{ status: 202, body: { status: 'accepted' } }, { status: 200, body: { status: 'alreadyReceived' } }, { status: 400, body: {} }];
    const api = fakeApi(() => answers.shift()!);

    const sent = await sendScenario(ingestionApi(api.fetch), 'contoso', phishing, run);

    expect(sent).toEqual([
      { sourceAlertId: 'phishing-1-r1', outcome: 'accepted' },
      { sourceAlertId: 'phishing-2-r1', outcome: 'alreadyReceived' },
      { sourceAlertId: 'phishing-3-r1', outcome: 'refused (400)' },
    ]);
  });
});
