import { incident } from '../testing/incidents';
import { stateCounts } from './stateCounts';

describe('the incidents counted by state', () => {
  it('counts each state an incident in the list can be in, in the order an incident goes through them', () => {
    const list = [
      incident('a', { state: 'escalated' }),
      incident('b'),
      incident('c', { state: 'escalated' }),
      incident('d', { state: 'closed' }),
    ];

    expect(stateCounts(list)).toEqual([
      { state: 'open', count: 1 },
      { state: 'auto-resolved', count: 0 },
      { state: 'escalated', count: 2 },
      { state: 'closed', count: 1 },
    ]);
  });

  it('leaves out a state it does not know', () => {
    expect(stateCounts([incident('a', { state: 'archived' })]).map(counted => counted.count)).toEqual([0, 0, 0, 0]);
  });
});
