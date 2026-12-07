import type { Fetch } from '../api/clients';

/** The Entra ID app registration the analyst signs in with, and the scope that asks for a token for the Sentra APIs. */
export type EntraSettings = { clientId: string; authority: string; scope: string };

/** The signed-in analyst's access token for the Sentra APIs, or undefined when the app runs without sign-in. */
export type AccessToken = () => Promise<string | undefined>;

export const noSignIn: AccessToken = () => Promise.resolve(undefined);

/**
 * The settings the AppHost passes when the local run has an Entra directory (ADR 0024). Without all three the app runs
 * without sign-in, as do the APIs then.
 */
export const entraSettings = (env: Record<string, string | undefined>): EntraSettings | undefined => {
  const clientId = env.VITE_ENTRA_CLIENT_ID;
  const authority = env.VITE_ENTRA_AUTHORITY;
  const scope = env.VITE_ENTRA_SCOPE;
  return clientId && authority && scope ? { clientId, authority, scope } : undefined;
};

/** Sends each request with the analyst's token, when there is one. */
export const withToken =
  (fetch: Fetch, accessToken: AccessToken): Fetch =>
  async request => {
    const token = await accessToken();
    if (token) request.headers.set('Authorization', `Bearer ${token}`);
    return fetch(request);
  };
