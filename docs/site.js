// Theme switch, header shadow on scroll, the silent animation at the top of the page, and the curves of the recorder.
const root = document.documentElement, system = matchMedia('(prefers-color-scheme:dark)');
const dark = () => root.dataset.theme ? root.dataset.theme === 'dark' : system.matches;

const nav = document.querySelector('nav'), onScroll = () => nav.classList.toggle('stuck', scrollY > 8);
addEventListener('scroll', onScroll, { passive: true });
onScroll();

const film = document.querySelector('.film video'), toggle = document.querySelector('.film button');
// Nobody who asked for less motion or less data gets it without a click
let wanted = !matchMedia('(prefers-reduced-motion:reduce)').matches && !navigator.connection?.saveData, visible = true, loaded = '', blob = '';

const show = () => toggle.setAttribute('aria-pressed', String(!wanted));
async function play() {
  show();
  if (!wanted || !visible) return film.pause();
  const src = film.dataset.src + (dark() ? 'dark' : 'light') + '.mp4';
  if (src !== loaded) {
    const at = loaded ? film.currentTime : 1.5; // 1.5 s is the still shown while it loads
    loaded = src;
    // The host ignores range requests, which Safari needs to play a file: download it whole first
    const url = await fetch(src).then(r => r.ok ? r.blob() : Promise.reject(r.status)).then(URL.createObjectURL).catch(() => '');
    if (loaded !== src) { if (url) URL.revokeObjectURL(url); return; }
    if (!url) { wanted = false; loaded = ''; return show(); }
    if (blob) URL.revokeObjectURL(blob);
    film.src = blob = url;
    film.currentTime = at;
    if (!wanted || !visible) return;
  }
  film.play().catch(e => { if (e.name === 'NotAllowedError') { wanted = false; show(); } });
}
toggle.onclick = () => { wanted = !wanted; play(); };
new IntersectionObserver(([e]) => { visible = e.isIntersecting; if (document.readyState === 'complete') play(); }).observe(film);
addEventListener('load', play);
show();

const themed = () => { if (loaded) play(); };
system.addEventListener('change', themed);
document.getElementById('theme').onclick = () => {
  root.dataset.theme = dark() ? 'light' : 'dark';
  try { localStorage.setItem('theme', root.dataset.theme); } catch { }
  themed();
};

// The ten minutes before a simulated crash, one point every two seconds, as the Sentinel records them
const time = document.getElementById('time'), board = document.querySelector('.recorder'), N = 300;
const wave = i => { const x = Math.sin(i * 127.1 + 311.7) * 43758.5453; return (x - Math.floor(x)) * 2 - 1; };
const game = u => Math.max(0, Math.min(1, (u - .13) / .5)), on = (u, menu, play) => u < .13 ? menu : play;
const lanes = [[u => on(u, 18, 93), 5], [u => on(u, 38, 62 + (u - .13) / .87 * 37), .4], [u => 52 + 25 * game(u), .8], [u => on(u, 24, 40), 5], [u => on(u, 41, 52 + 6 * game(u)), .4], [u => on(u, 5, 12), 5]]
  .map(([value, noise], l) => Array.from({ length: N + 1 }, (_, i) => Math.max(0, value(i / N) + noise * wave(i + l * 977))));
const cells = [...document.querySelectorAll('.lane')];
cells.forEach((cell, l) => cell.querySelector('path').setAttribute('d', 'M' + lanes[l].map((v, i) => `${i} ${(100 - v).toFixed(1)}`).join('L')));
function read(at) { // seconds since the start of the recording
  const left = 600 - at, clock = left ? `−${Math.floor(left / 60)}:${String(left % 60).padStart(2, '0')}` : 'crash';
  cells.forEach((cell, l) => { const b = cell.querySelector('b'); b.textContent = Math.round(lanes[l][at / 2]) + b.dataset.unit; });
  board.style.setProperty('--at', at / 600); board.classList.toggle('past', left > 0);
  time.value = at; time.setAttribute('aria-valuetext', clock); document.querySelector('.scrub output').textContent = clock;
}
time.oninput = () => read(+time.value);
cells.forEach(cell => cell.onpointermove = e => { if (e.pointerType === 'mouse') { const r = cell.getBoundingClientRect(); read(Math.round(Math.max(0, Math.min(1, (e.clientX - r.left) / r.width)) * N) * 2); } });
document.querySelector('.lanes').onpointerleave = e => { if (e.pointerType === 'mouse') read(600); };
read(600);
