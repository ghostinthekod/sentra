import { useState } from 'react';
import { scenarios, type Scenario } from './scenarios';
import type { Sending } from './useScenarioSending';

type Props = { sending: Sending; send: (scenario: Scenario) => void };

/** Lets the user choose a scenario and send it, and shows what came back. */
export function ScenarioPanel({ sending, send }: Props) {
  const [chosenName, setChosenName] = useState(scenarios[0].name);
  const chosen = scenarios.find(scenario => scenario.name === chosenName) ?? scenarios[0];

  return (
    <section aria-labelledby="scenario-heading">
      <h2 id="scenario-heading">Test alerts</h2>
      <div className="controls">
        <label>
          Scenario
          <select value={chosen.name} onChange={event => setChosenName(event.target.value)}>
            {scenarios.map(scenario => (
              <option key={scenario.name}>{scenario.name}</option>
            ))}
          </select>
        </label>
        <button type="button" onClick={() => send(chosen)} disabled={sending.kind === 'sending'}>
          Send scenario
        </button>
      </div>
      <p className="description">{chosen.description}</p>
      {sending.kind === 'unreachable' && (
        <p role="alert" className="failure">
          The Ingestion API could not be reached. Nothing more was sent.
        </p>
      )}
      <ul className="sent" aria-live="polite">
        {sending.kind === 'sent' &&
          sending.alerts.map(alert => (
            <li key={alert.sourceAlertId}>
              <code>{alert.sourceAlertId}</code> <span>{alert.outcome}</span>
            </li>
          ))}
      </ul>
    </section>
  );
}
