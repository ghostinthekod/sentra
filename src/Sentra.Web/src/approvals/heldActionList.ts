import type { components } from '../api/generated/analyst';

/** A held response action as the Analyst API lists it and as its hub tells of it. */
export type HeldAction = components['schemas']['HeldActionResponse'];

// A held action only moves on: from awaiting approval to decided, and to expired, which stands over a decision.
const progress: Record<HeldAction['status'], number> = { 'awaiting-approval': 0, approved: 1, rejected: 1, expired: 2 };

/**
 * The list with a changed action in it: in the place of the row with its id, or at the end when it is new,
 * as the longest-waiting come first. A change can arrive after a later one, so a row further on stays.
 */
export function withChangedAction(list: readonly HeldAction[], changed: HeldAction): HeldAction[] {
  const replaced = (listed: HeldAction) =>
    listed.id === changed.id && progress[listed.status] <= progress[changed.status] ? changed : listed;
  return list.some(listed => listed.id === changed.id) ? list.map(replaced) : [...list, changed];
}

/** The time left until the deadline, in whole seconds, never below zero. */
export const secondsLeft = (deadline: string, now: Date) => Math.max(0, Math.ceil((Date.parse(deadline) - now.getTime()) / 1000));

/** Seconds as minutes and seconds: 900 is "15:00". */
export const asMinutes = (seconds: number) => `${String(Math.floor(seconds / 60))}:${String(seconds % 60).padStart(2, '0')}`;
