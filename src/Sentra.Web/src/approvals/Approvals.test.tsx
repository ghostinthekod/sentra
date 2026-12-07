import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { act } from 'react';
import { analystApi, ingestionApi } from '../api/clients';
import { App } from '../App';
import type { FeedListener } from '../live/feed';
import { fakeApi, type Call } from '../testing/fakeApi';
import { heldAction } from '../testing/heldActions';
import type { HeldAction } from './heldActionList';

type Answer = { status?: number; body?: unknown };

/** The app on its approvals screen, on a fake API, a feed and a clock the test drives by hand. */
async function approvalsOf(
  held: HeldAction[] | 'fails' | 'waits',
  decide: (call: Call) => Answer | Promise<Answer> = () => ({ status: 204 }),
) {
  const clock = { now: new Date('2026-12-06T10:00:00Z'), ticks: [] as (() => void)[] };
  const heldAnswer = () => (held === 'fails' ? { status: 500 } : held === 'waits' ? new Promise<never>(() => {}) : { body: held });
  const analyst = fakeApi(call => (call.method === 'POST' ? decide(call) : call.path.endsWith('/response-actions') ? heldAnswer() : { body: [] }));
  const feeds: FeedListener<HeldAction>[] = [];
  render(
    <App
      services={{
        analyst: analystApi(analyst.fetch),
        ingestion: ingestionApi(fakeApi(() => ({ status: 202 })).fetch),
        openIncidentFeed: () => ({ stop: () => {} }),
        openApprovalFeed: (_tenantId, listener) => {
          feeds.push(listener);
          return { stop: () => {} };
        },
        newRun: () => ({ id: 'r1', at: clock.now }),
        now: () => clock.now,
        everySecond: tick => {
          clock.ticks.push(tick);
          return () => {};
        },
      }}
    />,
  );
  await userEvent.click(screen.getByRole('link', { name: 'Approvals' }));
  act(() => feeds.at(-1)!.joined());
  const tell = (changed: HeldAction) => act(() => feeds.at(-1)!.changed(changed));
  const passes = (seconds: number) =>
    act(() => {
      clock.now = new Date(clock.now.getTime() + seconds * 1000);
      clock.ticks.forEach(tick => tick());
    });
  return { analyst, tell, passes };
}

const row = async (target: string) => within(await screen.findByRole('row', { name: new RegExp(target) }));

afterEach(() => {
  window.location.hash = '';
});

