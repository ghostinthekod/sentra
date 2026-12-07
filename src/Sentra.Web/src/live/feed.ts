import { HubConnectionBuilder } from '@microsoft/signalr';
import { analystBase } from '../api/clients';
import { noSignIn, type AccessToken } from '../signIn/signIn';
import { reconnectDelay, retryPause } from './reconnectDelay';

export type FeedStatus = 'connecting' | 'live' | 'reconnecting';

/** What a feed tells whoever opened it. */
export type FeedListener<T> = {
  /** Something of the tenant appeared or changed, as it looks now. */
  changed(item: T): void;
  /** The feed watches the tenant from now on. Said again after a dropped connection: changes in between were missed. */
  joined(): void;
  status(status: FeedStatus): void;
};

export type Feed = { stop(): void };

/** Opens a feed of the changes to one tenant's items of one kind. */
export type OpenFeed<T> = (tenantId: string, listener: FeedListener<T>) => Feed;

/** The part of a SignalR hub connection the feed uses, for a hub whose messages each carry one item. */
export type FeedConnection<T> = {
  on(message: string, handler: (item: T) => void): void;
  onreconnecting(handler: () => void): void;
  onreconnected(handler: () => void): void;
  readonly state: string;
  start(): Promise<void>;
  invoke(method: string, tenantId: string): Promise<unknown>;
  stop(): Promise<void>;
};

/** The token SignalR sends: the analyst's, or none (an empty one) when the app runs without sign-in. */
export const hubAccessToken = (accessToken: AccessToken) => async (): Promise<string> => (await accessToken()) ?? '';

/**
 * A dropped connection is tried again for as long as the page is open. The analyst's token goes with it: a WebSocket
 * cannot carry a header, so SignalR puts it in the address.
 */
export const hubConnection = <T>(path: string, accessToken: AccessToken = noSignIn) => (): FeedConnection<T> =>
  new HubConnectionBuilder()
    .withUrl(`${analystBase}${path}`, { accessTokenFactory: hubAccessToken(accessToken) })
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: retry => reconnectDelay(retry.previousRetryCount) })
    .build();

/**
 * A feed over one of the Analyst API's hubs. The hub names each message after the fact that changed the item,
 * and every one of them carries the item as it looks now.
 */
export const signalRFeed =
  <T>(path: string, messages: readonly string[], connect: () => FeedConnection<T> = hubConnection<T>(path), pause = retryPause): OpenFeed<T> =>
  (tenantId, listener) => {
    const connection = connect();
    let stopped = false;
    let nextTry: ReturnType<typeof setTimeout> | undefined;

    const join = async () => {
      await connection.invoke('WatchTenant', tenantId);
      listener.status('live');
      listener.joined();
    };

    // SignalR reconnects a connection that was up. One that never came up, and a hub that did not
    // answer the request to watch, are tried again here.
    const connectAndJoin = async () => {
      try {
        if (connection.state === 'Disconnected') await connection.start();
        await join();
      } catch {
        if (!stopped) nextTry = setTimeout(() => void connectAndJoin(), pause);
      }
    };

    messages.forEach(message => {
      connection.on(message, item => listener.changed(item));
    });
    connection.onreconnecting(() => listener.status('reconnecting'));
    // The server forgot which tenant this connection watched, so it is asked again.
    connection.onreconnected(() => void connectAndJoin());
    listener.status('connecting');
    void connectAndJoin();

    return {
      stop: () => {
        stopped = true;
        clearTimeout(nextTry);
        void connection.stop();
      },
    };
  };
