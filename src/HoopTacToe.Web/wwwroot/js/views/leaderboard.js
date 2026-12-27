// UC-13 View Leaderboard: one tab per mode, the caller's own row highlighted.
import { api } from '../api.js';
import { go, session } from '../app.js';
import { backgroundCredits } from '../credits.js';
import { h, mount } from '../dom.js';
import { rankBadge } from '../ranks.js';

export async function leaderboardView(root, modeSlug = 'easy', pageText) {
  const mode = modeSlug.charAt(0).toUpperCase() + modeSlug.slice(1);
  let page = Number(pageText) || 1;
  const body = h('div', { class: 'card table-wrap', style: 'margin-top:20px' }, h('p', { class: 'loading' }, 'Loading…'));

  const tabs = h('div', { class: 'tabs', role: 'tablist' }, ['Easy', 'Medium', 'Hard'].map(m =>
    h('button', { class: m === mode ? 'on' : '', role: 'tab', 'aria-selected': String(m === mode), onclick: () => go(`/leaderboard/${m.toLowerCase()}`) }, m)));

  mount(root,
    h('div', { class: 'head-row' }, h('div', {}, h('div', { class: 'label' }, 'Rankings'), h('h2', { style: 'margin-top:6px' }, 'Leaderboard')), tabs),
    body,
    backgroundCredits());

  async function load() {
    const data = await api.get(`/api/leaderboard/${modeSlug}?page=${page}`);
    const row = (entry, me) => h('tr', { class: me ? 'me' : '' },
      h('td', {}, entry.position <= 3 ? h('span', { class: `medal m${entry.position}`, 'aria-label': `Position ${entry.position}` }, entry.position) : entry.position),
      h('td', {}, h('a', { href: `#/profile/${encodeURIComponent(entry.userName)}` }, h('b', {}, entry.userName, me ? ' (you)' : ''))),
      h('td', {}, rankBadge(entry.rating.rank, entry.rating.stars)),
      h('td', {}, h('b', {}, entry.rating.points)),
      h('td', {}, entry.rating.wins), h('td', {}, entry.rating.draws), h('td', {}, entry.rating.losses),
      h('td', {}, winRate(entry.rating)));

    const items = data.entries.items;
    const mine = data.me;
    const meOnPage = mine && items.some(e => e.position === mine.position);
    const rows = items.map(e => row(e, e.userName === session.me?.userName));
    if (mine && !meOnPage) {
      rows.push(h('tr', {}, h('td', { colspan: 8, class: 'muted' }, '…')), row(mine, true));
    }

    mount(body,
      items.length === 0
        ? h('p', { class: 'loading' }, `Nobody has finished a ${mode} match yet.`)
        : h('table', {},
          h('thead', {}, h('tr', {}, ['#', 'Player', 'Rank', 'Rating', 'Wins', 'Draws', 'Losses', 'Win rate'].map(t => h('th', {}, t)))),
          h('tbody', {}, rows)),
      mine ? null : h('p', { class: 'muted', style: 'padding:12px 16px' }, `You are not ranked in ${mode} yet — finish a match to appear here.`),
      h('div', { class: 'pager' },
        h('button', { class: 'btn ghost', disabled: page === 1, onclick: () => { page--; load(); } }, '← Previous'),
        h('span', { class: 'muted' }, `Page ${page}`),
        h('button', { class: 'btn ghost', disabled: !data.entries.hasMore, onclick: () => { page++; load(); } }, 'Next →')));
  }

  await load();
}

export function winRate(rating) {
  const games = rating.wins + rating.draws + rating.losses;
  return games ? `${Math.round(rating.wins * 100 / games)}%` : '–';
}
