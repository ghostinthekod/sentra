import { createStandardPublicClientApplication, InteractionRequiredAuthError } from '@azure/msal-browser';
import type { AccessToken, EntraSettings } from './signIn';

/**
 * Signs the analyst in through Entra ID with MSAL (ADR 0024) and gives the token for the Sentra APIs from then on.
 * An analyst who is not signed in yet is sent to Microsoft's sign-in page, and the promise never settles: the page goes away.
 */
export const signInWithEntra = async ({ clientId, authority, scope }: EntraSettings): Promise<AccessToken> => {
  const msal = await createStandardPublicClientApplication({
    auth: { clientId, authority, redirectUri: window.location.origin },
    cache: { cacheLocation: 'sessionStorage' },
  });
  const returned = await msal.handleRedirectPromise();
  const account = returned?.account ?? msal.getAllAccounts()[0];
  if (!account) {
    await msal.loginRedirect({ scopes: [scope] });
    return new Promise<never>(() => {});
  }

  msal.setActiveAccount(account);
  return async () => {
    try {
      return (await msal.acquireTokenSilent({ scopes: [scope], account })).accessToken;
    } catch (error) {
      // An expired session or a new consent needs the analyst: back to the sign-in page.
      if (error instanceof InteractionRequiredAuthError) await msal.acquireTokenRedirect({ scopes: [scope], account });
      throw error;
    }
  };
};
