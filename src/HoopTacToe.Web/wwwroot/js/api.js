// REST client: same-origin cookie auth, the anti-forgery header on every state-changing call (PROJECT.md §8).

export class ApiError extends Error {
  constructor(status, problem) {
    super(problem?.detail || problem?.title || `Request failed (${status})`);
    this.status = status;
    this.problem = problem;
  }

  /** Validation errors by field, e.g. { userName: ['…'] }. */
  get fieldErrors() {
    return this.problem?.errors ?? {};
  }
}

let token = null;
let unauthorizedHandler = () => {};

/** Server clock minus local clock in ms, from the Date header; deadlines from the server are shown with it. */
export let serverOffset = 0;

export function onUnauthorized(handler) {
  unauthorizedHandler = handler;
}

/** The token is bound to the signed-in user: fetch a new one after login and logout. */
export async function refreshAntiforgery() {
  const response = await fetch('/api/auth/antiforgery', { credentials: 'same-origin' });
  const body = await response.json();
  token = body;
}

async function request(method, path, body) {
  const unsafe = method !== 'GET';
  if (unsafe && !token) await refreshAntiforgery();

  const headers = { Accept: 'application/json' };
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (unsafe) headers[token.headerName] = token.token;

  const response = await fetch(path, {
    method,
    headers,
    credentials: 'same-origin',
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  const date = response.headers.get('Date');
  if (date) serverOffset = new Date(date).getTime() - Date.now();

  if (response.status === 401 && !path.startsWith('/api/auth/')) {
    unauthorizedHandler();
  }

  const text = await response.text();
  const data = text ? JSON.parse(text) : null;
  if (!response.ok) throw new ApiError(response.status, data);
  return data;
}

export const api = {
  get: path => request('GET', path),
  post: (path, body) => request('POST', path, body ?? {}),
  del: path => request('DELETE', path),
};

/** Milliseconds left until a server deadline (ISO string). */
export function msUntil(deadline) {
  return new Date(deadline).getTime() - (Date.now() + serverOffset);
}
