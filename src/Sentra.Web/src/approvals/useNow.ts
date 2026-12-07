import { useEffect, useState } from 'react';
import type { Services } from '../services';

/** The time now, moving on once a second while the component is on screen. */
export function useNow({ now, everySecond }: Pick<Services, 'now' | 'everySecond'>): Date {
  const [current, setCurrent] = useState(now);

  useEffect(() => everySecond(() => setCurrent(now())), [now, everySecond]);

  return current;
}
