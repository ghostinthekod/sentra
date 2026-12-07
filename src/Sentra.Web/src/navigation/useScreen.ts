import { screenOf, type Screen } from './screens';
import { useHash } from './useHash';

/** The screen the address names, and how to go to another address. The address is read and written only here. */
export function useScreen(): { screen: Screen; go: (address: string) => void } {
  return {
    screen: screenOf(useHash()),
    go: address => {
      window.location.hash = address;
    },
  };
}
