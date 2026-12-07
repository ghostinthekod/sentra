import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { hubAccessToken } from '../live/feed';
import { noSignIn } from './signIn';
import { SignInFailed, startApp } from './startApp';

const settings = { clientId: 'web-app', authority: 'https://login.microsoftonline.com/directory/v2.0', scope: 'api://sentra/access' };

describe('startApp', () => {
  it('starts without sign-in when there is no directory', async () => {
    const start = await startApp(undefined, () => Promise.reject(new Error('Not to be asked.')));

    expect(start).toEqual({ kind: 'signedIn', accessToken: noSignIn });
  });

  it('starts with the token of the signed-in analyst', async () => {
    const accessToken = () => Promise.resolve('the-token');

    expect(await startApp(settings, () => Promise.resolve(accessToken))).toEqual({ kind: 'signedIn', accessToken });
  });

  it('says why when sign-in failed, instead of leaving the page blank', async () => {
    const start = await startApp(settings, () => Promise.reject(new Error('AADSTS65004: User declined to consent.')));

    expect(start).toEqual({ kind: 'failed', reason: 'AADSTS65004: User declined to consent.' });
  });
});

describe('SignInFailed', () => {
  it('tells the analyst sign-in failed, why, and offers to try again', () => {
    render(<SignInFailed reason="AADSTS65004: User declined to consent." tryAgain={() => {}} />);

    expect(screen.getByRole('alert')).toHaveTextContent('AADSTS65004: User declined to consent.');
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });
});

describe('hubAccessToken', () => {
  it('gives the hub the signed-in analyst\'s token', async () => {
    expect(await hubAccessToken(() => Promise.resolve('the-token'))()).toBe('the-token');
  });

  it('gives the hub no token when nobody is signed in', async () => {
    expect(await hubAccessToken(noSignIn)()).toBe('');
  });
});
