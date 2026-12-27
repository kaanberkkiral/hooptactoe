// Rank badges (PROJECT.md §4), drawn by us: higher ranks get flashier emblems.
import { h, svg } from './dom.js';

const EMBLEMS = {
  Rookie: '<svg viewBox="0 0 32 32"><circle cx="16" cy="16" r="13" fill="#2C3F63" stroke="#93A3BF" stroke-width="2"/><circle cx="16" cy="16" r="5" fill="#93A3BF"/></svg>',
  Starter: '<svg viewBox="0 0 32 32"><path d="M16 3l11 5v8c0 7-5 11-11 13C10 27 5 23 5 16V8z" fill="#7a4a24" stroke="#d08a4f" stroke-width="2"/><path d="M11 16l4 4 7-8" fill="none" stroke="#ffd2a6" stroke-width="2.5" stroke-linecap="round"/></svg>',
  'All-Star': '<svg viewBox="0 0 32 32"><path d="M16 3l11 5v8c0 7-5 11-11 13C10 27 5 23 5 16V8z" fill="#5d6f8f" stroke="#cfd8e6" stroke-width="2"/><path d="M16 9l2.2 4.6 5 .6-3.7 3.4 1 5-4.5-2.5-4.5 2.5 1-5-3.7-3.4 5-.6z" fill="#fff"/></svg>',
  'All-NBA': '<svg viewBox="0 0 32 32"><path d="M16 2l12 5v9c0 7.5-5.5 12-12 14C9.5 28 4 23.5 4 16V7z" fill="#a8801c" stroke="#ffd36b" stroke-width="2"/><path d="M16 8l2.4 5 5.4.7-4 3.7 1.1 5.4L16 20l-4.9 2.8 1.1-5.4-4-3.7 5.4-.7z" fill="#fff6d6"/></svg>',
  MVP: '<svg viewBox="0 0 32 32"><defs><linearGradient id="mvp" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#b48cff"/><stop offset="1" stop-color="#5b2bbf"/></linearGradient></defs><path d="M16 2l12 5v9c0 7.5-5.5 12-12 14C9.5 28 4 23.5 4 16V7z" fill="url(#mvp)" stroke="#ffd36b" stroke-width="2"/><path d="M9 12l3.5 3 3.5-6 3.5 6 3.5-3-1.5 9h-11z" fill="#ffd36b"/></svg>',
  'Hall of Fame': '<svg viewBox="0 0 32 32"><defs><linearGradient id="hof" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ff6b5b"/><stop offset="1" stop-color="#8a1c14"/></linearGradient></defs><circle cx="16" cy="16" r="14" fill="url(#hof)" stroke="#ffd36b" stroke-width="2.5"/><circle cx="16" cy="16" r="10" fill="none" stroke="#ffd36b" stroke-width="1" stroke-dasharray="2 2"/><path d="M10 13l3 2.5 3-5 3 5 3-2.5-1.3 7.5h-9.4z" fill="#ffd36b"/></svg>',
  GOAT: '<svg viewBox="0 0 32 32"><defs><radialGradient id="goat" cx=".35" cy=".3" r=".8"><stop offset="0" stop-color="#fff3b0"/><stop offset=".55" stop-color="#ffb02e"/><stop offset="1" stop-color="#b8560a"/></radialGradient></defs><circle cx="16" cy="16" r="14.5" fill="url(#goat)" stroke="#fff3b0" stroke-width="1.5"/><path d="M8 11c2 1 3 3 3 5M24 11c-2 1-3 3-3 5" stroke="#5a2a04" stroke-width="2" fill="none" stroke-linecap="round"/><path d="M11 16c0 4 2 8 5 8s5-4 5-8c0-2-2-4-5-4s-5 2-5 4z" fill="#5a2a04"/><circle cx="14" cy="17" r="1" fill="#fff3b0"/><circle cx="18" cy="17" r="1" fill="#fff3b0"/></svg>',
};

/** <rank name> with emblem and stars; size 'lg' for the result screen. */
export function rankBadge(rank, stars, size = '') {
  const cls = rank.toLowerCase().replace(/[^a-z]/g, '');
  return h('span', { class: `rank ${cls} ${size}`, title: stars ? `${rank} ${stars}★` : rank },
    h('span', { class: 'emblem' }, svg(EMBLEMS[rank] ?? EMBLEMS.Rookie)),
    h('span', {}, h('span', { class: 'name' }, rank), stars ? h('span', { class: 'stars' }, ' ' + '★'.repeat(stars)) : null));
}
