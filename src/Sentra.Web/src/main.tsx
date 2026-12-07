import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { realServices } from './services';
import { entraSettings, type EntraSettings } from './signIn/signIn';
import { SignInFailed, startApp } from './signIn/startApp';
import './styles.css';

const root = document.getElementById('root');
if (!root) throw new Error('index.html has no element with the id "root" to show the app in.');

// ADR 0024: sign in first when the AppHost named an Entra directory; without one the app and the APIs run without sign-in.
const entra = entraSettings(import.meta.env);
// MSAL is loaded only when there is a directory to sign in with.
const signInWithEntra = async (settings: EntraSettings) => (await import('./signIn/entraSignIn')).signInWithEntra(settings);

void startApp(entra, signInWithEntra).then(start =>
  createRoot(root).render(
    <StrictMode>
      {start.kind === 'signedIn' ? (
        <App services={realServices(start.accessToken)} />
      ) : (
        <SignInFailed reason={start.reason} tryAgain={() => window.location.reload()} />
      )}
    </StrictMode>,
  ),
);
