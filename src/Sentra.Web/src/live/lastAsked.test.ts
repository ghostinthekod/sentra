import { lastAsked } from './lastAsked';

describe('the last question asked', () => {
  it('is the only one whose answer counts', () => {
    const questions = lastAsked();

    const first = questions.ask();
    const second = questions.ask();

    expect([first(), second()]).toEqual([false, true]);
  });
});
