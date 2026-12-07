import { useState } from 'react';
import type { Decision, DecisionAnswer } from './decide';

/** Where an analyst's decision on one action stands in this browser. */
export type DecisionState = 'ready' | 'sending' | DecisionAnswer;

type Send = (actionId: string, decision: Decision) => Promise<DecisionAnswer>;

/** Keeps, per held action, whether a decision is being sent, was sent, was refused or went unanswered. */
export function useDecisions(send: Send) {
  const [states, setStates] = useState<ReadonlyMap<string, DecisionState>>(new Map());
  const set = (actionId: string, state: DecisionState) => setStates(current => new Map(current).set(actionId, state));

  const decideOn = async (actionId: string, decision: Decision) => {
    set(actionId, 'sending');
    set(actionId, await send(actionId, decision));
  };

  return { stateOf: (actionId: string): DecisionState => states.get(actionId) ?? 'ready', decideOn };
}
