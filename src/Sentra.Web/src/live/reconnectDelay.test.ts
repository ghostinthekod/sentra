import { reconnectDelay } from './reconnectDelay';

describe('the wait before trying a dropped connection again', () => {
  it('starts short and doubles with every try', () => {
    expect([0, 1, 2].map(tries => reconnectDelay(tries))).toEqual([500, 1000, 2000]);
  });

  it('never grows past the pause, however long the connection stays away', () => {
    expect([3, 4, 50].map(tries => reconnectDelay(tries))).toEqual([3000, 3000, 3000]);
  });
});
