import { renderHook, waitFor } from '@testing-library/react';
import { analystApi } from '../api/clients';
import { fakeApi } from '../testing/fakeApi';
import { detailOf, incident } from '../testing/incidents';
import { useOpenedIncident } from './useOpenedIncident';

type Answer = { body: unknown };

describe('the opened incident', () => {
  it('shows the detail asked for last when an earlier answer arrives after it', async () => {
    const waiting: ((answer: Answer) => void)[] = [];
    const api = analystApi(fakeApi(() => new Promise<Answer>(resolve => waiting.push(resolve))).fetch);
    const { result, rerender } = renderHook(({ listed }) => useOpenedIncident(api, 'contoso', 'a', listed), {
      initialProps: { listed: incident('a') },
    });
    await waitFor(() => expect(waiting).toHaveLength(1));

    // The list heard that the incident was escalated, so its detail is read again.
    rerender({ listed: incident('a', { state: 'escalated' }) });
    await waitFor(() => expect(waiting).toHaveLength(2));
    waiting[1]!({ body: detailOf(incident('a', { state: 'escalated' })) });
    await waitFor(() => expect(result.current).toMatchObject({ state: 'shown', detail: { incident: { state: 'escalated' } } }));
    waiting[0]!({ body: detailOf(incident('a')) });
    await new Promise(resolve => setTimeout(resolve, 20));

    expect(result.current).toMatchObject({ state: 'shown', detail: { incident: { state: 'escalated' } } });
  });
});
