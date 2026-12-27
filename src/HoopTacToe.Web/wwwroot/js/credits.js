// Attribution for the background picture img/stars.webp (built by tools/build_hero_image.py from these
// Wikimedia Commons photos). The CC BY / CC BY-SA licenses require naming author, license and source.
import { h } from './dom.js';

const COMMONS = 'https://commons.wikimedia.org/wiki/File:';

const PHOTOS = [
  ['Giannis Antetokounmpo', 'Giannis_Antetokounmpo_(51915153421)_(cropped).jpg', 'Erik Drost', 'CC BY 2.0', 'https://creativecommons.org/licenses/by/2.0'],
  ['Stephen Curry', 'Stephen_Curry,_Olympic_Games_2024_(cropped).jpg', 'Clément Bardot', 'CC BY-SA 4.0', 'https://creativecommons.org/licenses/by-sa/4.0'],
  ['LeBron James', 'LeBron_James_(51959977144)_(cropped2).jpg', 'Erik Drost', 'CC BY 2.0', 'https://creativecommons.org/licenses/by/2.0'],
  ['Kobe Bryant', 'Kobe_Bryant_Dec_2014.jpg', 'Keith Allison', 'CC BY-SA 2.0', 'https://creativecommons.org/licenses/by-sa/2.0'],
  ['Kevin Durant', 'Kevin_Durant,_Paris_2024_(cropped).jpg', 'Clément Bardot', 'CC BY-SA 4.0', 'https://creativecommons.org/licenses/by-sa/4.0'],
  ['Victor Wembanyama', 'Victor_Wembanyama_San_Antonio_Spurs_2024.jpg', 'Frenchieinportland', 'CC BY 4.0', 'https://creativecommons.org/licenses/by/4.0'],
];

/** A small "Background photos" note with the list of sources, for the screens that show the picture. */
export function backgroundCredits() {
  return h('details', { class: 'bg-credits' },
    h('summary', {}, 'Background photos'),
    h('p', {}, 'Cut-outs of Wikimedia Commons photos; the composite is shared under ',
      h('a', { href: 'https://creativecommons.org/licenses/by-sa/4.0', target: '_blank', rel: 'noopener' }, 'CC BY-SA 4.0'), '.'),
    h('ul', {}, PHOTOS.map(([player, file, author, license, url]) => h('li', {},
      h('a', { href: COMMONS + file, target: '_blank', rel: 'noopener' }, player), ` — ${author}, `,
      h('a', { href: url, target: '_blank', rel: 'noopener' }, license)))));
}
