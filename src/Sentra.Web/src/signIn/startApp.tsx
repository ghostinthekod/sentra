import { noSignIn, type AccessToken, type EntraSettings } from './signIn';

/** How the app starts: as the signed-in analyst (or nobody, without a directory), or with sign-in failed and why. */
export type AppStart = { kind: 'signedIn'; accessToken: AccessToken } | { kind: 'failed'; reason: string };

/** Signs in when there is a directory. A refused consent, a cancelled sign-in or a wrong setting is an outcome, not a crash. */
export const startApp = async (
  entra: EntraSettings | undefined,
  signIn: (settings: EntraSettings) => Promise<AccessToken>,
): Promise<AppStart> => {
  if (!entra) return { kind: 'signedIn', accessToken: noSignIn };
  try {
    return { kind: 'signedIn', accessToken: await signIn(entra) };
  } catch (error) {
    return { kind: 'failed', reason: error instanceof Error ? error.message : String(error) };
  }
};

export function SignInFailed({ reason, tryAgain }: { reason: string; tryAgain: () => void }) {
  return (
    <main className="sign-in-failed">
      <div role="alert">
        <h1>Sign-in failed</h1>
        <p>{reason}</p>
      </div>
      <button type="button" onClick={tryAgain}>
        Try again
      </button>
    </main>
  );
}
