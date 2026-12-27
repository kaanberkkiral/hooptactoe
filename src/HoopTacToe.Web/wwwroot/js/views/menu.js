// UC-04 Select Difficulty Mode, UC-05 Find Match.
import { go, refreshMe, session } from '../app.js';
import { api } from '../api.js';
import { backgroundCredits } from '../credits.js';
import { h, mount, svg, toast } from '../dom.js';
import * as hub from '../hub.js';
import * as store from '../match-store.js';
import { rankBadge } from '../ranks.js';

export const MODES = {
  Easy: { title: 'Face the photo', rules: ['Player photos on the grid', '4 options, one correct answer', '10 seconds per question', 'A wrong answer locks you out'] },
  Medium: { title: 'Know your rosters', rules: ['No photos on the grid', '5 options, one correct answer', '10 seconds per question', 'A wrong answer locks you out'] },
  Hard: { title: 'Type it out', rules: ['No photos, no options', 'Type the name — typos are corrected', 'Any valid player is accepted', '20 seconds per question, 2 s penalty when wrong'] },
};

// Line icons (24 x 24, stroke = currentColor): a photo, a roster list, a keyboard.
const ICONS = {
  Easy: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="3"/><circle cx="12" cy="10" r="3"/><path d="M6.5 19c1.2-3 3.2-4.5 5.5-4.5s4.3 1.5 5.5 4.5"/></svg>',
  Medium: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"><path d="M9 6h11M9 12h11M9 18h11"/><circle cx="4.5" cy="6" r="1.3"/><circle cx="4.5" cy="12" r="1.3"/><circle cx="4.5" cy="18" r="1.3"/></svg>',
  Hard: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="2.5" y="6" width="19" height="12" rx="2.5"/><path d="M6 10h.01M9.5 10h.01M13 10h.01M16.5 10h.01M8 14.5h8"/></svg>',
};

let selected = 'Medium';

/** Joins the queue of a mode and shows the matchmaking screen. Shared with "Play again". */
export async function findMatch(mode) {
  const result = await hub.invoke('JoinQueue', mode);
  switch (result) {
    case 'Queued':
    case 'AlreadyQueued':
      // An opponent may have been found already: MatchFound can arrive before this answer.
      if (!store.match || store.match.phase === 'Finished') go(`/queue/${mode.toLowerCase()}`);
      break;
    case 'InMatch': {
      const me = await refreshMe();
      if (me?.activeMatchId) go(`/match/${me.activeMatchId}`);
      break;
    }
    case 'NoPlayerData':
      toast('The game has no player data yet. Ask an administrator to import it.', 'bad');
      break;
    case 'ServerBusy':
      toast('The server is full right now. Please try again in a minute.', 'bad');
      break;
  }
}

/** Points a result brings, from the server's configuration (the same in every mode). */
function ratingRules(rules) {
  if (!rules) return null;
  const item = (tone, label, value, note) => h('div', { class: `rule ${tone}` },
    h('b', {}, value), h('span', {}, label), note ? h('small', {}, note) : null);
  return h('section', { class: 'card rating-rules', 'aria-label': 'Rating points' },
    h('div', { class: 'label' }, 'Rating points · every mode'),
    h('div', { class: 'rules-row' },
      item('win', 'Win', `+${rules.winPoints}`),
      item('draw', 'Draw', `+${rules.drawPoints}`),
      item('loss', 'Loss', `−${rules.lossPoints}`, `only above ${rules.threshold} · never drops below ${rules.threshold}`)));
}

export async function menuView(root) {
  const [me, rules] = await Promise.all([refreshMe(), api.get('/api/rules/rating').catch(() => null)]);
  const ratings = Object.fromEntries((me?.ratings ?? []).map(r => [r.mode, r]));

  const button = h('button', { class: 'btn primary wide' });
  const cards = Object.entries(MODES).map(([mode, info]) => {
    const rating = ratings[mode];
    const games = rating ? rating.wins + rating.draws + rating.losses : 0;
    const card = h('button', { class: `card mode ${mode.toLowerCase()}`, type: 'button', 'aria-pressed': 'false', onclick: () => select(mode) },
      h('div', { class: 'mode-head' },
        h('span', { class: `tag ${mode.toLowerCase()}` }, mode.toUpperCase()),
        h('span', { class: 'mode-icon', 'aria-hidden': 'true' }, svg(ICONS[mode]))),
      h('h3', {}, info.title),
      h('ul', {}, info.rules.map(rule => h('li', {}, rule))),
      h('div', { class: 'rp' },
        h('div', {}, h('div', { class: 'label' }, 'Rating'), h('b', {}, rating?.points ?? '–')),
        h('div', { style: 'text-align:right' },
          rating ? rankBadge(rating.rank, rating.stars) : null,
          h('div', { class: 'muted', style: 'font-size:13px;margin-top:4px' },
            games ? `${rating.wins}W · ${rating.draws}D · ${rating.losses}L` : 'No matches yet'))));
    card.dataset.mode = mode;
    return card;
  });

  function select(mode) {
    selected = mode;
    for (const card of cards) {
      card.classList.toggle('sel', card.dataset.mode === mode);
      card.setAttribute('aria-pressed', String(card.dataset.mode === mode));
    }
    button.textContent = `Find Match · ${mode}`;
  }

  button.addEventListener('click', async () => {
    button.disabled = true;
    try {
      await findMatch(selected);
    } catch (e) {
      toast(e.message || 'Could not join the queue.', 'bad');
    } finally {
      button.disabled = false;
    }
  });

  select(selected);
  mount(root,
    h('div', { class: 'label' }, 'Choose a difficulty'),
    h('h2', { style: 'margin-top:6px' }, `Ready for a match, ${session.me?.userName ?? ''}?`),
    h('div', { class: 'modes' }, cards),
    h('div', { class: 'actions sticky' }, button),
    ratingRules(rules),
    backgroundCredits());
}
