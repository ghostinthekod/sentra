import { analystApi } from '../api/clients';
import { fakeApi } from '../testing/fakeApi';
import { incident } from '../testing/incidents';
import type { FeedListener } from '../live/feed';
import { watchLiveList, type LiveListView } from '../live/liveList';
import type { Incident } from './incidentList';
import { incidentListOf } from './liveIncidentList';

type Stage = { listener: FeedListener<Incident> | undefined; tenant: string; stopped: boolean; views: LiveListView<Incident>[] };

/** A feed a test drives by hand, and the list the server would answer with. */
function staged(listed: Incident[][], answer?: () => { status?: number; body?: unknown } | Promise<{ body: unknown }>) {
  const api = fakeApi(answer ?? (() => ({ body: listed.length > 1 ? listed.shift() : listed[0] })));
  const stage: Stage & { api: typeof api } = { api, listener: undefined, tenant: '', stopped: false, views: [] };
  const list = incidentListOf(analystApi(api.fetch), 'contoso', (tenantId, listener) => {
    Object.assign(stage, { tenant: tenantId, listener });
    return { stop: () => void (stage.stopped = true) };
  });
  const stop = watchLiveList(list, view => stage.views.push(view), 0);
  const shown = () => stage.views.at(-1)!.items.map(listed => `${listed.id} ${listed.state}`);
  return { stage, stop, shown, feed: () => stage.listener! };
}

describe('the live incident list', () => {
  it('loads the list of the tenant once the feed has joined', async () => {
    const { stage, shown, feed } = staged([[incident('a')]]);

    feed().joined();

    await vi.waitFor(() => expect(shown()).toEqual(['a open']));
    expect(stage.tenant).toBe('contoso');
    expect(stage.api.calls.map(call => `${call.method} ${call.path}`)).toEqual(['GET /api/analyst/tenants/contoso/incidents']);
  });

  it('shows a changed incident without loading again', async () => {
    const { stage, shown, feed } = staged([[incident('a')]]);
    feed().joined();
    await vi.waitFor(() => expect(shown()).toEqual(['a open']));

    feed().changed(incident('b'));
    feed().changed(incident('a', { state: 'escalated' }));

    expect(shown()).toEqual(['b open', 'a escalated']);
    expect(stage.api.calls).toHaveLength(1);
  });

  it('loads the list again when the feed has joined again after a dropped connection', async () => {
    const { shown, feed } = staged([[incident('a')], [incident('b'), incident('a', { state: 'closed' })]]);
    feed().joined();
    await vi.waitFor(() => expect(shown()).toEqual(['a open']));

    feed().joined();

    await vi.waitFor(() => expect(shown()).toEqual(['b open', 'a closed']));
  });

  it('keeps a change that arrives while the list is loading', async () => {
    const { stage, shown, feed } = staged([[incident('a')]]);

    feed().joined();
    feed().changed(incident('a', { state: 'escalated' }));

    // The second view is the loaded list, in which the server still had the incident open.
    await vi.waitFor(() => expect(stage.views).toHaveLength(2));
    expect(shown()).toEqual(['a escalated']);
  });

  it('loads again when the Analyst API refused, as it may while it comes back', async () => {
    const answers = [{ status: 500, body: {} }, { body: [incident('a')] }];
    const { stage, shown, feed } = staged([], () => answers.shift()!);

    feed().joined();

    await vi.waitFor(() => expect(shown()).toEqual(['a open']));
    expect(stage.api.calls).toHaveLength(2);
  });

  it('loads again when the Analyst API could not be reached', async () => {
    let unreachable = true;
    const { shown, feed } = staged([], () => {
      if (unreachable) {
        unreachable = false;
        throw new TypeError('Failed to fetch');
      }
      return { body: [incident('a')] };
    });

    feed().joined();

    await vi.waitFor(() => expect(shown()).toEqual(['a open']));
  });

  it('shows the list asked for last when an earlier one arrives after it', async () => {
    const waiting: ((answer: { body: unknown }) => void)[] = [];
    const { stage, shown, feed } = staged([], () => new Promise<{ body: unknown }>(resolve => waiting.push(resolve)));
    feed().joined();
    feed().joined();
    await vi.waitFor(() => expect(waiting).toHaveLength(2));

    waiting[1]!({ body: [incident('a', { state: 'closed' })] });
    await vi.waitFor(() => expect(shown()).toEqual(['a closed']));
    waiting[0]!({ body: [incident('a')] });
    await new Promise(resolve => setTimeout(resolve, 20));

    expect(shown()).toEqual(['a closed']);
    expect(stage.views).toHaveLength(1);
  });

  it('shows how the feed is doing', () => {
    const { stage, feed } = staged([[]]);

    feed().status('reconnecting');

    expect(stage.views.at(-1)!.status).toBe('reconnecting');
  });

  it('stops the feed and shows nothing more once it is stopped', async () => {
    const { stage, stop, feed } = staged([[incident('a')]]);
    feed().joined();

    stop();
    await new Promise(resolve => setTimeout(resolve, 20));

    expect(stage.stopped).toBe(true);
    expect(stage.views).toEqual([]);
  });
});
