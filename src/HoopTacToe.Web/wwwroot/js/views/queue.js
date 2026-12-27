// UC-05 Find Match (waiting), UC-06 Cancel Matchmaking.
import { go, refreshMe, session } from '../app.js';
import { h, mount, modeName, toast } from '../dom.js';
import * as hub from '../hub.js';
import * as store from '../match-store.js';

export function queueView(root, modeSlug) {
  const mode = modeName(modeSlug);
  const rating = session.me?.ratings.find(r => r.mode === mode)?.points ?? '–';
  const started = Date.now();
  let waited = 0;

  const clock = h('div', { class: 'clock', 'aria-live': 'off' }, '00:00');
  const cancel = h('button', { class: 'btn ghost', style: 'align-self:center;width:200px' }, 'Cancel');

  const tick = () => {
    const seconds = Math.max(waited, Math.floor((Date.now() - started) / 1000));
    clock.textContent = `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;
  };
  const timer = setInterval(tick, 500);
  const off = hub.on('QueueStatus', seconds => { waited = seconds; tick(); });

  // After a reload the old connection's queue entry is gone: join again (AlreadyQueued if it was not).
  hub.invoke('JoinQueue', mode).then(async result => {
    if (result === 'InMatch') {
      // The match was created while joining. MatchFound can arrive before JoinQueue's own answer, so the menu may
      // have sent us here after MatchFound had already shown the match: go (back) to it.
      if (store.match && store.match.phase !== 'Finished') {
        go(`/match/${store.match.matchId}`);
      } else {
        const me = await refreshMe();
        go(me?.activeMatchId ? `/match/${me.activeMatchId}` : '/menu');
      }
    } else if (result !== 'Queued' && result !== 'AlreadyQueued') {
      toast('Could not join the queue.', 'bad');
      go('/menu');
    }
  }).catch(e => toast(e.message, 'bad'));

  cancel.addEventListener('click', async () => {
    cancel.disabled = true;
    try {
      // false means a match was created at the same moment: it starts and the cancel is ignored (UC-06 2a).
      if (await hub.invoke('CancelQueue')) go('/menu');
    } catch (e) {
      toast(e.message, 'bad');
      cancel.disabled = false;
    }
  });

  mount(root, h('div', { class: 'card queue' },
    h('div', { class: 'spinner', 'aria-hidden': 'true' }, h('span', { class: 'ball' })),
    h('h2', {}, 'Searching for an opponent…'),
    h('div', { class: 'muted' }, 'Mode: ', h('b', { style: 'color:var(--accent2)' }, mode), ' · Your rating: ', h('b', { style: 'color:var(--text)' }, rating)),
    clock,
    h('div', { class: 'muted', style: 'font-size:14px' }, 'We look for an opponent with a similar rating. The search range widens over time.'),
    cancel));

  return () => {
    clearInterval(timer);
    off();
  };
}
