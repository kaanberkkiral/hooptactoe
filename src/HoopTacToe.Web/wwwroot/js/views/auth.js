// UC-01 Register, UC-02 Log in.
import { api, ApiError } from '../api.js';
import { go, signedIn } from '../app.js';
import { backgroundCredits } from '../credits.js';
import { h, mount } from '../dom.js';

let registeredName = null;
let notice = null;

/** A message for the next time the login screen opens. */
export function setLoginNotice(text) {
  notice = text;
}

export function hero(title, accent, text) {
  return h('div', { class: 'hero' },
    h('div', { class: 'logo' }, h('span', { class: 'ball' }), h('span', {}, 'Hoop', h('b', {}, 'Tac'), 'Toe')),
    h('h1', {}, title, h('br'), h('span', {}, accent)),
    h('p', {}, text),
    h('div', { class: 'mini-board', 'aria-hidden': 'true' },
      ['X', '', 'O', '', 'X', 'O', '', '', 'X'].map(m => h('div', { style: m ? `color:var(--${m.toLowerCase()})` : '' }, m))));
}

export function field(label, input, error) {
  return h('label', { class: 'field' }, label, input, error);
}

export function loginView(root) {
  const name = h('input', { class: 'input', name: 'userNameOrEmail', autocomplete: 'username', required: true, value: registeredName ?? '' });
  const password = h('input', { class: 'input', name: 'password', type: 'password', autocomplete: 'current-password', required: true });
  const error = h('p', { class: 'err', role: 'alert' });
  const submit = h('button', { class: 'btn primary', type: 'submit' }, 'Log in');

  const form = h('form', { class: 'card form', novalidate: true },
    h('h2', {}, 'Log in'),
    h('p', { class: 'sub' }, 'Welcome back. Log in to play ranked matches.'),
    notice ? h('p', { class: 'notice', role: 'status' }, notice) : null,
    field('Username or e-mail', name),
    field('Password', password),
    error,
    submit,
    h('p', { class: 'center-text' }, h('a', { href: '#/forgot-password' }, 'Forgot password?')),
    h('p', { class: 'center-text' }, 'New here? ', h('a', { href: '#/register' }, 'Create an account')));
  registeredName = null;
  notice = null;

  form.addEventListener('submit', async event => {
    event.preventDefault();
    error.textContent = '';
    submit.disabled = true;
    try {
      await api.post('/api/auth/login', { userNameOrEmail: name.value.trim(), password: password.value });
      await signedIn();
      go('/menu');
    } catch (e) {
      error.textContent = e instanceof ApiError ? e.message : 'Could not reach the server.';
      password.value = '';
      password.focus();
    } finally {
      submit.disabled = false;
    }
  });

  mount(root, h('div', { class: 'auth' },
    hero('Know the game.', 'Claim the grid.', 'Answer NBA questions faster than your opponent. Name a player who played for both teams, claim the cell, and complete a line.'),
    form), backgroundCredits());
  (name.value ? password : name).focus();
}

export function registerView(root) {
  const inputs = {
    userName: h('input', { class: 'input', name: 'userName', autocomplete: 'username', maxlength: 20, required: true }),
    email: h('input', { class: 'input', name: 'email', type: 'email', autocomplete: 'email', required: true }),
    password: h('input', { class: 'input', name: 'password', type: 'password', autocomplete: 'new-password', required: true }),
    confirmPassword: h('input', { class: 'input', name: 'confirmPassword', type: 'password', autocomplete: 'new-password', required: true }),
  };
  const errors = Object.fromEntries(Object.keys(inputs).map(k => [k, h('span', { class: 'err' })]));
  const general = h('p', { class: 'err', role: 'alert' });
  const submit = h('button', { class: 'btn primary', type: 'submit' }, 'Create account');

  const form = h('form', { class: 'card form', novalidate: true },
    h('h2', {}, 'Create account'),
    field('Username', inputs.userName, errors.userName),
    field('E-mail', inputs.email, errors.email),
    field('Password', inputs.password, errors.password),
    field('Repeat password', inputs.confirmPassword, errors.confirmPassword),
    general,
    submit,
    h('p', { class: 'center-text' }, 'Already registered? ', h('a', { href: '#/login' }, 'Log in')));

  form.addEventListener('submit', async event => {
    event.preventDefault();
    for (const key of Object.keys(inputs)) {
      errors[key].textContent = '';
      inputs[key].classList.remove('invalid');
    }
    general.textContent = '';
    submit.disabled = true;
    try {
      const body = Object.fromEntries(Object.entries(inputs).map(([k, input]) => [k, input.value]));
      await api.post('/api/auth/register', body);
      registeredName = inputs.userName.value.trim();
      setLoginNotice('Account created. You can log in now.');
      go('/login');
    } catch (e) {
      // Field errors are shown next to the field; the other values are kept (UC-01 3a).
      const fieldErrors = e instanceof ApiError ? e.fieldErrors : {};
      let first = null;
      for (const [key, messages] of Object.entries(fieldErrors)) {
        if (!errors[key]) continue;
        errors[key].textContent = messages.join(' ');
        inputs[key].classList.add('invalid');
        first ??= inputs[key];
      }
      if (first) first.focus();
      else general.textContent = e.message || 'Could not reach the server.';
    } finally {
      submit.disabled = false;
    }
  });

  mount(root, h('div', { class: 'auth' },
    hero('Create your', 'player card.', 'Every account starts with 800 rating points in each difficulty mode. Your username is shown to opponents and on the leaderboard.'),
    form), backgroundCredits());
  inputs.userName.focus();
}
