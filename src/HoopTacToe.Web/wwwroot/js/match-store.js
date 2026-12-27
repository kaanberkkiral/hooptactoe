// Client-side copy of the running match. Every hub message is applied here, whatever screen is showing, so
// nothing is lost while the router switches views. The server stays authoritative: this only mirrors its state.
import * as hub from './hub.js';

const subscribers = new Set();

/** The match being shown, or null. */
export let match = null;

export function subscribe(handler) {
  subscribers.add(handler);
  return () => subscribers.delete(handler);
}

function changed(event) {
  for (const handler of subscribers) handler(event);
}

export function clear() {
  match = null;
}

export async function rejoin(matchId) {
  return hub.invoke('Rejoin', matchId);
}

function fromState(state) {
  return {
    ...state,
    question: state.question,
    locked: state.youAreLocked,
    penaltyUntil: state.yourPenaltyUntil,
    wrongKeys: new Set(),
    notice: null,
    opponentGoneUntil: null,
    coin: null,
    finished: null,
    lastResolved: null,
  };
}

const me = () => match.players.find(p => p.mark === match.you);
export const opponent = () => match.players.find(p => p.mark !== match.you);
export const myUserId = () => me().userId;

function cell(row, col) {
  return match.cells.find(c => c.row === row && c.col === col);
}

hub.on('MatchFound', state => {
  match = fromState(state);
  changed('found');
});

hub.on('StateSync', state => {
  const coin = match?.matchId === state.matchId ? match.coin : null;
  match = fromState(state);
  match.coin = coin;
  changed('sync');
});

hub.on('CoinFlip', firstPickerUserId => {
  if (!match) return;
  match.phase = 'CoinFlip';
  match.coin = { firstPickerUserId };
  match.pickerUserId = firstPickerUserId;
  changed('coin');
});

hub.on('PickRequested', (pickerUserId, questionSeq, deadline) => {
  if (!match) return;
  Object.assign(match, { phase: 'Picking', pickerUserId, nextQuestionSeq: questionSeq, phaseDeadline: deadline, question: null, notice: null });
  changed('pick');
});

hub.on('QuestionOpened', question => {
  if (!match) return;
  Object.assign(match, {
    phase: 'QuestionOpen', question, phaseDeadline: question.deadline,
    locked: false, penaltyUntil: null, wrongKeys: new Set(), notice: null, lastResolved: null,
  });
  const c = cell(question.row, question.col);
  if (c) c.state = 'Open';
  changed('question');
});

const notices = {
  wrong: () => match.mode === 'Hard' ? 'Wrong answer — wait for the penalty to end.' : 'Wrong answer. You cannot answer this question again unless your opponent also answers wrong.',
  ambiguous: () => 'More than one player matches. Type the full name or pick a suggestion.',
  locked: () => 'You already answered wrong — wait for your opponent.',
  penalty: () => 'Penalty: you cannot submit yet.',
  late: () => 'Too late — this question is already resolved.',
};

hub.on('AnswerRejected', reason => {
  if (!match) return;
  match.notice = { kind: reason === 'ambiguous' ? 'info' : 'bad', text: (notices[reason] ?? (() => reason))() };
  if (reason === 'wrong' && match.mode !== 'Hard') match.locked = true;
  if (reason === 'wrong' && match.pendingKey) match.wrongKeys.add(match.pendingKey);
  changed('rejected');
});

hub.on('PenaltyStarted', until => {
  if (!match) return;
  match.penaltyUntil = until;
  changed('penalty');
});

hub.on('PlayersUnlocked', () => {
  if (!match) return;
  match.locked = false;
  match.notice = { kind: 'info', text: 'Both answered wrong — you may try again.' };
  changed('unlocked');
});

function resolve(result, claimed) {
  if (!match) return;
  const c = cell(result.row, result.col);
  if (c) Object.assign(c, { state: claimed ? 'Claimed' : 'Neutral', claimedBy: result.mark, answer: result.answer });
  if (result.photo) Object.assign(c ?? {}, { photo: result.photo }); // now with the Commons source link
  match.lastResolved = { ...result, claimed };
  match.phase = 'Resolving'; // until the next PickRequested (or MatchFinished, or a pause)
  match.question = null;
  match.notice = null;
  changed('resolved');
}

hub.on('CellClaimed', result => resolve(result, true));
hub.on('CellNeutral', result => resolve(result, false));

hub.on('OpponentDisconnected', graceSeconds => {
  if (!match) return;
  match.opponentGoneUntil = Date.now() + graceSeconds * 1000;
  opponent().connected = false;
  if (match.phase === 'Picking') match.phase = 'WaitingForReconnect'; // the server holds the pick
  changed('opponent');
});

hub.on('OpponentReconnected', () => {
  if (!match) return;
  match.opponentGoneUntil = null;
  opponent().connected = true;
  changed('opponent');
});

hub.on('MatchFinished', result => {
  if (!match) return;
  match.phase = 'Finished';
  match.finished = result;
  match.question = null;
  changed('finished');
});

// After a dropped connection the server keeps the match for 30 s: rejoin to get the full state back.
hub.on('reconnected', () => {
  if (match && match.phase !== 'Finished') rejoin(match.matchId);
});