describe('the approvals', () => {
  it('says the held actions are loading, not that none wait, until the API answers', async () => {
    await approvalsOf('waits');

    expect(await screen.findByText('Loading the actions awaiting approval…')).toBeInTheDocument();
    expect(screen.queryByText('No actions wait for a decision.')).not.toBeInTheDocument();
  });

  it('says when the held actions cannot be loaded, not that none wait', async () => {
    await approvalsOf('fails');

    expect(await screen.findByRole('alert')).toHaveTextContent('The actions awaiting approval could not be loaded. Trying again…');
    expect(screen.queryByText('No actions wait for a decision.')).not.toBeInTheDocument();
  });

  it('says that no action waits once the API answered with none', async () => {
    await approvalsOf([]);

    expect(await screen.findByText('No actions wait for a decision.')).toBeInTheDocument();
    expect(screen.queryByText('Loading the actions awaiting approval…')).not.toBeInTheDocument();
  });

  it('lists the held actions with the time left to decide', async () => {
    await approvalsOf([heldAction('a'), heldAction('b', { entityId: 'laptop-42', approvalDeadline: '2026-12-06T11:00:00Z' })]);

    expect((await row('laptop-17')).getByText('15:00')).toBeInTheDocument();
    expect((await row('laptop-42')).getByText('60:00')).toBeInTheDocument();
    expect((await row('laptop-17')).getByText('isolate-device')).toBeInTheDocument();
  });

  it('counts down as time passes', async () => {
    const { passes } = await approvalsOf([heldAction('a')]);
    await row('laptop-17');

    passes(61);

    expect((await row('laptop-17')).getByText('13:59')).toBeInTheDocument();
  });

  it('shows an action as expired at zero, and its buttons can no longer be pressed', async () => {
    const { passes } = await approvalsOf([heldAction('a')]);
    await row('laptop-17');

    passes(15 * 60);

    const expired = await row('laptop-17');
    expect(expired.getByText('expired')).toBeInTheDocument();
    expect(expired.getByRole('button', { name: 'Approve isolate-device on laptop-17' })).toBeDisabled();
    expect(expired.getByRole('button', { name: 'Reject isolate-device on laptop-17' })).toBeDisabled();
  });

  it.each([
    ['Approve', 'approve'],
    ['Reject', 'reject'],
  ])('sends the decision when %s is pressed, naming no analyst: the API knows who signed in', async (button, path) => {
    const { analyst } = await approvalsOf([heldAction('a')]);

    await userEvent.click((await row('laptop-17')).getByRole('button', { name: `${button} isolate-device on laptop-17` }));

    const sent = analyst.calls.filter(call => call.method === 'POST');
    expect(sent).toEqual([{ method: 'POST', path: `/api/analyst/tenants/contoso/response-actions/a/${path}`, body: undefined }]);
  });

  it('shows the decision once the API tells of it, with who made it and no buttons', async () => {
    const { tell } = await approvalsOf([heldAction('a')]);
    await row('laptop-17');

    tell(heldAction('a', { status: 'approved', decidedBy: 'alice' }));

    const decided = await row('laptop-17');
    expect(decided.getByText('approved by alice')).toBeInTheDocument();
    expect(decided.queryByRole('button')).not.toBeInTheDocument();
  });

  it('shows an action the Response Worker expired', async () => {
    const { tell } = await approvalsOf([heldAction('a', { approvalDeadline: '2026-12-06T12:00:00Z' })]);
    await row('laptop-17');

    tell(heldAction('a', { status: 'expired' }));

    expect((await row('laptop-17')).getByText('expired')).toBeInTheDocument();
  });

  it('keeps a decision when an older state of the action arrives after it', async () => {
    const { tell } = await approvalsOf([]);

    tell(heldAction('a', { status: 'rejected', decidedBy: 'bob' }));
    tell(heldAction('a'));

    expect((await row('laptop-17')).getByText('rejected by bob')).toBeInTheDocument();
  });

  it('adds an action held while the screen is open', async () => {
    const { tell } = await approvalsOf([]);
    expect(await screen.findByText('No actions wait for a decision.')).toBeInTheDocument();

    tell(heldAction('a'));

    expect(await row('laptop-17')).toBeTruthy();
  });

  it('says so on the row when the decision is refused', async () => {
    await approvalsOf([heldAction('a')], () => ({ status: 409, body: { title: 'Already decided' } }));

    await userEvent.click((await row('laptop-17')).getByRole('button', { name: 'Approve isolate-device on laptop-17' }));

    expect(await (await row('laptop-17')).findByRole('alert')).toHaveTextContent('Not decided: it was decided already or has expired.');
  });

  it('sends one decision when a button is pressed twice, and says it was sent', async () => {
    const { analyst } = await approvalsOf([heldAction('a')]);
    const approve = (await row('laptop-17')).getByRole('button', { name: 'Approve isolate-device on laptop-17' });

    await userEvent.dblClick(approve);

    expect(analyst.calls.filter(call => call.method === 'POST')).toHaveLength(1);
    const sent = await row('laptop-17');
    expect(sent.getByRole('status')).toHaveTextContent('Decision sent.');
    expect(sent.queryByRole('alert')).not.toBeInTheDocument();
    expect(sent.getByRole('button', { name: 'Reject isolate-device on laptop-17' })).toBeDisabled();
  });

  it('cannot be pressed again while the decision is on its way', async () => {
    let answer: (value: Answer) => void = () => {};
    await approvalsOf([heldAction('a')], () => new Promise<Answer>(resolve => (answer = resolve)));

    await userEvent.click((await row('laptop-17')).getByRole('button', { name: 'Approve isolate-device on laptop-17' }));

    const sending = await row('laptop-17');
    expect(sending.getByRole('status')).toHaveTextContent('Sending…');
    expect(sending.getByRole('button', { name: 'Approve isolate-device on laptop-17' })).toBeDisabled();
    act(() => answer({ status: 204 }));
  });

  it('names no one when the API does not say who decided', async () => {
    const { tell } = await approvalsOf([heldAction('a')]);
    await row('laptop-17');

    tell(heldAction('a', { status: 'approved', decidedBy: null }));

    expect((await row('laptop-17')).getByText('approved')).toBeInTheDocument();
  });

  it('says the API could not be reached, not that it was decided, and lets the analyst try again', async () => {
    await approvalsOf([heldAction('a')], () => {
      throw new TypeError('Failed to fetch');
    });

    await userEvent.click((await row('laptop-17')).getByRole('button', { name: 'Approve isolate-device on laptop-17' }));

    const unanswered = await row('laptop-17');
    expect(await unanswered.findByRole('alert')).toHaveTextContent('The Analyst API could not be reached. Try again.');
    expect(unanswered.getByRole('button', { name: 'Approve isolate-device on laptop-17' })).toBeEnabled();
  });

  it('stays on the approvals when another tenant is chosen', async () => {
    await approvalsOf([]);

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Tenant' }), 'fabrikam');

    expect(screen.getByRole('heading', { name: 'Actions awaiting approval' })).toBeInTheDocument();
  });

  it('can decide an action whose deadline is not known, and says so', async () => {
    await approvalsOf([heldAction('a', { approvalDeadline: null })]);

    const undated = await row('laptop-17');
    expect(undated.getByText('no time limit known')).toBeInTheDocument();
    expect(undated.getByRole('button', { name: 'Approve isolate-device on laptop-17' })).toBeEnabled();
  });
});
