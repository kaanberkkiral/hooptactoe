// One SignalR connection to /hubs/match (cookie auth). Messages are dispatched to listeners by name;
// after an automatic reconnect the listeners of 'reconnected' run (the match store rejoins its match).

const MESSAGES = [
  'QueueStatus', 'MatchFound', 'CoinFlip', 'PickRequested', 'QuestionOpened', 'AnswerRejected', 'PenaltyStarted',
  'PlayersUnlocked', 'CellClaimed', 'CellNeutral', 'OpponentDisconnected', 'OpponentReconnected', 'StateSync', 'MatchFinished',
];

const listeners = new Map();
let connection = null;
let starting = null;

export function on(name, handler) {
  if (!listeners.has(name)) listeners.set(name, new Set());
  listeners.get(name).add(handler);
  return () => listeners.get(name).delete(handler);
}

function emit(name, ...args) {
  for (const handler of listeners.get(name) ?? []) handler(...args);
}

export async function connect() {
  if (connection?.state === 'Connected') return connection;
  if (starting) return starting;

  if (!connection) {
    connection = new window.signalR.HubConnectionBuilder()
      .withUrl('/hubs/match')
      .withAutomaticReconnect([0, 1000, 2000, 5000, 5000, 10000])
      .configureLogging(window.signalR.LogLevel.Warning)
      .build();
    for (const name of MESSAGES) connection.on(name, (...args) => emit(name, ...args));
    connection.onreconnecting(() => emit('connection', 'reconnecting'));
    connection.onreconnected(() => {
      emit('connection', 'connected');
      emit('reconnected');
    });
    connection.onclose(() => emit('connection', 'closed'));
  }

  starting = connection.start().then(() => {
    emit('connection', 'connected');
    return connection;
  }).finally(() => { starting = null; });
  return starting;
}

export async function invoke(method, ...args) {
  const hub = await connect();
  return hub.invoke(method, ...args);
}

export async function disconnect() {
  if (connection) {
    const old = connection;
    connection = null;
    await old.stop();
  }
}
