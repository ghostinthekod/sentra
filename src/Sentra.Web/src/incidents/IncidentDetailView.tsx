import { incidentsAddress } from '../navigation/screens';
import { timeOfDay } from '../timeOfDay';
import type { IncidentDetail, OpenedIncident } from './incidentDetail';
import { ConfidenceRing } from './Confidence';
import { verdictText } from './verdictText';

const decidedByText: Record<string, string> = {
  agent: 'Decided by the triage agent.',
  rules: 'Decided by the rules, in the place of the triage agent.',
};

function Alerts({ alerts }: Pick<IncidentDetail, 'alerts'>) {
  return (
    <section aria-labelledby="alerts-heading">
      <h2 id="alerts-heading">Alerts</h2>
      <table>
        <thead>
          <tr>
            <th>Occurred</th>
            <th>Severity</th>
            <th>Title</th>
          </tr>
        </thead>
        <tbody>
          {alerts.map(alert => (
            <tr key={alert.alertId}>
              <td>{timeOfDay(alert.occurredAt)}</td>
              <td>
                <span className={`severity severity-${alert.severity}`}>{alert.severity}</span>
              </td>
              <td>{alert.title}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {alerts.length === 0 && <p className="empty">No alerts are known.</p>}
    </section>
  );
}

function Verdict({ incident, reasons, decidedBy }: Pick<IncidentDetail, 'incident' | 'reasons' | 'decidedBy'>) {
  if (!incident.verdict) {
    return (
      <section aria-labelledby="verdict-heading">
        <h2 id="verdict-heading">Verdict</h2>
        <p className="empty">Not triaged yet.</p>
      </section>
    );
  }

  return (
    <section aria-labelledby="verdict-heading">
      <h2 id="verdict-heading">Verdict</h2>
      <div className="verdict-summary">
        <ConfidenceRing verdict={incident.verdict} confidence={incident.confidence} />
        <div>
          <p className={`verdict verdict-${incident.verdict}`}>{verdictText(incident)}</p>
          {decidedBy && decidedByText[decidedBy] && <p className="description">{decidedByText[decidedBy]}</p>}
        </div>
      </div>
      <ul aria-label="Reasons" className="reasons">
        {/* The reasons come as a whole and are never reordered; two may read alike, so their place is their identity. */}
        {reasons.map((reason, place) => (
          <li key={place}>{reason}</li>
        ))}
      </ul>
    </section>
  );
}

function Trail({ trail }: Pick<IncidentDetail, 'trail'>) {
  return (
    <section aria-labelledby="trail-heading">
      <h2 id="trail-heading">The agent's trail</h2>
      {trail.length === 0 && <p className="empty">No lookups were made.</p>}
      <ol aria-label="Trail" className="trail">
        {/* The trail is told as a whole and never reordered, so a step's place in it is its identity. */}
        {trail.map((lookup, step) => (
          <li key={step}>
            <strong>{lookup.tool}</strong>
            <dl>
              <dt>Asked</dt>
              <dd>
                <pre>{lookup.input}</pre>
              </dd>
              <dt>Came back</dt>
              <dd>
                <pre>{lookup.result}</pre>
              </dd>
            </dl>
          </li>
        ))}
      </ol>
    </section>
  );
}

function Shown({ detail }: { detail: IncidentDetail }) {
  const { incident } = detail;
  return (
    <>
      <section aria-labelledby="incident-heading" className="incident-hero">
        <header className="section-header">
          <h2 id="incident-heading">
            <span className="kind">{incident.entityKind}</span> {incident.entityId}
          </h2>
          <span className={`state state-${incident.state}`}>{incident.state}</span>
        </header>
        {incident.outcome && <p className="description">Closed as {incident.outcome}.</p>}
      </section>
      <Alerts alerts={detail.alerts} />
      <Verdict incident={incident} reasons={detail.reasons} decidedBy={detail.decidedBy} />
      {incident.verdict && <Trail trail={detail.trail} />}
    </>
  );
}

/** One incident, opened from the list. */
export function IncidentDetailView({ opened }: { opened: OpenedIncident }) {
  return (
    <>
      <nav aria-label="Incident">
        <a href={incidentsAddress} className="back">
          Back to the incidents
        </a>
      </nav>
      <div role="status">
        {opened.state === 'loading' && <p className="empty">Loading…</p>}
        {opened.state === 'none' && <p className="empty">This tenant has no such incident.</p>}
      </div>
      {opened.state === 'unanswered' && (
        <p role="alert" className="failure">
          The Analyst API could not answer. The incident shows again when it changes.
        </p>
      )}
      {opened.state === 'shown' && <Shown detail={opened.detail} />}
    </>
  );
}
