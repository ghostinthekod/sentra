/** An instant as the time of day in the browser's own time zone and format. */
export const timeOfDay = (instant: string) => new Date(instant).toLocaleTimeString();
