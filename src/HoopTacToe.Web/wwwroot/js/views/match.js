// UC-07 Play Match, UC-09 Answer Cell Question, UC-10 Leave Match, UC-11 View Match Result.
// Everything shown here comes from the server (match-store.js); the client only sends picks and answers.
import { api, msUntil } from '../api.js';
import { go } from '../app.js';
import { confetti, confirmDialog, h, mount, toast } from '../dom.js';
import * as hub from '../hub.js';
import * as store from '../match-store.js';
import { rankBadge } from '../ranks.js';
import { findMatch } from './menu.js';

const KEYS = ['A', 'B', 'C', 'D', 'E'];

export async function matchView(root, matchIdText) {
  const matchId = Number(matchIdText);
  mount(root, h('p', { class: 'loading' }, 'Joining the match…'));

  if (store.match?.matchId !== matchId) {
    // Reload or reconnect: the server answers with StateSync if the match still runs.
    if (!await store.rejoin(matchId)) {
      toast('This match is over.');
      go('/menu');
      return null;
    }
  }

  const ui = createLayout(root, matchId);
  const off = store.subscribe(event => {
    if (store.match?.matchId === matchId) ui.update(event);
  });
  if (store.match?.matchId === matchId) ui.update('sync');

  const timer = setInterval(() => ui.tick(), 200);
  const keys = event => ui.key(event);
  document.addEventListener('keydown', keys);

  return () => {
    off();
    clearInterval(timer);
    document.removeEventListener('keydown', keys);
  };
}

