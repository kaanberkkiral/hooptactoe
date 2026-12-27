// Small DOM helpers. Text is always set with textContent, never innerHTML, so user names and player names
// cannot inject markup (SDD: XSS protection).

/** h('div', { class: 'card', onclick: fn }, 'text', child) */
export function h(tag, attrs = {}, ...children) {
  const el = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs ?? {})) {
    if (value === false || value === null || value === undefined) continue;
    if (key.startsWith('on') && typeof value === 'function') el.addEventListener(key.slice(2), value);
    else if (key === 'class') el.className = value;
    else if (key === 'dataset') Object.assign(el.dataset, value);
    else if (value === true) el.setAttribute(key, '');
    else el.setAttribute(key, String(value));
  }
  append(el, children);
  return el;
}

function append(el, children) {
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false) continue;
    el.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
}

/** Replaces the children of el. */
export function mount(el, ...children) {
  el.replaceChildren();
  append(el, children);
  return el;
}

/** An inline SVG from markup we wrote ourselves (rank emblems); never used for user data. */
export function svg(markup) {
  const template = document.createElement('template');
  template.innerHTML = markup.trim();
  return template.content.firstElementChild;
}

export function toast(message, kind = '') {
  const box = h('div', { class: `toast ${kind}` }, message);
  document.getElementById('toasts').append(box);
  setTimeout(() => box.remove(), 4000);
}

/** A modal yes/no question. */
export function confirmDialog(title, text, confirmLabel) {
  return new Promise(resolve => {
    const dialog = h('dialog', {},
      h('h3', {}, title),
      h('p', { class: 'muted', style: 'margin-top:8px' }, text),
      h('div', { class: 'actions' },
        h('button', { class: 'btn ghost', onclick: () => close(false) }, 'Cancel'),
        h('button', { class: 'btn danger', onclick: () => close(true) }, confirmLabel)));
    function close(answer) {
      dialog.close();
      dialog.remove();
      resolve(answer);
    }
    dialog.addEventListener('cancel', () => close(false));
    document.body.append(dialog);
    dialog.showModal();
  });
}

/** A modal question with a text field; resolves to the text, or null if cancelled. */
export function promptDialog(title, text, label, maxLength, confirmLabel) {
  return new Promise(resolve => {
    const input = h('input', { class: 'input', maxlength: maxLength });
    const dialog = h('dialog', {},
      h('form', { onsubmit: event => { event.preventDefault(); close(input.value.trim()); } },
        h('h3', {}, title),
        h('p', { class: 'muted', style: 'margin:8px 0 14px' }, text),
        h('label', { class: 'field' }, label, input),
        h('div', { class: 'actions' },
          h('button', { class: 'btn ghost', type: 'button', onclick: () => close(null) }, 'Cancel'),
          h('button', { class: 'btn danger', type: 'submit' }, confirmLabel))));
    function close(answer) {
      dialog.close();
      dialog.remove();
      resolve(answer);
    }
    dialog.addEventListener('cancel', () => close(null));
    document.body.append(dialog);
    dialog.showModal();
    input.focus();
  });
}

export const modeName = mode => mode.charAt(0).toUpperCase() + mode.slice(1).toLowerCase();

export function formatDate(iso) {
  return new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' });
}

/** A short burst of confetti over the page (skipped when the user prefers reduced motion). */
export function confetti() {
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  const colors = ['#F28C28', '#FFB061', '#4EA3FF', '#34C38F', '#EEF2F8'];
  const layer = h('div', { class: 'confetti', 'aria-hidden': 'true' });
  for (let i = 0; i < 70; i++) {
    layer.append(h('i', { style: [
      `left:${Math.random() * 100}%`,
      `background:${colors[i % colors.length]}`,
      `animation-delay:${(Math.random() * .6).toFixed(2)}s`,
      `animation-duration:${(2.2 + Math.random() * 1.4).toFixed(2)}s`,
      `--drift:${Math.round(Math.random() * 160 - 80)}px`,
      `--spin:${Math.round(Math.random() * 720 - 360)}deg`,
    ].join(';') }));
  }
  document.body.append(layer);
  setTimeout(() => layer.remove(), 4200);
}
