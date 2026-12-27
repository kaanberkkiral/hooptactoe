// UC-16 Forgotten password: ask for the e-mailed link, open it, choose a new password.
import { api, ApiError } from '../api.js';
import { go, session, signOut } from '../app.js';
import { backgroundCredits } from '../credits.js';
import { h, mount } from '../dom.js';
import { field, hero, setLoginNotice } from './auth.js';

const minutes = seconds => seconds % 60 ? `${seconds} seconds` : seconds === 60 ? '1 minute' : `${seconds / 60} minutes`;
const message = e => e instanceof ApiError
  ? (e.status === 429 ? 'Too many requests. Wait a few minutes and try again.' : e.message)
  : 'Could not reach the server.';

function page(root, form) {
  mount(root, h('div', { class: 'auth' },
    hero('Lost the ball?', 'Get it back.', 'We e-mail you a link. Open it, choose a new password, and you are back in the game with your ratings and match history.'),
    form), backgroundCredits());
}

export function forgotPasswordView(root) {
  const email = h('input', { class: 'input', name: 'email', type: 'email', autocomplete: 'email', required: true });
  const error = h('p', { class: 'err', role: 'alert' });
  const submit = h('button', { class: 'btn primary', type: 'submit' }, 'Send reset link');
  const back = h('p', { class: 'center-text' }, h('a', { href: '#/login' }, 'Back to log in'));

  const form = h('form', { class: 'card form', novalidate: true },
    h('h2', {}, 'Forgot your password?'),
    h('p', { class: 'sub' }, 'Enter the e-mail address of your account.'),
    field('E-mail', email),
    error,
    submit,
    back);

  form.addEventListener('submit', async event => {
    event.preventDefault();
    error.textContent = '';
    if (!email.value.trim() || !email.checkValidity()) {
      error.textContent = 'Enter a valid e-mail address.';
      email.focus();
      return;
    }

    submit.disabled = true;
    try {
      const { expiresInSeconds } = await api.post('/api/auth/password/forgot', { email: email.value.trim() });
      // The same text whether or not the address has an account.
      mount(form,
        h('h2', {}, 'Check your inbox'),
        h('p', { class: 'notice', role: 'status' },
          `If an account uses ${email.value.trim()}, we sent it a link. Open it within ${minutes(expiresInSeconds)}.`),
        h('p', { class: 'sub' }, 'No e-mail? Check the spam folder and the spelling of the address.'),
        h('button', { class: 'btn ghost', type: 'button', onclick: () => forgotPasswordView(root) }, 'Send another link'),
        back);
    } catch (e) {
      error.textContent = message(e);
    } finally {
      submit.disabled = false;
    }
  });

  page(root, form);
  email.focus();
}

export async function resetPasswordView(root, userId, linkToken) {
  let form = null;
  let timer = null;
  // The link is a key to the account: keep it out of the address bar and the browser history.
  history.replaceState(null, '', '#/reset-password');

  const expired = text => {
    clearInterval(timer);
    page(root, h('div', { class: 'card form' },
      h('h2', {}, 'Link expired'),
      h('p', { class: 'err', role: 'alert' }, text),
      h('a', { class: 'btn primary', href: '#/forgot-password' }, 'Send a new link')));
  };

  if (!linkToken) {
    expired('Open the link in your e-mail again, or ask for a new one.');
    return undefined;
  }

  try {
    form = await api.post('/api/auth/password/open', { userId: Number(userId), token: linkToken });
  } catch (e) {
    expired(message(e));
    return undefined;
  }

  const inputs = {
    password: h('input', { class: 'input', name: 'password', type: 'password', autocomplete: 'new-password', required: true }),
    confirmPassword: h('input', { class: 'input', name: 'confirmPassword', type: 'password', autocomplete: 'new-password', required: true }),
  };
  const errors = Object.fromEntries(Object.keys(inputs).map(k => [k, h('span', { class: 'err' })]));
  const general = h('p', { class: 'err', role: 'alert' });
  const submit = h('button', { class: 'btn primary', type: 'submit' }, 'Save new password');
  const left = h('p', { class: 'center-text' });

  const card = h('form', { class: 'card form', novalidate: true },
    h('h2', {}, 'Choose a new password'),
    h('p', { class: 'sub' }, 'You will be signed out on all devices.'),
    field('New password', inputs.password, errors.password),
    field('Repeat new password', inputs.confirmPassword, errors.confirmPassword),
    general,
    submit,
    left);

  const end = Date.now() + form.expiresInSeconds * 1000;
  const tick = () => {
    const seconds = Math.max(0, Math.ceil((end - Date.now()) / 1000));
    left.textContent = `Time left: ${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
    if (seconds === 0) expired('The time to choose a new password is over. Ask for a new link.');
  };

  card.addEventListener('submit', async event => {
    event.preventDefault();
    for (const key of Object.keys(inputs)) {
      errors[key].textContent = '';
      inputs[key].classList.remove('invalid');
    }
    general.textContent = '';
    submit.disabled = true;
    try {
      await api.post('/api/auth/password/reset', {
        userId: Number(userId), token: form.token, password: inputs.password.value, confirmPassword: inputs.confirmPassword.value,
      });
      clearInterval(timer);
      setLoginNotice('Your password was changed. Log in with the new one.');
      if (session.me) await signOut();
      else go('/login');
    } catch (e) {
      if (e instanceof ApiError && e.status === 410) {
        expired(e.message);
        return;
      }
      const entries = Object.entries(e instanceof ApiError ? e.fieldErrors : {}).filter(([key]) => errors[key]);
      for (const [key, messages] of entries) {
        errors[key].textContent = messages.join(' ');
        inputs[key].classList.add('invalid');
      }
      if (entries.length) inputs[entries[0][0]].focus();
      else general.textContent = message(e);
    } finally {
      submit.disabled = false;
    }
  });

  page(root, card);
  tick();
  timer = setInterval(tick, 1000);
  inputs.password.focus();
  return () => clearInterval(timer);
}
