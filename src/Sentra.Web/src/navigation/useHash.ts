import { useEffect, useState } from 'react';

/** The part of the address after "#", which says what the app shows. Follows the address as it changes. */
export function useHash(): string {
  const [hash, setHash] = useState(window.location.hash);

  useEffect(() => {
    const follow = () => setHash(window.location.hash);
    window.addEventListener('hashchange', follow);
    return () => window.removeEventListener('hashchange', follow);
  }, []);

  return hash;
}
