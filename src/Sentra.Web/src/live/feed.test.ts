import type { Incident } from '../incidents/incidentList';
import { incident } from '../testing/incidents';
import { signalRFeed, type FeedConnection, type FeedStatus } from './feed';

/** A hub connection a test drives by hand. */
function stagedConnection() {
  const told = new Map<string, (item: Incident) => void>();
  const handlers = new Map<string, () => void>();
  const connection = {
    startsToFail: 0,
    invokesToFail: 0,
    state: 'Disconnected',
    starts: 0,
    invoked: [] as string[],
    stopped: false,
    on: (name: string, handler: (item: Incident) => void) => void told.set(name, handler),
    onreconnecting: (handler: () => void) => void handlers.set('reconnecting', handler),
    onreconnected: (handler: () => void) => void handlers.set('reconnected', handler),
    start: () => {
      connection.starts++;
      if (connection.state !== 'Disconnected') return Promise.reject(new Error('Only a disconnected connection can be started.'));
      if (connection.startsToFail-- > 0) return Promise.reject(new Error('The server is not there yet.'));
      connection.state = 'Connected';
      return Promise.resolve();
    },
    invoke: (method: string, tenantId: string) => {
      if (connection.invokesToFail-- > 0) return Promise.reject(new Error('The hub did not answer.'));
      connection.invoked.push(`${method} ${tenantId}`);
      return Promise.resolve();
    },
    stop: () => {
      connection.stopped = true;
      return Promise.resolve();
    },
    tell: (name: string, item: Incident) => told.get(name)?.(item),
    raise: (name: string) => handlers.get(name)?.(),
  };
  return connection satisfies FeedConnection<Incident>;
}

function listening(connection: FeedConnection<Incident>) {
  const heard = { changed: [] as string[], joined: 0, statuses: [] as FeedStatus[] };
  const feed = signalRFeed<Incident>('/hubs/incidents', ['IncidentOpened', 'IncidentTriaged'], () => connection, 0)('contoso', {
    changed: changedIncident => heard.changed.push(changedIncident.id),
    joined: () => heard.joined++,
    status: status => heard.statuses.push(status),
  });
  return { heard, feed };
}

describe('the incident feed', () => {
  it('connects, asks to watch the tenant and tells when it has joined', async () => {
    const connection = stagedConnection();

    const { heard } = listening(connection);

    await vi.waitFor(() => expect(heard.joined).toBe(1));
    expect(connection.invoked).toEqual(['WatchTenant contoso']);
    expect(heard.statuses).toEqual(['connecting', 'live']);
  });

  it('passes on the incident each fact the hub tells of carries', async () => {
    const connection = stagedConnection();
    const { heard } = listening(connection);
    await vi.waitFor(() => expect(heard.joined).toBe(1));

    connection.tell('IncidentOpened', incident('a'));
    connection.tell('IncidentTriaged', incident('b'));

    expect(heard.changed).toEqual(['a', 'b']);
  });

  it('watches the tenant again after a dropped connection is back, and tells so', async () => {
    const connection = stagedConnection();
    const { heard } = listening(connection);
    await vi.waitFor(() => expect(heard.joined).toBe(1));

    connection.raise('reconnecting');
    connection.raise('reconnected');

    await vi.waitFor(() => expect(heard.joined).toBe(2));
    expect(connection.invoked).toEqual(['WatchTenant contoso', 'WatchTenant contoso']);
    expect(heard.statuses).toEqual(['connecting', 'live', 'reconnecting', 'live']);
  });

  it('keeps trying when the first connection fails', async () => {
    const connection = stagedConnection();
    connection.startsToFail = 2;

    const { heard } = listening(connection);

    await vi.waitFor(() => expect(heard.joined).toBe(1));
    expect(heard.statuses.at(-1)).toBe('live');
  });

  it('asks to watch the tenant again when the hub did not answer, without connecting twice', async () => {
    const connection = stagedConnection();
    connection.invokesToFail = 1;

    const { heard } = listening(connection);

    await vi.waitFor(() => expect(heard.joined).toBe(1));
    expect(connection.starts).toBe(1);
  });

  it('keeps asking to watch the tenant after a dropped connection is back', async () => {
    const connection = stagedConnection();
    const { heard } = listening(connection);
    await vi.waitFor(() => expect(heard.joined).toBe(1));

    connection.invokesToFail = 1;
    connection.raise('reconnecting');
    connection.raise('reconnected');

    await vi.waitFor(() => expect(heard.joined).toBe(2));
    expect(heard.statuses.at(-1)).toBe('live');
  });

  it('stops the connection when it is stopped, and tries no more', async () => {
    const connection = stagedConnection();
    connection.startsToFail = Number.MAX_SAFE_INTEGER;
    const { heard, feed } = listening(connection);
    // The first start has failed and the next one is waiting for its turn.
    await vi.waitFor(() => expect(connection.starts).toBeGreaterThan(0));
    const startsBefore = connection.starts + 1;

    feed.stop();
    await new Promise(resolve => setTimeout(resolve, 20));

    expect(connection.stopped).toBe(true);
    expect(connection.starts).toBeLessThanOrEqual(startsBefore);
    expect(heard.joined).toBe(0);
  });

  it('does not connect once it was stopped before its turn came', async () => {
    const connection = stagedConnection();
    connection.startsToFail = 1;
    const { heard, feed } = listening(connection);
    await vi.waitFor(() => expect(connection.starts).toBe(1));

    feed.stop();
    await new Promise(resolve => setTimeout(resolve, 20));

    expect([connection.starts, heard.joined]).toEqual([1, 0]);
  });
});
