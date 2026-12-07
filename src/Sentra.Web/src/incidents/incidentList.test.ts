import { incident } from '../testing/incidents';
import { withChanged } from './incidentList';

describe('a changed incident', () => {
  it('goes on top of the list when it is new', () => {
    const list = [incident('a')];

    expect(withChanged(list, incident('b')).map(listed => listed.id)).toEqual(['b', 'a']);
  });

  it('replaces the row with its id and keeps its place', () => {
    const list = [incident('a'), incident('b'), incident('c')];

    const changed = withChanged(list, incident('b', { state: 'escalated' }));

    expect(changed.map(listed => `${listed.id} ${listed.state}`)).toEqual(['a open', 'b escalated', 'c open']);
  });

  it('does not replace a row that changed later than it did', () => {
    const list = [incident('a', { state: 'closed', changedAt: '2026-12-06T09:05:00Z' })];

    const changed = withChanged(list, incident('a', { state: 'escalated', changedAt: '2026-12-06T09:04:59.5Z' }));

    expect(changed.map(listed => listed.state)).toEqual(['closed']);
  });

  it('leaves the list it was given as it was', () => {
    const list = [incident('a')];

    withChanged(list, incident('a', { state: 'closed' }));

    expect(list[0]!.state).toBe('open');
  });
});
