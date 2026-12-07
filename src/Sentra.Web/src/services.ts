import { analystApi, ingestionApi, type AnalystApi, type Fetch, type IngestionApi } from './api/clients';
import type { HeldAction } from './approvals/heldActionList';
import type { Incident } from './incidents/incidentList';
import { hubConnection, signalRFeed, type OpenFeed } from './live/feed';
import hubMessages from './live/hubMessages.json';
import { newRun, type Run } from './scenarios/scenarios';
import { noSignIn, withToken, type AccessToken } from './signIn/signIn';

/** What the app needs from outside the browser page. Tests hand in their own. */
export type Services = {
  ingestion: IngestionApi;
  analyst: AnalystApi;
  openIncidentFeed: OpenFeed<Incident>;
  openApprovalFeed: OpenFeed<HeldAction>;
  newRun: () => Run;
  now: () => Date;
  /** Calls the tick once a second until stopped. */
  everySecond: (tick: () => void) => () => void;
};

const browserFetch: Fetch = request => fetch(request);

/** The services of the browser page, calling the APIs as the signed-in analyst, or as nobody when the app runs without sign-in. */
export const realServices = (accessToken: AccessToken = noSignIn): Services => ({
  ingestion: ingestionApi(withToken(browserFetch, accessToken)),
  analyst: analystApi(withToken(browserFetch, accessToken)),
  openIncidentFeed: signalRFeed<Incident>(
    '/hubs/incidents', hubMessages.incidents, hubConnection<Incident>('/hubs/incidents', accessToken)),
  openApprovalFeed: signalRFeed<HeldAction>(
    '/hubs/approvals', hubMessages.approvals, hubConnection<HeldAction>('/hubs/approvals', accessToken)),
  newRun,
  now: () => new Date(),
  everySecond: tick => {
    const timer = setInterval(tick, 1000);
    return () => clearInterval(timer);
  },
});
