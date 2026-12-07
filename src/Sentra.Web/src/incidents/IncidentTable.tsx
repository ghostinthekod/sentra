import { FeedStatusBadge } from '../live/FeedStatusBadge';
import { ListLoadNote, type ListLoadTexts } from '../live/ListLoadNote';
import type { LiveListView } from '../live/liveList';
import { incidentAddress } from '../navigation/screens';
import { timeOfDay } from '../timeOfDay';
import type { Incident } from './incidentList';
import { ConfidenceBar } from './Confidence';
import { verdictText } from './verdictText';

const texts: ListLoadTexts = {
  loading: 'Loading the incident list…',
  unanswered: 'The incident list could not be loaded. Trying again…',
  none: 'No incidents yet.',
};

/** A tenant's incidents, newest first, each linking to its detail. */
export function IncidentTable({ items: incidents, status, load }: LiveListView<Incident>) {
  return (
    <section aria-labelledby="incidents-heading">
      <header className="section-header">
        <h2 id="incidents-heading">Incident list</h2>
        <FeedStatusBadge status={status} />
      </header>
      <table>
        <thead>
          <tr>
            <th>Entity</th>
            <th>State</th>
            <th>Verdict</th>
            <th>Outcome</th>
            <th>Opened</th>
            <th>Changed</th>
          </tr>
        </thead>
        <tbody>
          {incidents.map(incident => (
            <tr key={incident.id}>
              <td>
                <a href={incidentAddress(incident.id)}>
                  <span className="kind">{incident.entityKind}</span> {incident.entityId}
                </a>
              </td>
              <td>
                <span className={`state state-${incident.state}`}>{incident.state}</span>
              </td>
              <td>
                <span className="verdict-cell">
                  <ConfidenceBar verdict={incident.verdict} confidence={incident.confidence} />
                  {verdictText(incident)}
                </span>
              </td>
              <td>{incident.outcome ?? ''}</td>
              <td>{timeOfDay(incident.openedAt)}</td>
              <td>{timeOfDay(incident.changedAt)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <ListLoadNote load={load} isEmpty={incidents.length === 0} texts={texts} />
    </section>
  );
}
