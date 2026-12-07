import { InteractionRequiredAuthError } from '@azure/msal-browser';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { signInWithEntra } from './entraSignIn';

const settings = { clientId: 'web-app', authority: 'https://login.microsoftonline.com/directory/v2.0', scope: 'api://sentra/access' };
const alice = { homeAccountId: 'alice', username: 'alice@contoso.example' };

/** The part of MSAL the sign-in uses, staged by each test. */
const msal = {
  handleRedirectPromise: vi.fn(),
  getAllAccounts: vi.fn(),
  setActiveAccount: vi.fn(),
  loginRedirect: vi.fn(),
  acquireTokenSilent: vi.fn(),
  acquireTokenRedirect: vi.fn(),
};

vi.mock('@azure/msal-browser', async original => ({
  ...(await original<typeof import('@azure/msal-browser')>()),
  createStandardPublicClientApplication: () => Promise.resolve(msal),
}));

beforeEach(() => {
  vi.resetAllMocks();
  msal.handleRedirectPromise.mockResolvedValue(null);
  msal.getAllAccounts.mockReturnValue([]);
  msal.loginRedirect.mockResolvedValue(undefined);
  msal.acquireTokenRedirect.mockResolvedValue(undefined);
});

describe('signInWithEntra', () => {
  it('sends an analyst who is not signed in to the sign-in page, and never starts the app', async () => {
    let settled = false;
    void signInWithEntra(settings).then(() => (settled = true));
    await vi.waitFor(() => expect(msal.loginRedirect).toHaveBeenCalledWith({ scopes: [settings.scope] }));
    await new Promise(resolve => setTimeout(resolve, 10));

    expect(settled).toBe(false);
  });

  it('gives the token of the account that came back from the sign-in page', async () => {
    msal.handleRedirectPromise.mockResolvedValue({ account: alice });
    msal.acquireTokenSilent.mockResolvedValue({ accessToken: 'alices-token' });

    const accessToken = await signInWithEntra(settings);

    expect(msal.setActiveAccount).toHaveBeenCalledWith(alice);
    expect(await accessToken()).toBe('alices-token');
    expect(msal.acquireTokenSilent).toHaveBeenCalledWith({ scopes: [settings.scope], account: alice });
  });

  it('gives the token of an analyst who signed in earlier in this browser session', async () => {
    msal.getAllAccounts.mockReturnValue([alice]);
    msal.acquireTokenSilent.mockResolvedValue({ accessToken: 'alices-token' });

    const accessToken = await signInWithEntra(settings);

    expect(await accessToken()).toBe('alices-token');
    expect(msal.loginRedirect).not.toHaveBeenCalled();
  });

  it('sends the analyst to sign in again when the token cannot be renewed silently', async () => {
    msal.getAllAccounts.mockReturnValue([alice]);
    msal.acquireTokenSilent.mockRejectedValue(new InteractionRequiredAuthError('interaction_required', 'The session ended.'));

    const accessToken = await signInWithEntra(settings);

    await expect(accessToken()).rejects.toBeInstanceOf(InteractionRequiredAuthError);
    expect(msal.acquireTokenRedirect).toHaveBeenCalledWith({ scopes: [settings.scope], account: alice });
  });
});
