import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { act } from 'react';
import { analystApi, ingestionApi } from './api/clients';
import { App } from './App';
import type { FeedListener } from './live/feed';
import type { IncidentDetail } from './incidents/incidentDetail';
import type { Incident } from './incidents/incidentList';
import { fakeApi, type Call } from './testing/fakeApi';
import { detailOf, incident } from './testing/incidents';

/** The app on fake APIs and a feed the test drives by hand. */
function opened(
  listed: Record<string, Incident[] | 'fails' | 'waits'> = {},
  ingestionAnswers = () => ({ status: 202, body: { status: 'accepted' } }),
  details: Record<string, IncidentDetail | 'fails'> = {},
) {
  const [tenantOf, incidentOf] = [(call: Call) => call.path.split('/')[4]!, (call: Call) => call.path.split('/')[6]];
  const detailAnswer = (id: string) =>
    details[id] === 'fails' ? { status: 500 } : details[id] ? { body: details[id] } : { status: 404 };
  const listAnswer = (list: Incident[] | 'fails' | 'waits' = []) =>
    list === 'fails' ? { status: 500 } : list === 'waits' ? new Promise<never>(() => {}) : { body: list };
  const analyst = fakeApi(call => (incidentOf(call) ? detailAnswer(incidentOf(call)!) : listAnswer(listed[tenantOf(call)])));
  const ingestion = fakeApi(ingestionAnswers);
  const feeds: { tenantId: string; listener: FeedListener<Incident>; stopped: boolean }[] = [];
  render(
    <App
      services={{
        analyst: analystApi(analyst.fetch),
        ingestion: ingestionApi(ingestion.fetch),
        openIncidentFeed: (tenantId, listener) => {
          const feed = { tenantId, listener, stopped: false };
          feeds.push(feed);
          return { stop: () => void (feed.stopped = true) };
        },
        newRun: () => ({ id: 'r1', at: new Date('2026-12-06T10:00:00Z') }),
        openApprovalFeed: () => ({ stop: () => {} }),
        now: () => new Date('2026-12-06T10:00:00Z'),
        everySecond: () => () => {},
      }}
    />,
  );
  const tell = (told: (listener: FeedListener<Incident>) => void) => act(() => told(feeds.at(-1)!.listener));
  return { analyst, ingestion, feeds, tell, details };
}

afterEach(() => {
  window.location.hash = '';
});

const rows = () => screen.getAllByRole('row').slice(1).map(row => within(row).getAllByRole('cell').map(cell => cell.textContent));

