// Theme switch, header shadow on scroll, and the silent animation at the top of the page.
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
