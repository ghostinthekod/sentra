/** The longest wait between two tries to reach a hub, in milliseconds. */
export const retryPause = 3000;

/** How long to wait before trying a dropped connection again: a little longer each time, up to the pause. */
export const reconnectDelay = (previousTries: number) => Math.min(500 * 2 ** previousTries, retryPause);