describe('the app', () => {
  it('lists the incidents of the first tenant with entity, state, verdict and outcome', async () => {
    const { tell } = opened({
      contoso: [
        incident('a', { state: 'closed', verdict: 'suspicious', confidence: 0.62, outcome: 'false-positive' }),
        incident('b', { entityKind: 'device', entityId: 'srv-backup-01' }),
      ],
    });

    tell(feed => feed.joined());

    expect(await screen.findByText('srv-backup-01')).toBeInTheDocument();
    expect(rows().map(cells => cells.slice(0, 4))).toEqual([
      ['user alice@contoso.example', 'closed', 'suspicious (62%)', 'false-positive'],
      ['device srv-backup-01', 'open', '', ''],
    ]);
  });

  it('says the incident list is loading, not that there are no incidents, until the API answers', async () => {
    const { tell } = opened({ contoso: 'waits' });

    tell(feed => feed.joined());

    expect(await screen.findByText('Loading the incident list…')).toBeInTheDocument();
    expect(screen.queryByText('No incidents yet.')).not.toBeInTheDocument();
  });

  it('says when the incident list cannot be loaded, not that there are no incidents', async () => {
    const { tell } = opened({ contoso: 'fails' });

    tell(feed => feed.joined());

    expect(await screen.findByRole('alert')).toHaveTextContent('The incident list could not be loaded. Trying again…');
    expect(screen.queryByText('No incidents yet.')).not.toBeInTheDocument();
  });

  it('shows the incidents in place of the failure once loading again succeeds', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const listed: Record<string, Incident[] | 'fails'> = { contoso: 'fails' };
    const { tell } = opened(listed);
    tell(feed => feed.joined());
    await screen.findByRole('alert');

    listed.contoso = [incident('a')];
    await act(() => vi.advanceTimersByTimeAsync(3000));

    expect(await screen.findByText('alice@contoso.example')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    vi.useRealTimers();
  });

  it('says there are no incidents once the API answered with none', async () => {
    const { tell } = opened({ contoso: [] });

    tell(feed => feed.joined());

    expect(await screen.findByText('No incidents yet.')).toBeInTheDocument();
    expect(screen.queryByText('Loading the incident list…')).not.toBeInTheDocument();
  });

  it('counts the incidents in each state, and keeps the count as the feed tells of changes', async () => {
    const { tell } = opened({ contoso: [incident('a', { state: 'escalated' }), incident('b')] });
    tell(feed => feed.joined());
    await screen.findAllByText('alice@contoso.example');

    tell(feed => feed.changed(incident('b', { state: 'auto-resolved' })));

    const counts = within(screen.getByRole('list', { name: 'Incidents by state' })).getAllByRole('listitem');
    expect(counts.map(item => item.textContent)).toEqual(['Open 0', 'Auto-resolved 1', 'Escalated 1', 'Closed 0']);
  });

  it('shows an incident the feed tells of without loading again', async () => {
    const { analyst, tell } = opened();
    tell(feed => feed.joined());
    await screen.findByText('No incidents yet.');

    tell(feed => feed.changed(incident('a', { state: 'escalated' })));

    expect(rows().map(cells => cells[1])).toEqual(['escalated']);
    expect(analyst.calls).toHaveLength(1);
  });

  it('sends the chosen scenario for the tenant and shows what was answered per alert', async () => {
    const { ingestion } = opened();

    await userEvent.selectOptions(screen.getByLabelText('Scenario'), 'impossible-travel');
    await userEvent.click(screen.getByRole('button', { name: 'Send scenario' }));

    expect(await screen.findByText('impossible-travel-2-r1')).toBeInTheDocument();
    expect(screen.getAllByText('accepted')).toHaveLength(2);
    expect(ingestion.calls.map(call => call.path)).toEqual(Array(2).fill('/api/ingestion/tenants/contoso/alerts'));
  });

  it('says so when the Ingestion API could not be reached, and lets the user send again', async () => {
    opened({}, () => {
      throw new TypeError('Failed to fetch');
    });

    await userEvent.click(screen.getByRole('button', { name: 'Send scenario' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The Ingestion API could not be reached.');
    expect(screen.getByRole('button', { name: 'Send scenario' })).toBeEnabled();
  });

  it('describes the chosen scenario', async () => {
    opened();

    await userEvent.selectOptions(screen.getByLabelText('Scenario'), 'false-positive');

    expect(screen.getByText(/A backup agent on a server/)).toBeInTheDocument();
  });

  it('watches the other tenant when it is chosen, and shows its incidents only', async () => {
    const { feeds, tell } = opened({ contoso: [incident('a')], fabrikam: [incident('b', { entityId: 'carol@fabrikam.example' })] });
    tell(feed => feed.joined());
    await screen.findByText('alice@contoso.example');

    await userEvent.selectOptions(screen.getByLabelText('Tenant'), 'fabrikam');
    tell(feed => feed.joined());

    expect(await screen.findByText('carol@fabrikam.example')).toBeInTheDocument();
    expect(screen.queryByText('alice@contoso.example')).not.toBeInTheDocument();
    expect(feeds.map(feed => `${feed.tenantId} ${feed.stopped ? 'stopped' : 'open'}`)).toEqual(['contoso stopped', 'fabrikam open']);
  });

  it('says how the live connection is doing', () => {
    const { tell } = opened();
    // The list's loading note is a status too, so the connection's is told apart by what it says.
    const statuses = () => screen.getAllByRole('status').map(status => status.textContent);
    expect(statuses()).toContain('Connecting…');

    tell(feed => feed.status('live'));
    expect(statuses()).toContain('Live');

    tell(feed => feed.status('reconnecting'));
    expect(statuses()).toContain('Reconnecting…');
  });
});

describe('an opened incident', () => {
  const travel = incident('a', { entityId: 'bob@contoso.example', state: 'escalated', verdict: 'suspicious', confidence: 0.72 });
  const detail = detailOf(travel, {
    alerts: [
      { alertId: '1', title: 'Sign-in from Zurich, Switzerland', severity: 'low', occurredAt: '2026-12-06T08:40:00Z' },
      { alertId: '2', title: 'Sign-in from Lagos, Nigeria', severity: 'medium', occurredAt: '2026-12-06T08:52:00Z' },
    ],
    reasons: ['Never signed in from Lagos', 'Two countries in twelve minutes'],
    trail: [
      { tool: 'GetRecentSignIns', input: '{"days":30}', result: 'Zurich (41 times)' },
      { tool: 'GetPastIncidents', input: '{}', result: 'No earlier incidents' },
    ],
    decidedBy: 'agent',
  });

  async function openedOn(shown: IncidentDetail | undefined) {
    const app = opened({ contoso: [travel] }, undefined, shown ? { a: shown } : {});
    app.tell(feed => feed.joined());
    await userEvent.click(await screen.findByRole('link', { name: /bob@contoso.example/ }));
    return app;
  }

  const texts = (label: string) => within(screen.getByRole('list', { name: label })).getAllByRole('listitem').map(item => item.textContent);

  it('shows its alerts in the order the API gives them, with severity', async () => {
    await openedOn(detail);

    expect(await screen.findByText('Sign-in from Lagos, Nigeria')).toBeInTheDocument();
    expect(rows().map(cells => cells.slice(1))).toEqual([
      ['low', 'Sign-in from Zurich, Switzerland'],
      ['medium', 'Sign-in from Lagos, Nigeria'],
    ]);
  });

  it('shows the verdict with its confidence and every reason', async () => {
    await openedOn(detail);

    expect(await screen.findByText('suspicious (72%)')).toBeInTheDocument();
    expect(texts('Reasons')).toEqual(['Never signed in from Lagos', 'Two countries in twelve minutes']);
  });

  it('shows each lookup of the trail in order, with what was asked and what came back', async () => {
    await openedOn(detail);

    await screen.findByText('GetRecentSignIns');
    expect(texts('Trail')).toEqual([
      'GetRecentSignInsAsked{"days":30}Came backZurich (41 times)',
      'GetPastIncidentsAsked{}Came backNo earlier incidents',
    ]);
    expect(screen.getByText('Decided by the triage agent.')).toBeInTheDocument();
  });

  it('says so when the rules decided in the place of the agent, and that there is no trail', async () => {
    await openedOn({ ...detail, trail: [], decidedBy: 'rules' });

    expect(await screen.findByText('Decided by the rules, in the place of the triage agent.')).toBeInTheDocument();
    expect(screen.getByText('No lookups were made.')).toBeInTheDocument();
  });

  it('keeps the confidence drawn as a ring and a bar away from screen readers, which hear it in the verdict text', async () => {
    await openedOn(detail);

    const ringText = await screen.findByText('72%');
    expect(ringText.closest('[aria-hidden="true"]')).not.toBeNull();
    expect(screen.queryByText('72%', { ignore: '[aria-hidden="true"] *' })).toBeNull();
  });

  it('says nothing about who decided when that is not known', async () => {
    await openedOn({ ...detail, decidedBy: null });

    await screen.findByText('suspicious (72%)');
    expect(screen.queryByText(/Decided by/)).not.toBeInTheDocument();
  });

  it('says that it awaits triage while it has no verdict', async () => {
    await openedOn(detailOf(incident('a', { entityId: 'bob@contoso.example' })));

    expect(await screen.findByText('Not triaged yet.')).toBeInTheDocument();
  });

  it('loads again when the feed tells of it, and not when it tells of another incident', async () => {
    const app = await openedOn(detailOf(travel));
    await screen.findByText('No alerts are known.');
    const callsBefore = app.analyst.calls.length;

    app.tell(feed => feed.changed(incident('b')));
    app.details.a = detail;
    app.tell(feed => feed.changed({ ...travel, changedAt: '2026-12-06T09:30:00Z' }));

    expect(await screen.findByText('Sign-in from Lagos, Nigeria')).toBeInTheDocument();
    expect(app.analyst.calls).toHaveLength(callsBefore + 1);
  });

  it('says so when the tenant has no such incident', async () => {
    await openedOn(undefined);

    expect(await screen.findByText('This tenant has no such incident.')).toBeInTheDocument();
  });

  it('says so when the Analyst API cannot answer, rather than that there is no such incident', async () => {
    const app = opened({ contoso: [travel] }, undefined, { a: 'fails' });
    app.tell(feed => feed.joined());
    await userEvent.click(await screen.findByRole('link', { name: /bob@contoso.example/ }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The Analyst API could not answer. The incident shows again when it changes.');
    expect(screen.queryByText('This tenant has no such incident.')).not.toBeInTheDocument();
  });

  it('shows nothing of the incident it showed before while another one loads', async () => {
    await openedOn(detail);
    expect(await screen.findByText('Sign-in from Lagos, Nigeria')).toBeInTheDocument();

    // An address naming another incident, as when the user pastes one.
    act(() => {
      window.location.hash = '#/incidents/b';
      window.dispatchEvent(new HashChangeEvent('hashchange'));
    });

    expect(screen.queryByText('Sign-in from Lagos, Nigeria')).not.toBeInTheDocument();
    expect(await screen.findByText('This tenant has no such incident.')).toBeInTheDocument();
  });

  it('goes back to the list', async () => {
    await openedOn(detail);

    await userEvent.click(await screen.findByRole('link', { name: 'Back to the incidents' }));

    expect(await screen.findByRole('button', { name: 'Send scenario' })).toBeInTheDocument();
    expect(screen.queryByText('Sign-in from Lagos, Nigeria')).not.toBeInTheDocument();
  });

  it('goes back to the list when another tenant is chosen', async () => {
    await openedOn(detail);
    await screen.findByText('Sign-in from Lagos, Nigeria');

    await userEvent.selectOptions(screen.getByLabelText('Tenant'), 'fabrikam');

    expect(await screen.findByRole('button', { name: 'Send scenario' })).toBeInTheDocument();
  });
});
