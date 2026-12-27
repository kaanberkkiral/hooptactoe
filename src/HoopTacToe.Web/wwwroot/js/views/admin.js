// For administrators: users and bans (UC-17), the current-season sync and its log (UC-15).
import { api } from '../api.js';
import { h, mount, toast } from '../dom.js';
import { usersSection } from './admin-users.js';

const STATUS = { Running: 'd', Succeeded: 'w', Failed: 'l' };

export async function adminView(root) {
  const button = h('button', { class: 'btn primary', onclick: start }, 'Run sync now');
  const state = h('span', { class: 'muted' });
  const table = h('div', { class: 'card table-wrap', style: 'margin-top:20px' });
  const users = h('section');
  let timer = null;

  mount(root,
    h('div', { class: 'label' }, 'Administration'),
    users,
    h('h2', { style: 'margin-top:36px' }, 'Current-season data'),
    h('p', { class: 'muted', style: 'margin-top:8px;max-width:720px' },
      'The sync pulls today\'s rosters (BALLDONTLIE or the nba_api CSV), adds new stints and new players in one transaction and reloads the player index. Running matches keep the data they started with. It also runs every day by itself.'),
    h('div', { style: 'display:flex;gap:16px;align-items:center;margin-top:18px' }, button, state),
    table);

  async function start() {
    button.disabled = true;
    try {
      await api.post('/api/admin/sync');
      toast('Sync started.');
    } catch (e) {
      toast(e.message, 'bad');
    }
    await load();
  }

  async function load() {
    const data = await api.get('/api/admin/sync-logs?count=20');
    button.disabled = data.running;
    state.textContent = data.running ? 'A sync is running… (the free API tier allows 5 requests per minute)' : '';
    mount(table, data.logs.length === 0
      ? h('p', { class: 'loading' }, 'No sync has run yet.')
      : h('table', {},
        h('thead', {}, h('tr', {}, ['Started', 'Trigger', 'Status', 'Duration', 'Players updated', 'Stints added', 'Error'].map(t => h('th', {}, t)))),
        h('tbody', {}, data.logs.map(log => h('tr', {},
          h('td', {}, new Date(log.startedAt).toLocaleString('en-GB')),
          h('td', {}, log.trigger),
          h('td', { class: STATUS[log.status] }, log.status),
          h('td', {}, log.finishedAt ? `${Math.round((new Date(log.finishedAt) - new Date(log.startedAt)) / 1000)} s` : '–'),
          h('td', {}, log.playersUpdated),
          h('td', {}, log.stintsAdded),
          h('td', { style: 'white-space:normal;max-width:360px' }, log.error ?? ''))))));

    clearTimeout(timer);
    if (data.running) timer = setTimeout(load, 5000);
  }

  const [stopUsers] = await Promise.all([usersSection(users), load()]);
  return () => {
    stopUsers();
    clearTimeout(timer);
  };
}
