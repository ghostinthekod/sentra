/** One call a test's fake API received. */
export type Call = { method: string; path: string; body: unknown };

type Answer = { status?: number; body?: unknown };

/**
 * Stands in for the network: remembers every call and answers with what the test decided.
 * The real client runs on top of it, so addresses and bodies are the ones a server would see.
 */
export function fakeApi(answer: (call: Call) => Answer | Promise<Answer>) {
  const calls: Call[] = [];

  const fetch = async (request: Request): Promise<Response> => {
    const text = await request.text();
    const call = { method: request.method, path: new URL(request.url).pathname, body: text ? (JSON.parse(text) as unknown) : undefined };
    calls.push(call);
    const { status = 200, body } = await answer(call);
    return new Response(body === undefined ? null : JSON.stringify(body), {
      status,
      headers: { 'Content-Type': 'application/json' },
    });
  };

  return { calls, fetch };
}
