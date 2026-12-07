import createClient, { type Client } from 'openapi-fetch';
import type { paths as AnalystPaths } from './generated/analyst';
import type { paths as IngestionPaths } from './generated/ingestion';

export type IngestionApi = Client<IngestionPaths>;
export type AnalystApi = Client<AnalystPaths>;

/** How a client sends a request; tests hand in their own. */
export type Fetch = (request: Request) => Promise<Response>;

/** Where the dev server passes calls on to the Analyst API, hub included. */
export const analystBase = '/api/analyst';

// The address is made absolute here: outside a browser page a relative one means nothing.
const under = (prefix: string) => new URL(prefix, window.location.origin).toString();

export const ingestionApi = (fetch?: Fetch): IngestionApi =>
  createClient<IngestionPaths>({ baseUrl: under('/api/ingestion'), fetch });

export const analystApi = (fetch?: Fetch): AnalystApi =>
  createClient<AnalystPaths>({ baseUrl: under(analystBase), fetch });
