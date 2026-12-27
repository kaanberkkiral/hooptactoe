// UC-17 for administrators: find users, ban an account and see the bans.
import { api } from '../api.js';
import { h, mount, promptDialog, toast } from '../dom.js';

export async function usersSection(root) {
  const search = h('input', { class: 'input', type: 'search', placeholder: 'User name or e-mail', 'aria-label': 'Search users', maxlength: 256 });
  const users = h('div', { class: 'card table-wrap', style: 'margin-top:14px' });
  const bans = h('div', { class: 'card table-wrap', style: 'margin-top:14px' });
  let page = 1;
  let latest = 0;
  let timer = null;

  search.addEventListener('input', () => {
    clearTimeout(timer);
    timer = setTimeout(() => { page = 1; loadUsers().catch(e => toast(e.message, 'bad')); }, 250);
  });

  mount(root,
    h('h2', { style: 'margin-top:6px' }, 'Users'),
    h('p', { class: 'muted', style: 'margin:8px 0 14px;max-width:720px' },
      'A ban ends the user\'s sessions, deletes the account and refuses its e-mail address for new accounts. A running match counts as a loss.'),
    h('div', { style: 'max-width:360px' }, search),
    users,
    h('h3', { style: 'margin-top:28px' }, 'Banned accounts'),
    bans);

  async function loadUsers() {
    const request = ++latest;
    const data = await api.get(`/api/admin/users?page=${page}&q=${encodeURIComponent(search.value.trim())}`);
    if (request !== latest) return; // an older search answered late
    const move = step => () => { page += step; loadUsers().catch(e => toast(e.message, 'bad')); };
    mount(users, data.items.length === 0
      ? h('p', { class: 'loading' }, 'No user found.')
      : [
        h('table', {},
          h('thead', {}, h('tr', {}, ['User name', 'E-mail', 'Role', ''].map(t => h('th', {}, t)))),
          h('tbody', {}, data.items.map(u => h('tr', {},
            h('td', {}, u.userName),
            h('td', {}, u.email),
            h('td', {}, u.isAdmin ? 'Admin' : 'Player'),
            h('td', { style: 'text-align:right' }, u.isAdmin ? null
              : h('button', { class: 'btn danger small', onclick: () => ban(u), 'aria-label': `Ban ${u.userName}` }, 'Ban')))))),
        page > 1 || data.hasMore ? h('div', { class: 'actions', style: 'padding:12px' },
          h('button', { class: 'btn ghost small', disabled: page === 1, onclick: move(-1) }, 'Previous'),
          h('button', { class: 'btn ghost small', disabled: !data.hasMore, onclick: move(1) }, 'Next')) : null,
      ]);
  }

  async function loadBans() {
    const list = await api.get('/api/admin/bans?count=50');
    mount(bans, list.length === 0
      ? h('p', { class: 'loading' }, 'Nobody is banned.')
      : h('table', {},
        h('thead', {}, h('tr', {}, ['User name', 'Reason', 'Banned by', 'Date'].map(t => h('th', {}, t)))),
        h('tbody', {}, list.map(b => h('tr', {},
          h('td', {}, b.userName),
          h('td', { style: 'white-space:normal;max-width:360px' }, b.reason ?? '–'),
          h('td', {}, b.bannedBy),
          h('td', {}, new Date(b.bannedAt).toLocaleString('en-GB')))))));
  }

  async function ban(user) {
    const reason = await promptDialog(`Ban ${user.userName}?`,
      `The account is deleted and ${user.email} can never be used again. This cannot be undone.`,
      'Reason (optional, do not write personal data)', 200, 'Ban and delete');
    if (reason === null) return;
    try {
      await api.post('/api/admin/bans', { userName: user.userName, reason });
      toast(`${user.userName} was banned.`);
    } catch (e) {
      toast(e.message, 'bad');
    }
    await Promise.all([loadUsers(), loadBans()]);
  }

  await Promise.all([loadUsers(), loadBans()]);
  return () => clearTimeout(timer);
}