function createLayout(root, matchId) {
  const playersBar = h('div', { class: 'players' });
  const board = h('div', { class: 'board', role: 'grid', 'aria-label': 'Board' });
  const credits = h('details', { class: 'credits', hidden: true });
  const rules = h('p', { class: 'mode-rules', 'aria-label': 'Rules' });
  const panel = h('section', { class: 'card panel', 'aria-live': 'polite' });
  mount(root, playersBar, h('div', { class: 'match' }, h('div', {}, board, rules, credits), panel));

  let panelKey = null;
  let timers = [];
  let suggestions = [];
  let selectedSuggestion = -1;
  let searchTimer = null;
  let searchToken = 0;
  let opponentBanner = null;

  const m = () => store.match;
  const myId = () => store.myUserId();
  const teams = () => ({ rows: m().rows, cols: m().columns });

  function update(event) {
    if (!m()) return;
    renderPlayers();
    renderBoard(event === 'resolved' ? m().lastResolved : null);
    renderCredits();
    renderRules();
    renderPanel(event);
  }

  // The rules of the mode stay visible during the whole match (RAD NFR-U2); times come from the server's settings.
  function renderRules() {
    const { mode, timings } = m();
    const answer = `${timings.answerSeconds} s per question`;
    const byMode = {
      Easy: ['Who is in the photo? Pick one of the options', answer, 'A wrong answer locks you out'],
      Medium: ['Pick the player who played for both teams', answer, 'A wrong answer locks you out'],
      Hard: ['Type any player who played for both teams', 'Small typos are corrected', answer, `${timings.penaltySeconds} s penalty when wrong`],
    };
    rules.textContent = [...(byMode[mode] ?? []), 'First correct answer claims the cell', 'Three in a row wins'].join(' · ');
  }

  // ---------- players bar ----------
  function renderPlayers() {
    const match = m();
    const me = match.players.find(p => p.mark === match.you);
    const other = store.opponent();
    const cells = mark => match.cells.filter(c => c.claimedBy === mark).length;
    const player = (p, right) => h('div', { class: `pl ${right ? 'right' : ''} ${match.pickerUserId === p.userId && match.phase === 'Picking' ? 'turn' : ''}` },
      h('div', { class: `mark ${p.mark.toLowerCase()}`, 'aria-label': `mark ${p.mark}` }, p.mark),
      h('div', {},
        h('b', {}, p.userName, p === me ? ' (you)' : ''),
        h('small', {}, p.connected ? `Rating ${p.rating} · ${cells(p.mark)} cell${cells(p.mark) === 1 ? '' : 's'}` : h('span', { class: 'offline' }, 'Disconnected'))));

    const resolved = match.cells.filter(c => c.state === 'Claimed' || c.state === 'Neutral').length;
    const leave = match.phase === 'Finished' ? null : h('button', { class: 'linkbtn', style: 'font-size:13px;margin-top:4px', onclick: leaveMatch }, 'Leave match');
    mount(playersBar,
      player(match.you === 'X' ? me : other, false),
      h('div', { class: 'match-center' },
        h('span', { class: `tag ${match.mode.toLowerCase()}` }, `${match.mode.toUpperCase()} · RANKED`),
        h('div', { class: 'sub' }, `Cell ${resolved} / 9`),
        leave),
      player(match.you === 'X' ? other : me, true));
  }

  async function leaveMatch() {
    if (await confirmDialog('Leave the match?', 'Leaving counts as a loss. Your opponent wins the match.', 'Leave match')) {
      await hub.invoke('LeaveMatch', matchId);
    }
  }

  // ---------- board ----------
  function renderBoard(fresh) {
    const match = m();
    const { rows, cols } = teams();
    const myPick = match.phase === 'Picking' && match.pickerUserId === myId();
    const winning = new Set((match.finished?.winningLine ?? []).map(c => `${c.row}-${c.col}`));
    const header = team => h('div', { class: 'th', role: 'columnheader' }, h('b', {}, team.code), team.name);

    const cells = [];
    cells.push(h('div', { class: 'th corner' }));
    cols.forEach(team => cells.push(header(team)));
    rows.forEach((rowTeam, row) => {
      cells.push(h('div', { class: 'th', role: 'rowheader' }, h('b', {}, rowTeam.code), rowTeam.name));
      cols.forEach((colTeam, col) => cells.push(cellButton(match.cells.find(c => c.row === row && c.col === col), rowTeam, colTeam, myPick, winning, fresh)));
    });
    mount(board, cells);
  }

  function cellButton(cell, rowTeam, colTeam, myPick, winning, fresh) {
    const match = m();
    const open = match.question && match.question.row === cell.row && match.question.col === cell.col;
    const pickable = myPick && cell.state === 'Unopened';
    const classes = ['cell'];
    if (cell.state === 'Claimed') classes.push(cell.claimedBy.toLowerCase());
    if (cell.state === 'Neutral') classes.push('neutral');
    if (open) classes.push('active');
    if (pickable) classes.push('pickable');
    if (winning.has(`${cell.row}-${cell.col}`)) classes.push('win');
    if (fresh && fresh.row === cell.row && fresh.col === cell.col) classes.push('fresh');

    const label = `${rowTeam.name} and ${colTeam.name}: ${cell.state === 'Claimed' ? `claimed by ${cell.claimedBy}` : cell.state.toLowerCase()}`;
    const button = h('button', {
      class: classes.join(' '), type: 'button', role: 'gridcell', 'aria-label': label,
      disabled: !pickable, onclick: () => pick(cell),
    });

    if (cell.photo) {
      // The alt text must not name the player: guessing the face is the Easy question.
      const img = h('img', { src: cell.photo.url, alt: 'Mystery player', loading: 'lazy', draggable: 'false' });
      if (cell.photo.author) img.title = `Photo: ${cell.photo.author} · ${cell.photo.license}`;
      // No initials or name here either: the placeholder must not give the answer away.
      img.addEventListener('error', () => img.replaceWith(h('span', { class: 'photo-missing' }, 'Photo unavailable')), { once: true });
      button.append(img);
    }

    if (cell.state === 'Claimed') button.append(h('span', { class: 'glyph' }, cell.claimedBy));
    if (cell.state === 'Neutral') button.append(h('span', { class: 'glyph' }, 'NO ANSWER'));
    if (cell.answer) button.append(h('span', { class: 'who' }, cell.answer));
    return button;
  }

  async function pick(cell) {
    try {
      await hub.invoke('PickCell', matchId, m().nextQuestionSeq, cell.row, cell.col);
    } catch (e) {
      toast(e.message, 'bad');
    }
  }

  // Wikimedia Commons licenses require attribution next to the photos.
  function renderCredits() {
    const withCredit = m().cells.filter(c => c.photo?.author);
    credits.hidden = withCredit.length === 0;
    if (credits.hidden) return;
    const { rows, cols } = teams();
    mount(credits,
      h('summary', {}, `Photo credits (${withCredit.length} from Wikimedia Commons)`),
      h('ul', {}, withCredit.map(c => h('li', {},
        `${rows[c.row].code} × ${cols[c.col].code}: ${c.photo.author}, `,
        c.photo.licenseUrl ? h('a', { href: c.photo.licenseUrl, target: '_blank', rel: 'noopener' }, c.photo.license) : c.photo.license,
        c.photo.sourceUrl ? [' · ', h('a', { href: c.photo.sourceUrl, target: '_blank', rel: 'noopener' }, 'source')] : null))));
  }

  // ---------- side panel ----------
  function renderPanel(event) {
    const match = m();
    const key = `${match.phase}:${match.question?.questionSeq ?? ''}:${match.pickerUserId}:${match.phaseDeadline ?? ''}`;
    if (key === panelKey && match.phase === 'QuestionOpen') {
      refreshQuestion();
      return;
    }

    if (key === panelKey && event !== 'opponent' && event !== 'sync') return;
    panelKey = key;
    timers = [];
    panel.className = 'card panel';

    switch (match.phase) {
      case 'Countdown': return countdownPanel();
      case 'CoinFlip': return coinPanel();
      case 'Picking': return pickingPanel();
      case 'QuestionOpen': return questionPanel();
      case 'WaitingForReconnect': return waitingPanel();
      case 'Resolving': return match.opponentGoneUntil ? waitingPanel() : mount(panel, lastResult(), h('p', { class: 'muted' }, 'Next pick coming…'));
      case 'Finished': return match.finished ? resultPanel() : mount(panel, h('p', { class: 'loading' }, 'Saving the result…'));
    }
  }

  function timerBar(deadline, totalSeconds) {
    const bar = h('i');
    const secs = h('div', { class: 'secs' });
    timers.push({ deadline, total: totalSeconds * 1000, bar, secs });
    return h('div', { class: 'timer', role: 'timer' }, h('div', { class: 'bar' }, bar), secs);
  }

  function countdownPanel() {
    panel.classList.add('centered');
    const number = h('div', { class: 'bigcount' });
    timers.push({ deadline: m().phaseDeadline, total: m().timings.countdownSeconds * 1000, number });
    mount(panel,
      h('div', { class: 'label' }, 'Match found'),
      number,
      h('h3', {}, 'Get ready'),
      h('p', { class: 'muted', style: 'max-width:360px;line-height:1.5' },
        'Both players answer at the same time. The first correct answer claims the cell. Complete a line to win.'));
  }

  function coinPanel() {
    panel.classList.add('centered');
    const match = m();
    const x = match.players.find(p => p.mark === 'X');
    const o = match.players.find(p => p.mark === 'O');
    const winner = match.players.find(p => p.userId === (match.coin?.firstPickerUserId ?? match.pickerUserId)) ?? x;
    const coin = h('div', { class: `coin spin-${winner.mark.toLowerCase()}` },
      h('div', { class: 'face x' }, h('span', {}, 'X'), h('small', {}, x.userName)),
      h('div', { class: 'face o' }, h('span', {}, 'O'), h('small', {}, o.userName)));
    const caption = h('h3', { style: 'visibility:hidden' }, winner.userId === myId() ? 'You pick first!' : `${winner.userName} picks first`);
    coin.addEventListener('animationend', () => { caption.style.visibility = 'visible'; });
    mount(panel, h('div', { class: 'label' }, 'Coin flip'), h('div', { class: 'coin-wrap' }, coin), caption);
  }

  function lastResult() {
    const last = m().lastResolved;
    if (!last) return null;
    if (last.claimed) {
      const mine = last.mark === m().you;
      return h('div', { class: `banner ${mine ? 'info' : 'warn'}` },
        `${mine ? 'You' : last.claimedByUserName} claimed the cell`, last.answer ? ` with ${last.answer}` : '', '.');
    }

    return h('div', { class: 'banner bad' }, 'No correct answer in time', last.answer ? ` — it was ${last.answer}` : '', '.');
  }

  function pickingPanel() {
    const match = m();
    const mine = match.pickerUserId === myId();
    const picker = match.players.find(p => p.userId === match.pickerUserId);
    mount(panel,
      timerBar(match.phaseDeadline, match.timings.pickSeconds),
      lastResult(),
      h('h3', {}, mine ? 'Your pick — choose a cell on the board.' : `${picker?.userName ?? 'Your opponent'} is picking a cell…`),
      h('p', { class: 'muted' }, mine
        ? 'If you do not pick in time, a random cell opens.'
        : 'Get ready: both of you answer the question at the same time.'));
  }

  function waitingPanel() {
    panel.classList.add('centered');
    const left = h('div', { class: 'bigcount', style: 'font-size:64px' });
    opponentBanner = left;
    mount(panel,
      h('div', { class: 'label' }, 'Paused'),
      h('h3', {}, `Waiting for ${store.opponent().userName} to reconnect…`),
      left,
      h('p', { class: 'muted' }, 'If they do not come back in time, you win the match.'));
  }

  function questionText() {
    const match = m();
    const { rows, cols } = teams();
    const rowName = rows[match.question.row].name;
    const colName = cols[match.question.col].name;
    if (match.mode === 'Easy') {
      return h('h3', {}, 'Who is the player in the highlighted cell? He played for the ', h('em', {}, rowName), ' and the ', h('em', {}, colName), '.');
    }

    if (match.mode === 'Medium') {
      return h('h3', {}, 'Who played for both the ', h('em', {}, rowName), ' and the ', h('em', {}, colName), '?');
    }

    return h('h3', {}, 'Name a player who played for both the ', h('em', {}, rowName), ' and the ', h('em', {}, colName), '.');
  }

  const noticeBox = h('div');
  let optionButtons = [];
  let answerInput = null;
  let submitButton = null;
  let suggestList = null;
  let penaltyText = null;

  function questionPanel() {
    const match = m();
    const question = match.question;
    suggestions = [];
    selectedSuggestion = -1;
    const parts = [timerBar(question.deadline, match.timings.answerSeconds), questionText()];

    const openCell = match.cells.find(c => c.row === question.row && c.col === question.col);
    if (openCell?.photo?.author) {
      parts.push(h('p', { class: 'photo-credit' }, `Photo: ${openCell.photo.author} · ${openCell.photo.license} (Wikimedia Commons)`));
    }

    if (match.mode === 'Hard') {
      answerInput = h('input', { class: 'input', placeholder: 'Type a player name…', autocomplete: 'off', spellcheck: 'false', maxlength: 128, 'aria-label': 'Your answer' });
      suggestList = h('ul', { class: 'suggest', role: 'listbox', hidden: true });
      submitButton = h('button', { class: 'btn primary', type: 'submit' }, 'Submit answer');
      penaltyText = h('span', { class: 'muted' });
      const form = h('form', { class: 'answer-box', autocomplete: 'off' },
        h('label', { class: 'field' }, 'Your answer', answerInput), suggestList,
        h('div', { style: 'display:flex;gap:12px;align-items:center;margin-top:14px' }, submitButton, penaltyText));
      form.addEventListener('submit', event => {
        event.preventDefault();
        const choice = suggestions[selectedSuggestion]?.fullName ?? answerInput.value;
        submitText(choice);
      });
      answerInput.addEventListener('input', () => searchSoon(answerInput.value));
      answerInput.addEventListener('keydown', moveSuggestion);
      parts.push(form);
      optionButtons = [];
    } else {
      optionButtons = question.options.map(option => h('button', {
        class: 'opt', type: 'button', onclick: () => submitKey(option.key),
      }, h('span', { class: 'k' }, option.key), option.name));
      parts.push(h('div', { class: 'opts', role: 'group', 'aria-label': 'Options (keys A–E)' }, optionButtons));
      answerInput = null;
    }

    parts.push(noticeBox);
    mount(panel, ...parts);
    refreshQuestion();
    answerInput?.focus();
  }

  function refreshQuestion() {
    const match = m();
    const notice = match.notice;
    mount(noticeBox, notice ? h('div', { class: `banner ${notice.kind}` }, notice.text) : null);

    if (optionButtons.length) {
      const group = optionButtons[0].parentElement;
      group.classList.toggle('locked', match.locked);
      optionButtons.forEach((button, i) => {
        const key = match.question.options[i].key;
        button.classList.toggle('wrong', match.wrongKeys.has(key));
        button.disabled = match.locked || match.wrongKeys.has(key);
      });
    }
  }

  function submitKey(key) {
    const match = m();
    if (match.locked || match.wrongKeys.has(key)) return;
    match.pendingKey = key;
    hub.invoke('SubmitAnswer', matchId, match.question.questionSeq, key).catch(e => toast(e.message, 'bad'));
  }

  function submitText(text) {
    const match = m();
    if (!text.trim() || (match.penaltyUntil && msUntil(match.penaltyUntil) > 0)) return;
    hub.invoke('SubmitAnswer', matchId, match.question.questionSeq, text.trim()).catch(e => toast(e.message, 'bad'));
    clearTimeout(searchTimer);
    searchToken++; // a search still on its way must not reopen the list
    suggestions = [];
    renderSuggestions();
  }

  function searchSoon(text) {
    clearTimeout(searchTimer);
    const token = ++searchToken;
    searchTimer = setTimeout(async () => {
      let found = [];
      if (text.trim().length >= 2) {
        try {
          found = await api.get(`/api/players/search?q=${encodeURIComponent(text.trim())}`);
        } catch {
          found = [];
        }
      }
      if (token !== searchToken) return; // typed on, or already submitted
      suggestions = found;
      selectedSuggestion = suggestions.length ? 0 : -1;
      renderSuggestions();
    }, 150);
  }

  function renderSuggestions() {
    if (!suggestList) return;
    suggestList.hidden = suggestions.length === 0;
    mount(suggestList, suggestions.map((s, i) => {
      const item = h('li', { class: i === selectedSuggestion ? 'on' : '', role: 'option', 'aria-selected': String(i === selectedSuggestion) },
        h('span', {}, s.fullName), h('small', {}, i === selectedSuggestion ? 'press Enter' : `${s.fromYear}–${s.toYear}`));
      item.addEventListener('mousedown', event => {
        event.preventDefault();
        submitText(s.fullName);
      });
      return item;
    }));
  }

  function moveSuggestion(event) {
    if (!suggestions.length) return;
    if (event.key === 'ArrowDown') selectedSuggestion = (selectedSuggestion + 1) % suggestions.length;
    else if (event.key === 'ArrowUp') selectedSuggestion = (selectedSuggestion - 1 + suggestions.length) % suggestions.length;
    else if (event.key === 'Escape') selectedSuggestion = -1;
    else return;
    event.preventDefault();
    renderSuggestions();
  }

  // ---------- result ----------
  let celebrated = false;
  function resultPanel() {
    panel.classList.add('centered');
    const match = m();
    const result = match.finished;
    const titles = { Win: ['YOU WIN', 'win'], Loss: ['YOU LOSE', 'loss'], Draw: ['DRAW', 'draw'] };
    const [title, cls] = titles[result.result] ?? [result.status === 'Cancelled' ? 'MATCH CANCELLED' : 'MATCH ABANDONED', 'draw'];
    const reasons = {
      Line: result.result === 'Win' ? 'You completed a line' : 'Your opponent completed a line',
      Draw: 'All cells are resolved and nobody has a line',
      EarlyDraw: 'No line is possible any more — early draw',
      Forfeit: result.result === 'Win' ? 'Your opponent left the match' : 'You left or lost the connection',
    };
    const change = result.newRating - result.oldRating;
    if (result.result === 'Win' && !celebrated) {
      celebrated = true;
      confetti();
    }

    mount(panel,
      h('div', { class: 'label' }, 'Match result'),
      h('div', { class: `result-title ${cls}` }, title),
      h('div', { class: 'muted' }, result.status === 'Abandoned' ? 'Both players left — no rating change'
        : result.status === 'Cancelled' ? 'The server is restarting — no rating change' : reasons[result.endReason] ?? ''),
      h('div', { class: 'delta' },
        h('div', {}, h('div', { class: 'label' }, 'Rating'), h('b', {}, `${result.oldRating} → `, h('span', { class: change > 0 ? 'up' : change < 0 ? 'down' : '' }, result.newRating))),
        h('div', {}, h('div', { class: 'label' }, 'Change'), h('b', { class: change > 0 ? 'up' : change < 0 ? 'down' : '' }, change > 0 ? `+${change}` : String(change)))),
      rankBadge(result.rank, result.stars, 'lg'),
      h('div', { class: 'actions', style: 'margin-top:6px' },
        h('button', { class: 'btn primary', onclick: playAgain }, 'Play Again'),
        h('button', { class: 'btn ghost', onclick: () => { store.clear(); go('/menu'); } }, 'Main Menu')));
  }

  async function playAgain() {
    const mode = m().mode;
    store.clear();
    try {
      await findMatch(mode);
    } catch (e) {
      toast(e.message, 'bad');
      go('/menu');
    }
  }

  // ---------- timers and keyboard ----------
  function tick() {
    for (const t of timers) {
      // The clock offset comes from the HTTP Date header (whole seconds), so never show more than the full time.
      const left = Math.min(Math.max(0, msUntil(t.deadline)), t.total);
      if (t.number) t.number.textContent = String(Math.ceil(left / 1000));
      if (t.bar) t.bar.style.transform = `scaleX(${left / t.total})`;
      if (t.secs) t.secs.textContent = `${Math.ceil(left / 1000)}s`;
    }

    const match = m();
    if (match && penaltyText && submitButton && match.phase === 'QuestionOpen') {
      const penalty = match.penaltyUntil ? Math.min(msUntil(match.penaltyUntil), match.timings.penaltySeconds * 1000) : 0;
      submitButton.disabled = penalty > 0;
      penaltyText.textContent = penalty > 0 ? `Penalty: ${Math.ceil(penalty / 1000)}s` : '';
    }

    if (match?.opponentGoneUntil && opponentBanner?.isConnected) {
      opponentBanner.textContent = `${Math.max(0, Math.ceil((match.opponentGoneUntil - Date.now()) / 1000))}s`;
    }

    if (match?.opponentGoneUntil && match.phase !== 'WaitingForReconnect' && match.phase !== 'Finished') {
      const left = Math.max(0, Math.ceil((match.opponentGoneUntil - Date.now()) / 1000));
      const small = playersBar.querySelector('.offline');
      if (small) small.textContent = `Disconnected · ${left}s`;
    }
  }

  function key(event) {
    const match = m();
    if (!match || match.phase !== 'QuestionOpen' || match.mode === 'Hard') return;
    if (event.target instanceof HTMLInputElement || event.ctrlKey || event.metaKey || event.altKey) return;
    const upper = event.key.toUpperCase();
    const index = KEYS.includes(upper) ? KEYS.indexOf(upper) : '12345'.indexOf(event.key);
    if (index >= 0 && index < match.question.options.length) {
      event.preventDefault();
      submitKey(match.question.options[index].key);
    }
  }

  return { update, tick, key };
}
