import { describe, expect, it } from 'vitest';
import { entraSettings, withToken } from './signIn';

describe('entraSettings', () => {
  it('is there when the client id, authority and scope are all set', () => {
    expect(
      entraSettings({
        VITE_ENTRA_CLIENT_ID: 'web-app',
        VITE_ENTRA_AUTHORITY: 'https://login.microsoftonline.com/directory/v2.0',
        VITE_ENTRA_SCOPE: 'api://sentra/access',
      }),
    ).toEqual({
      clientId: 'web-app',
      authority: 'https://login.microsoftonline.com/directory/v2.0',
      scope: 'api://sentra/access',
    });
  });

  it('is not there when one of them is missing, so the app runs without sign-in', () => {
    expect(entraSettings({ VITE_ENTRA_CLIENT_ID: 'web-app', VITE_ENTRA_SCOPE: 'api://sentra/access' })).toBeUndefined();
    expect(entraSettings({})).toBeUndefined();
  });
});

describe('withToken', () => {
  const recordingFetch = () => {
    const sent: Request[] = [];
    const fetch = (request: Request) => {
      sent.push(request);
      return Promise.resolve(new Response(null, { status: 204 }));
    };
    return { sent, fetch };
  };

  it('sends the signed-in analyst\'s token with each request', async () => {
    const { sent, fetch } = recordingFetch();

    await withToken(fetch, () => Promise.resolve('the-token'))(new Request('http://localhost/tenants/a/incidents'));

    expect(sent[0]?.headers.get('Authorization')).toBe('Bearer the-token');
  });

  it('sends the request as it is when nobody is signed in', async () => {
    const { sent, fetch } = recordingFetch();

    await withToken(fetch, () => Promise.resolve(undefined))(new Request('http://localhost/tenants/a/incidents'));

    expect(sent[0]?.headers.has('Authorization')).toBe(false);
  });
});
