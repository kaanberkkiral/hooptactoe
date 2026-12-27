// UC-14 View Profile and History; deleting the own account (KVKK).
import { api, ApiError } from '../api.js';
import { refreshMe, session, signOut } from '../app.js';
import { backgroundCredits } from '../credits.js';
import { confirmDialog, formatDate, h, mount, toast } from '../dom.js';
import { rankBadge } from '../ranks.js';

/** A thin bar split into wins, draws and losses (nothing when the mode has no games). */
function resultBar(r) {
  const games = r.wins + r.draws + r.losses;
  if (!games) return null;
  const part = (n, cls) => n ? h('i', { class: cls, style: `flex:${n}` }) : null;
  return h('div', { class: 'wdl', title: `${r.wins} wins, ${r.draws} draws, ${r.losses} losses`, 'aria-hidden': 'true' },
    part(r.wins, 'w'), part(r.draws, 'd'), part(r.losses, 'l'));
}

export async function profileView(root, encodedName) {
  const own = !encodedName || decodeURIComponent(encodedName).toLowerCase() === session.me?.userName.toLowerCase();
  const userName = own ? session.me.userName : decodeURIComponent(encodedName);
  const me = own ? await refreshMe() : null;
  // Other players: public profile (ratings and ranks, no e-mail).
  const profile = own ? me : await api.get(`/api/profile/${encodeURIComponent(userName)}`).catch(() => null);
  let page = 1;

  const history = h('div', { class: 'card table-wrap' }, h('p', { class: 'loading' }, 'Loading…'));
  const side = h('div', { style: 'display:flex;flex-direction:column;gap:16px' },
    h('div', { class: 'card', style: 'padding:24px;display:flex;gap:16px;align-items:center' },
      h('div', { class: 'avatar big' }, userName.slice(0, 2)),
      h('div', {}, h('b', { style: 'font-size:20px' }, userName), own ? h('div', { class: 'muted', style: 'font-size:13px' }, me?.email ?? '') : null)),
    (profile?.ratings ?? []).map(r => h('div', { class: 'card stat' },
      h('div', {}, h('span', { class: 'label' }, `${r.mode} rating`), h('div', {}, h('b', {}, r.points))),
      h('div', { style: 'text-align:right' }, rankBadge(r.rank, r.stars),
        h('div', { class: 'muted', style: 'font-size:13px;margin-top:4px' }, `${r.wins}W · ${r.draws}D · ${r.losses}L`)),
      resultBar(r))),
    own ? h('button', { class: 'btn danger', onclick: deleteAccount }, 'Delete account') : null);

  mount(root, h('div', { class: 'label' }, own ? 'Your profile' : 'Player'), h('h2', { style: 'margin-top:6px' }, userName),
    h('div', { class: 'profile' }, side, history),
    backgroundCredits());

  async function load() {
    let data;
    try {
      data = await api.get(`/api/profile/${encodeURIComponent(userName)}/matches?page=${page}`);
    } catch (e) {
      mount(history, h('p', { class: 'loading' }, e instanceof ApiError && e.status === 404 ? 'This player does not exist.' : e.message));
      return;
    }

    const result = { Win: ['Win', 'w'], Loss: ['Loss', 'l'], Draw: ['Draw', 'd'] };
    const reason = { Forfeit: ' (forfeit)', EarlyDraw: ' (early)' };
    mount(history,
      h('div', { style: 'padding:20px 20px 6px' }, h('div', { class: 'label' }, 'Recent matches')),
      data.items.length === 0
        ? h('p', { class: 'loading' }, 'No matches yet.')
        : h('table', {},
          h('thead', {}, h('tr', {}, ['Date', 'Mode', 'Opponent', 'Result', 'Rating change'].map(t => h('th', {}, t)))),
          h('tbody', {}, data.items.map(item => {
            const [text, cls] = result[item.result] ?? [item.status, 'd'];
            const change = item.ratingAfter === null ? null : item.ratingAfter - item.ratingBefore;
            return h('tr', {},
              h('td', {}, formatDate(item.startedAt)),
              h('td', {}, item.mode),
              h('td', {}, item.opponentName === 'Deleted player'
                ? h('span', { class: 'muted' }, item.opponentName)
                : h('a', { href: `#/profile/${encodeURIComponent(item.opponentName)}` }, item.opponentName)),
              h('td', { class: cls }, text, reason[item.endReason] ?? ''),
              h('td', { class: change > 0 ? 'w' : change < 0 ? 'l' : 'd' }, change === null ? '–' : change > 0 ? `+${change}` : String(change)));
          }))),
      h('div', { class: 'pager' },
        h('button', { class: 'btn ghost', disabled: page === 1, onclick: () => { page--; load(); } }, '← Newer'),
        h('span', { class: 'muted' }, `Page ${page}`),
        h('button', { class: 'btn ghost', disabled: !data.hasMore, onclick: () => { page++; load(); } }, 'Older →')));
  }

  async function deleteAccount() {
    const ok = await confirmDialog('Delete your account?',
      'Your user name, e-mail and password are removed and your ratings deleted. Past matches stay for your opponents as "Deleted player". This cannot be undone.',
      'Delete account');
    if (!ok) return;
    try {
      await api.del('/api/me');
      toast('Your account was deleted.');
      await signOut();
    } catch (e) {
      toast(e.message, 'bad');
    }
  }

  await load();
}
