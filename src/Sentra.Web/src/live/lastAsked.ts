/**
 * Tells whether an answer belongs to the last question asked. Each call to `ask` starts a question and returns a check
 * that stays true only until the next question is asked.
 */
export function lastAsked(): { ask: () => () => boolean } {
  let asked = 0;
  return {
    ask: () => {
      const mine = ++asked;
      return () => mine === asked;
    },
  };
}
