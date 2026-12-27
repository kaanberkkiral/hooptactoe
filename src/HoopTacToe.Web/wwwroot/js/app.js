// Single-page client: hash routes (#/login, #/menu, #/match/12, …), session handling and the top bar.
import { api, onUnauthorized, refreshAntiforgery } from './api.js';
import { h, mount, toast } from './dom.js';
import * as hub from './hub.js';
import * as store from './match-store.js';
import { loginView, registerView } from './views/auth.js';
import { menuView } from './views/menu.js';
import { queueView } from './views/queue.js';
import { matchView } from './views/match.js';
import { leaderboardView } from './views/leaderboard.js';
import { profileView } from './views/profile.js';
import { adminView } from './views/admin.js';
import { forgotPasswordView, resetPasswordView } from './views/password.js';

/** The signed-in user (GET /api/me) or null. */
export const session = { me: null };

const routes = [
  { path: /^\/login$/, view: loginView, guest: true, backdrop: 'strong' },
  { path: /^\/register$/, view: registerView, guest: true, backdrop: 'strong' },
  { path: /^\/forgot-password$/, view: forgotPasswordView, guest: true, backdrop: 'strong' },
  // Also for signed-in users: the e-mailed link must work in a browser that still has a session.
  { path: /^\/reset-password(?:\/(\d+)\/([\w-]+))?$/, view: resetPasswordView, open: true, backdrop: 'strong' },
  { path: /^\/menu$/, view: menuView, nav: 'play', backdrop: 'soft' },
  { path: /^\/queue\/(easy|medium|hard)$/, view: queueView },
  { path: /^\/match\/(\d+)$/, view: matchView },
  { path: /^\/leaderboard(?:\/(easy|medium|hard))?$/, view: leaderboardView, nav: 'leaderboard', backdrop: 'soft' },
  { path: /^\/profile(?:\/([^/]+))?$/, view: profileView, nav: 'profile', backdrop: 'soft' },
  { path: /^\/admin$/, view: adminView, nav: 'admin', admin: true },
];

const view = document.getElementById('view');
let cleanup = null;

export function go(path) {
  if (location.hash === `#${path}`) render();
  else location.hash = path;
}

export async function refreshMe() {
  try {
    session.me = await api.get('/api/me');
  } catch {
    session.me = null;
  }
  return session.me;
}

export async function signedIn() {
  await refreshAntiforgery();
  await refreshMe();
  await hub.connect();
}

export async function signOut() {
  await hub.disconnect();
  store.clear();
  try {
    await api.post('/api/auth/logout');
  } catch {
    // already signed out
  }
  session.me = null;
  await refreshAntiforgery();
  go('/login');
}

async function render() {
  const path = location.hash.replace(/^#/, '') || (session.me ? '/menu' : '/login');
  const route = routes.find(r => r.path.test(path));
  if (!route) {
    go(session.me ? '/menu' : '/login');
    return;
  }

  if (!route.guest && !route.open && !session.me) {
    go('/login');
    return;
  }

  if (route.admin && !session.me?.isAdmin) {
    go('/menu');
    return;
  }

  if (route.guest && session.me) {
    go('/menu');
    return;
  }

  cleanup?.();
  cleanup = null;
  renderTopbar(route);
  // Background picture of the stars (css: body[data-backdrop]); on the sign-in screens, menu, leaderboard and profile.
  document.body.dataset.backdrop = route.backdrop ?? 'none';
  const params = path.match(route.path).slice(1);
  try {
    cleanup = await route.view(view, ...params) ?? null;
  } catch (error) {
    mount(view, h('p', { class: 'loading' }, error.message || 'Something went wrong.'));
  }
}

function renderTopbar(route) {
  const bar = document.getElementById('topbar');
  const bare = Boolean(route.guest || route.open);
  if (bare || /^\/(match|queue)/.test(location.hash.slice(1))) {
    bar.hidden = bare;
    if (!bare) {
      mount(bar, logo(), h('nav', { class: 'nav' }, user()));
    }
    return;
  }

  bar.hidden = false;
  const link = (name, href, label) => h('a', { href, class: route.nav === name ? 'on' : '' }, label);
  mount(bar,
    logo(),
    h('nav', { class: 'nav', 'aria-label': 'Main' },
      link('play', '#/menu', 'Play'),
      link('leaderboard', '#/leaderboard', 'Leaderboard'),
      link('profile', '#/profile', 'Profile'),
      session.me?.isAdmin ? link('admin', '#/admin', 'Admin') : null,
      user(),
      h('button', { class: 'linkbtn', onclick: signOut }, 'Log out')));
}

const logo = () => h('a', { class: 'logo', href: '#/menu' }, h('span', { class: 'ball' }), h('span', {}, 'Hoop', h('b', {}, 'Tac'), 'Toe'));

function user() {
  const name = session.me?.userName ?? '';
  return h('span', { class: 'user' }, h('span', { class: 'avatar', 'aria-hidden': 'true' }, name.slice(0, 2)), h('span', {}, name));
}

// A new match can start from the queue or the result screen; show it wherever the player is.
store.subscribe(event => {
  if (event === 'found' && store.match && !location.hash.startsWith(`#/match/${store.match.matchId}`)) {
    go(`/match/${store.match.matchId}`);
  }
});

hub.on('connection', state => {
  if (state === 'closed' && session.me) toast('Connection lost. Reload the page to continue.', 'bad');
});

onUnauthorized(() => {
  if (!session.me) return;
  session.me = null;
  hub.disconnect();
  toast('Your session has ended. Please log in again.', 'bad');
  go('/login');
});

window.addEventListener('hashchange', render);

async function start() {
  await refreshMe();
  if (session.me) {
    await refreshAntiforgery();
    await hub.connect();
    // A reload during a match goes straight back to it (the server keeps it for 30 s); a reset link comes first.
    if (session.me.activeMatchId && !location.hash.startsWith('#/reset-password')) {
      go(`/match/${session.me.activeMatchId}`);
      return;
    }
  }

  render();
}

start();
