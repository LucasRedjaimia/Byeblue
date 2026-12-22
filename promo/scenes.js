// Byeblue presentation video: every frame is a pure function of the time (seconds).
// The frame is the screen of a PC: a blue screen fills it, breaks up into pixels, and one Byeblue window stays on the desktop.
// Colours, sizes and texts of the window come from the app (ThemeManager.cs, src/Locales). The crashes are the simulated ones
// of the site's captures; the last figures (99 %, 26 days) are what the app computes from them.
const query = new URLSearchParams(location.search);
/** Loop for the website (?web=1): silent, shorter, without the end card. Both versions exist in light and dark. */
export const WEB = query.get('web') === '1', DARK = query.get('theme') === 'dark';
export const W = 1080, H = WEB ? 1480 : 1920, FPS = WEB ? 30 : 60, DURATION = WEB ? 21.2 : 25;
export const OUT = WEB ? [864, 1184] : [W, H];
const D = (light, dark) => DARK ? dark : light;

/** Language of the video: index.html?lang=en, French by default. */
export const LANG = query.get('lang') === 'en' ? 'en' : 'fr';
const L = (fr, en) => LANG === 'en' ? en : fr;

// The app's own palette
const INK = D('#1B1B1B', '#FFFFFF'), SOFT = D('#545454', '#D2D2D2'), MUTED = D('#5A5A5A', '#BDBDBD'), ACCENT = D('#005FB8', '#60CDFF'), LINE = D('#003E92', '#99EBFF');
const DANGER = D('#B3261A', '#FF99A4'), WARN = D('#8A5000', '#FCD15B'), WARN_DOT = D('#C27A00', '#FCD15B'), GOOD = D('#0F6B0F', '#6CCB5F');
const VEIL = D('rgba(243,243,243,.72)', 'rgba(32,32,32,.72)'), LAYER = D('rgba(249,249,249,.72)', 'rgba(40,40,40,.72)'), CARD = D('rgba(255,255,255,.8)', 'rgba(255,255,255,.07)');
const STROKE = D('rgba(0,0,0,.09)', 'rgba(255,255,255,.1)'), GRID = D('rgba(0,0,0,.18)', 'rgba(255,255,255,.22)'), DAY = D('#C4C4C4', '#565656'), BSOD = '#1F5CF0', BLUE = D('#1F5AE8', '#6BA0FF');
const DISPLAY = '"Segoe UI Variable Display","Segoe UI",sans-serif', TEXT = '"Segoe UI Variable Text","Segoe UI",sans-serif', MONO = '"Cascadia Mono",Consolas,monospace';

// ---------- maths
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
const lerp = (a, b, k) => a + (b - a) * k;
const prog = (t, at, d) => clamp((t - at) / d);
const outExpo = k => k >= 1 ? 1 : 1 - Math.pow(2, -10 * k);
const outCubic = k => 1 - Math.pow(1 - k, 3);
const inCubic = k => k * k * k;
const inOut = k => k < .5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2;
const spring = k => k <= 0 ? 0 : k >= 1 ? 1 : 1 - Math.exp(-6.5 * k) * Math.cos(9.5 * k) * (1 - k * k * .2);
const rnd = i => { const s = Math.sin(i * 127.1 + 311.7) * 43758.5453; return s - Math.floor(s); };

// ---------- timeline (absolute seconds)
export const T = { crumble: 2.5, window: 3.1, before: 7.6, investigation: 12.3, end: 18.6 };
const DAYS = 55, HITS = [7, 10, 14, 17, 21, 26], FIRST_FIX = 22, SECOND_FIX = 27;
/** Day reached by the strip of the Investigation: the crashes first, then the quiet days, faster and faster. */
const dayAt = t => { const k = t - T.investigation; return k < .6 ? -1 : k < 2.9 ? (k - .6) / 2.3 * SECOND_FIX : SECOND_FIX + inOut(prog(k, 3.1, 1.9)) * (DAYS - 1 - SECOND_FIX); };
const timeOfDay = d => T.investigation + .6 + d / SECOND_FIX * 2.3;
const PLOT = [8.35, 2.6]; // the curves are drawn from left to right

/** Sound cues, in absolute seconds. */
export const CUES = [
  ...[0, .5, 1, 1.5].map(t => ['beep', t]), ['glitch', 2.1], ['crumble', T.crumble],
  ['whoosh', T.window], ['pop', 4.3, 1], ['pop', 5.6, 2],
  ['whoosh', T.before], ['count', PLOT[0], PLOT[1]], ['hit', PLOT[0] + PLOT[1], 0], ['pop', PLOT[0] + PLOT[1] + .35, 2],
  ['whoosh', T.investigation], ...HITS.map((d, i) => ['hit', timeOfDay(d), i]), ['switch', timeOfDay(FIRST_FIX), 0], ['switch', timeOfDay(SECOND_FIX), 1], ['count', T.investigation + 3.1, 1.9], ['success', T.investigation + 5.05],
  ['whoosh', T.end], ['assemble', T.end + .1], ...(WEB ? [] : [['pop', T.end + 1.8, 2], ['pop', T.end + 2.1, 4]])
];

// ---------- drawing helpers
export async function load() { await document.fonts.ready; paper(); }
function at(c, { x = 0, y = 0, s = 1, r = 0, a = 1, blur = 0 }, fn) {
  if (a <= .003 || s <= .001) return;
  c.save(); c.globalAlpha *= clamp(a); c.translate(x, y); if (r) c.rotate(r); c.scale(s, s);
  if (blur > .4) c.filter = `blur(${blur.toFixed(2)}px)`;
  fn(c); c.restore();
}
function box(c, x, y, w, h, r, fill, stroke, shadow) {
  c.save(); if (shadow) { c.shadowColor = shadow; c.shadowBlur = 70; c.shadowOffsetY = 26; }
  c.beginPath(); c.roundRect(x, y, w, h, r); if (fill) { c.fillStyle = fill; c.fill(); } c.restore();
  if (stroke) { c.strokeStyle = stroke; c.lineWidth = 2; c.beginPath(); c.roundRect(x + 1, y + 1, w - 2, h - 2, r); c.stroke(); }
}
function text(c, s, x, y, size, { color = INK, weight = 400, align = 'left', font = TEXT, ls = 0, max } = {}) {
  const set = z => { c.font = `${weight} ${z}px ${font}`; c.letterSpacing = (z * ls).toFixed(2) + 'px'; };
  set(size); if (max) { const w = c.measureText(s).width; if (w > max) set(size * max / w); }
  const w = c.measureText(s).width; c.fillStyle = color; c.textBaseline = 'alphabetic'; c.textAlign = 'left';
  c.fillText(s, align === 'center' ? x - w / 2 : align === 'right' ? x - w : x, y);
  return w;
}
/** Text on several lines that fades in word by word from `when`; returns the last baseline. */
function para(c, t, s, x, y, size, width, { color = INK, lh = 1.45, when = -9, each = .05, bold = 0 } = {}) {
  let X = x, Y = y; const sp = size * .26;
  s.split(' ').forEach((w, i) => {
    c.font = `${i < bold ? 600 : 400} ${size}px ${TEXT}`; c.letterSpacing = '0px'; const ww = c.measureText(w).width;
    if (X + ww > x + width) { X = x; Y += size * lh; }
    const k = outCubic(prog(t, when + i * each, .3)); if (k > 0) { c.save(); c.globalAlpha *= k; c.fillStyle = color; c.textBaseline = 'alphabetic'; c.textAlign = 'left'; c.fillText(w, X, Y + (1 - k) * 10); c.restore(); }
    X += ww + sp;
  });
  return Y;
}
const show = (t, when, d = .45, dist = 24) => { const k = outCubic(prog(t, when, d)); return { y: (1 - k) * dist, a: k }; };

// ---------- the desktop: soft folds of light in Byeblue's blues, drawn once
const canvas = (w = W, h = H) => { const o = new OffscreenCanvas(w, h); return [o, o.getContext('2d')]; };
let wall, mica;
function paper() {
  const [o, c] = canvas(); const g = c.createLinearGradient(0, 0, W, H); D(['#DCE8FB', '#C3D7F8'], ['#0B1226', '#0A0E1A']).forEach((x, i) => g.addColorStop(i, x)); c.fillStyle = g; c.fillRect(0, 0, W, H);
  const folds = D(['#8FB4FA', '#B9D0FC', '#6E9CF7', '#D6E4FE', '#9CC3FF'], ['#1B3F9E', '#0F2766', '#2A5AD6', '#132F78', '#1D4FC4']);
  c.filter = 'blur(38px)';
  for (let i = 0; i < 9; i++) { // ribbons that fan out from the bottom right corner
    const a = 3.35 + i * .2, r = H * (.62 + .07 * Math.sin(i * 1.9)), cx = W * 1.02, cy = H * .98, w = .17;
    const gr = c.createRadialGradient(cx, cy, 40, cx, cy, r * 1.25); gr.addColorStop(0, folds[i % 5]); gr.addColorStop(.7, folds[(i + 2) % 5]); gr.addColorStop(1, folds[(i + 2) % 5] + '00');
    c.globalAlpha = D(.62, .7); c.fillStyle = gr; c.beginPath(); c.moveTo(cx, cy); c.bezierCurveTo(cx + Math.cos(a - w) * r * .5, cy + Math.sin(a - w) * r * .7, cx + Math.cos(a - w) * r, cy + Math.sin(a - w) * r, cx + Math.cos(a) * r * 1.3, cy + Math.sin(a) * r * 1.3); c.bezierCurveTo(cx + Math.cos(a + w) * r, cy + Math.sin(a + w) * r, cx + Math.cos(a + w) * r * .4, cy + Math.sin(a + w) * r * .4, cx, cy); c.fill();
  }
  wall = o; const [m, mc] = canvas(); mc.filter = 'blur(80px)'; mc.drawImage(o, -60, -60, W + 120, H + 120); mica = m;
}

// ---------- the blue screen
const CELL = 90, [bs] = canvas(), OY = WEB ? 0 : 200;
function bluescreen(t) {
  const c = bs.getContext('2d'); c.fillStyle = BSOD; c.fillRect(0, 0, W, H); c.save(); c.translate(0, OY);
  const o = { color: '#fff', font: DISPLAY };
  at(c, { x: 104, y: 520, a: prog(t, .05, .15) }, c => text(c, ':(', 0, 0, 330, o));
  const type = (s, when, sp = 46) => s.slice(0, Math.max(0, Math.floor((t - when) * sp)));
  text(c, type(L('Ton PC vient', 'Your PC just'), .15), 110, 740, 84, { ...o, weight: 600, ls: -.02 }); text(c, type(L('encore de planter.', 'crashed. Again.'), .4), 110, 846, 84, { ...o, weight: 600, ls: -.02 });
  if (t > .3) text(c, Math.round(100 * Math.pow(prog(t, .3, 1.8), 1.4)) + L(' % terminé', '% complete'), 110, 1000, 54, o);
  text(c, type(L('Code d’arrêt :', 'Stop code:'), .8, 60), 110, 1170, 38, { ...o, color: '#C9DAFF' }); text(c, type('VIDEO_TDR_FAILURE', 1, 40), 110, 1228, 44, { ...o, font: MONO, weight: 600 });
  c.restore(); return bs;
}
function crash(c, t) {
  const img = bluescreen(t), g = prog(t, 2.1, .4);
  if (t < T.crumble) {
    c.drawImage(img, 0, 0);
    if (g > 0) { const f = Math.floor(t * 24); for (let i = 0; i < 9; i++) { const y = rnd(f * 13 + i) * H, h = 20 + rnd(f * 7 + i * 3) * 130, d = (rnd(f * 5 + i * 9) - .5) * 220 * g; c.drawImage(img, 0, y, W, h, d, y, W, h); } }
    return;
  }
  // the screen leaves as pixels, from the top right corner, like the logo
  for (let y = 0; y < H; y += CELL) for (let x = 0; x < W; x += CELL) {
    const id = x / CELL + y / CELL * 12, order = ((W - x) / W * .45 + y / H * .55), k = prog(t, T.crumble + order * .55 + rnd(id) * .14, .6);
    if (k >= 1) continue; const e = inCubic(k) * .6 + k * .4, s = CELL * (1 - e * .85), h = Math.min(CELL, H - y);
    c.save(); c.globalAlpha = 1 - Math.pow(k, 3); c.translate(x + CELL / 2 + e * (300 + rnd(id + 9) * 420), y + CELL / 2 - e * (420 + rnd(id + 4) * 600)); c.rotate(e * (rnd(id + 2) - .5) * 1.2);
    c.drawImage(img, x, y, CELL, h, -s / 2, -s / 2, s + (k ? 0 : 1), s * h / CELL + (k ? 0 : 1)); c.restore();
  }
}
/** End of the loop: the blue comes back square by square, so the first frame follows the last one. */
function relapse(c, t) {
  const k = prog(t, DURATION - .5, .46); if (!WEB || k <= 0) return; c.fillStyle = BSOD;
  for (let y = 0; y < H; y += CELL) for (let x = 0; x < W; x += CELL) if (rnd(x / CELL + y / CELL * 12 + 40) * .6 + (x / W + 1 - y / H) * .2 < k) c.fillRect(x, y, CELL, CELL);
}

// ---------- the window
const X0 = 60, Y0 = 268 + OY, WW = 960, WH = 1132, BAR = 82, RAIL = 92, PX = RAIL + 46, PW = WW - PX - 46;
const ICONS = ['M4 11 12 4l8 7v9h-5v-6H9v6H4z', 'M10.5 4a6.5 6.5 0 1 0 0 13 6.5 6.5 0 0 0 0-13zM15.4 15.4 20 20', 'M4 6a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2zM4 12h4l2-4 3 8 2-4h5', 'M7 7h10v10H7zM9 7V4M12 7V4M15 7V4M9 20v-3M12 20v-3M15 20v-3M7 9H4M7 12H4M7 15H4M20 9h-3M20 12h-3M20 15h-3', 'M20 7a5 5 0 0 1-6.6 5.6L7 19a2 2 0 0 1-3-3l6.5-6.300A5 5 0 0 1 16.5 4l-3 3 .5 3 3 .5z', 'M8 4v7M5.5 4v4a2.5 2.5 0 0 0 5 0V4M8 11v9M16 4c-2 2-2 5 0 7M16 4v16'].map(p => new Path2D(p));
function icon(c, i, x, y, s, color, lw = 1.6) { c.save(); c.translate(x - 12 * s, y - 12 * s); c.scale(s, s); c.strokeStyle = color; c.lineWidth = lw; c.lineJoin = c.lineCap = 'round'; c.stroke(ICONS[i]); c.restore(); }
function warning(c, x, y, s, color) { c.save(); c.translate(x, y); c.scale(s, s); c.strokeStyle = color; c.fillStyle = color; c.lineWidth = 1.7; c.lineJoin = c.lineCap = 'round'; c.beginPath(); c.moveTo(0, -9); c.lineTo(10, 8.5); c.lineTo(-10, 8.5); c.closePath(); c.moveTo(0, -3.5); c.lineTo(0, 2.5); c.stroke(); c.beginPath(); c.arc(0, 5.4, 1.1, 0, 7); c.fill(); c.restore(); }

function shell(c, t) {
  c.save(); c.shadowColor = D('rgba(16,40,100,.34)', 'rgba(0,0,0,.6)'); c.shadowBlur = 80; c.shadowOffsetY = 34; c.beginPath(); c.roundRect(0, 0, WW, WH, 18); c.fillStyle = D('#F3F3F3', '#202020'); c.fill(); c.restore();
  c.save(); c.beginPath(); c.roundRect(0, 0, WW, WH, 18); c.clip(); c.drawImage(mica, -X0, -Y0); c.fillStyle = VEIL; c.fillRect(0, 0, WW, WH); // Mica: the wallpaper, blurred, under a veil
  at(c, { x: 48, y: 42, s: .088 }, c => logo(c, 9)); text(c, 'Byeblue', 88, 52, 29);
  c.strokeStyle = INK; c.lineWidth = 2; c.beginPath(); c.moveTo(WW - 190, 42); c.lineTo(WW - 170, 42); c.roundRect(WW - 123, 32, 20, 20, 3); c.moveTo(WW - 56, 32); c.lineTo(WW - 36, 52); c.moveTo(WW - 36, 32); c.lineTo(WW - 56, 52); c.stroke();
  // Collapsed navigation: the mark slides from Crashes to Investigation
  const page = lerp(2, 1, inOut(prog(t, T.investigation - .1, .5))), ry = i => BAR + 52 + i * 84;
  box(c, 14, ry(page) - 34, RAIL - 28, 68, 9, D('rgba(0,0,0,.06)', 'rgba(255,255,255,.09)')); box(c, 14, ry(page) - 16, 6, 32, 3, ACCENT);
  ICONS.forEach((_, i) => icon(c, i, RAIL / 2 + 2, ry(i), 1.45, INK));
  c.beginPath(); c.roundRect(RAIL, BAR, WW, WH, 16); c.fillStyle = LAYER; c.fill(); c.strokeStyle = STROKE; c.lineWidth = 2; c.stroke();
  c.beginPath(); c.roundRect(RAIL + 1, BAR + 1, WW - RAIL, WH - BAR, [16, 0, 18, 0]); c.clip();
}

const LANES = [ // [name, unit, value at u = 0..1 (ten minutes), last value]
  [L('Carte graphique', 'Graphics card'), ' %', u => u < .13 ? 18 : 93, 7, 93], [L('Mémoire de la carte graphique', 'Graphics card memory'), ' %', u => u < .13 ? 38 : 62 + (u - .13) / .87 * 37.4, .5, 99],
  [L('Température de la carte graphique', 'Graphics card temperature'), ' °C', u => 52 + 25 * clamp((u - .13) / .5), 1, 77]];
const sample = (l, u) => { const [, , f, j] = LANES[l]; const n = Math.round(u * 300); return clamp(f(n / 300) + (rnd(n + l * 977) - .5) * 2 * j, 0, 100); };

function crashPage(c, t) {
  // One page that scrolls, as in the app: the explanation, then the minutes before
  const scroll = inOut(prog(t, T.before - .15, .75)) * 990;
  c.save(); c.translate(0, -scroll); let y = BAR + 74;
  const w = text(c, L('Écran bleu (BSOD)', 'Blue screen (BSOD)'), PX, y, 30, { color: DANGER }); text(c, L('Dump analysé', 'Dump decoded'), PX + w + 26, y, 30, { color: SOFT });
  text(c, 'VIDEO_TDR_FAILURE', PX, y + 78, 60, { weight: 600, font: DISPLAY, ls: -.01, max: PW }); text(c, '0x00000116 · nvlddmkm.sys', PX, y + 126, 30, { color: MUTED });
  para(c, t, L('En clair : la carte graphique a cessé de répondre et Windows n’a pas réussi à relancer son pilote.', 'In plain words: the graphics card stopped responding and Windows could not restart its driver.'), PX, y + 222, 43, PW, { when: 4.05, each: .055, bold: L(3, 3) });
  const k = show(t, 5.5); at(c, { y: y + 494 + k.y, a: k.a }, c => {
    text(c, L('Analyse du dump', 'Dump analysis'), PX, 0, 36, { weight: 600, font: DISPLAY });
    [[L('Module fautif', 'Faulting module'), 'nvlddmkm.sys', DANGER], [L('Code', 'Code'), '0x00000116'], [L('Pilotes', 'Drivers'), 'dxgkrnl.sys → nvlddmkm.sys'], [L('Fichier', 'File'), L('lu sur ton PC', 'read on your PC')]].forEach(([a, b, col], i) => {
      const r = show(t, 5.65 + i * .13); at(c, { y: 66 + i * 62 + r.y, a: r.a }, c => { text(c, a, PX, 0, 31, { color: MUTED }); text(c, b, PX + 250, 0, 31, { color: col || INK, font: i === 3 ? TEXT : MONO, max: PW - 250 }); });
    });
  });
  const n = show(t, 6.35); at(c, { y: y + 806 + n.y, a: n.a * (1 - prog(t, T.before, .3)) }, c => { box(c, PX, 0, PW, 104, 10, CARD, STROKE); text(c, L('Cause possible : le pilote, un undervolt, l’alim…', 'Possible cause: the driver, an undervolt, the PSU…'), PX + 30, 63, 31, { color: SOFT, max: PW - 60 }); });
  c.restore();
  if (scroll > 1) c.save(), c.translate(0, 990 - scroll), minutes(c, t), c.restore();
}

function minutes(c, t) {
  const y = BAR + 74, head = prog(t, PLOT[0], PLOT[1]), done = t - PLOT[0] - PLOT[1];
  text(c, L('Juste avant le crash', 'Just before the crash'), PX, y + 14, 52, { weight: 600, font: DISPLAY, ls: -.01 });
  const f = show(t, PLOT[0] + PLOT[1] + .3); at(c, { y: y + 82 + f.y, a: f.a }, c => { warning(c, PX + 16, -10, 1.6, WARN); text(c, L('Mémoire de la carte graphique presque pleine (99 %)', 'Graphics card memory almost full (99%)'), PX + 48, 0, 32, { color: SOFT, max: PW - 48 }); });
  LANES.forEach(([name, unit, , , last], l) => {
    const r = show(t, T.before + .3 + l * .09), top = y + 150 + l * 236, h = 128;
    at(c, { y: r.y, a: r.a }, c => {
      const flag = l === 1 ? outCubic(prog(done, .3, .3)) : 0; if (flag) { c.fillStyle = WARN_DOT; c.beginPath(); c.arc(PX + 9, top + 21, 9 * flag, 0, 7); c.fill(); }
      text(c, name, PX + 32 * flag, top + 32, 31, { color: MUTED }); const v = head >= 1 ? last : Math.round(sample(l, head)); text(c, v + (LANG === 'en' && unit === ' %' ? '%' : unit), PX + PW, top + 32, 35, { align: 'right', weight: 600 });
      const base = top + 56 + h; c.strokeStyle = GRID; c.lineWidth = 2; c.beginPath(); c.moveTo(PX, base); c.lineTo(PX + PW, base); c.stroke();
      if (head > 0) {
        const N = Math.floor(300 * head); c.beginPath(); for (let n = 0; n <= N; n++) { const px = PX + n / 300 * (PW - 4), py = base - sample(l, n / 300) / 100 * h; n ? c.lineTo(px, py) : c.moveTo(px, py); }
        c.strokeStyle = LINE; c.lineWidth = 5; c.lineJoin = c.lineCap = 'round'; c.stroke();
        c.lineTo(PX + N / 300 * (PW - 4), base); c.lineTo(PX, base); c.closePath(); c.globalAlpha *= .1; c.fillStyle = LINE; c.fill(); c.globalAlpha /= .1;
      }
      if (done >= 0) { const g = outExpo(prog(done, 0, .25)); c.fillStyle = DANGER; c.fillRect(PX + PW - 5, base - (h + 14) * g, 6, (h + 14) * g); }
    });
  });
  const a = show(t, T.before + .6), ay = y + 150 + 2 * 236 + 56 + 128 + 44; at(c, { y: ay + a.y, a: a.a }, c => { text(c, '−10 min', PX, 0, 28, { color: MUTED }); if (done > 0) text(c, 'crash', PX + PW, 0, 28, { color: DANGER, align: 'right' }); });
  const o = show(t, PLOT[0] + PLOT[1] + .7); at(c, { y: ay + 66 + o.y, a: o.a }, c => text(c, L('Ce sont des observations, pas une preuve de la cause.', 'These are observations, not proof of the cause.'), PX, 0, 28, { color: MUTED, max: PW }));
}

function investigationPage(c, t) {
  const y = BAR + 74, k = t - T.investigation, d = dayAt(t), day = Math.floor(d), quiet = Math.max(0, day - SECOND_FIX - 1), won = k > 5.05, hits = HITS.filter(h => d >= h).length;
  text(c, L('Enquête', 'Investigation'), PX, y + 14, 56, { weight: 600, font: DISPLAY, ls: -.01 });
  text(c, L('Écran bleu 0x00000116', 'Blue screen 0x00000116') + (hits ? ' : '.replace(' :', L(' :', ':')) + hits + L(hits > 1 ? ' crashs' : ' crash', hits > 1 ? ' crashes' : ' crash') : ''), PX, y + 64, 31, { color: MUTED });
  // Day by day
  const top = y + 124, base = top + 150, step = PW / DAYS, X = i => PX + i * step + step / 2;
  for (let i = 0; i < DAYS; i++) {
    const hit = HITS.includes(i), on = d >= i, trial = i >= SECOND_FIX, a = outCubic(prog(t, T.investigation + .15 + i * .006, .3)); let h = 56 * a, col = DAY;
    if (on && hit) { h = lerp(56, 150, spring(prog(t, timeOfDay(i), .4))); col = DANGER; } else if (on && trial) col = GOOD; else c.globalAlpha *= 1;
    if (!on) { c.save(); c.globalAlpha *= .5; box(c, X(i) - 4.5, base - h, 9, h, 4.5, col); c.restore(); } else box(c, X(i) - 4.5, base - h, 9, h, 4.5, col);
  }
  text(c, L('5 nov.', 'Nov 5'), X(7), base + 42, 27, { color: MUTED, align: 'center' }); if (d >= SECOND_FIX) text(c, L('Essai', 'Trial'), X(SECOND_FIX), base + 42, 27, { color: MUTED, align: 'center' }); text(c, L('Auj.', 'Today'), PX + PW, base + 42, 27, { color: MUTED, align: 'right' });
  // One lead at a time
  const cy = base + 108; text(c, L('Une seule piste à la fois', 'One lead at a time'), PX, cy, 36, { weight: 600, font: DISPLAY });
  const first = d >= FIRST_FIX, failed = d >= HITS[5], second = d >= SECOND_FIX;
  [[L('Désactiver le MPO', 'Disable MPO'), first, failed ? [L('N’a pas suffi', 'Not enough'), DANGER] : [L('En test', 'Under test'), ACCENT]],
    [L('Délai GPU étendu à 10 s', 'GPU timeout set to 10 s'), second, won ? [L('A probablement marché', 'Probably worked'), GOOD] : [L('En test', 'Under test'), ACCENT]]].forEach(([name, on, [s, col]], i) => {
    const r = show(t, T.investigation + .3 + i * .1), Y = cy + 32 + i * 104; at(c, { y: Y + r.y, a: r.a }, c => {
      box(c, PX, 0, PW, 90, 10, CARD, on && !(i === 0 && failed) ? (won ? GOOD : ACCENT) : STROKE); const w = on ? text(c, s, PX + PW - 28, 56, 31, { color: col, align: 'right', weight: 600 }) : 0; text(c, name, PX + 28, 56, 33, { color: on ? INK : MUTED, max: PW - 84 - w });
    });
  });
  // The count, then what it is worth
  const s = show(t, T.investigation + 3), ry = cy + 308; at(c, { y: ry + s.y, a: s.a }, c => {
    c.font = `600 132px ${DISPLAY}`; c.letterSpacing = '-4px'; const w = c.measureText(String(quiet)).width; text(c, String(quiet), PX - 4, 64, 132, { weight: 600, font: DISPLAY, ls: -.03, color: won ? GOOD : INK });
    text(c, L(quiet > 1 ? 'jours sans crash' : 'jour sans crash', quiet === 1 ? 'day without a crash' : 'days without a crash'), PX + w + 26, 64, 48, { weight: 600, font: DISPLAY, ls: -.01 });
  });
  para(c, t, L('Au rythme d’avant, une accalmie aussi longue n’arriverait par hasard qu’environ une fois sur 70. C’est un indice, pas une preuve.', 'At the earlier pace, such a long quiet period would happen by chance only about once in 70. It is evidence, not proof.'), PX, ry + 136, 32, PW, { color: SOFT, when: T.investigation + 5.05, each: .02 });
}

function heading(c, t, s, from, to) {
  const k = outExpo(prog(t, from, .6)), o = prog(t, to - .2, .2);
  at(c, { x: W / 2, y: 172 + OY + (1 - k) * 40 - o * 24, a: prog(t, from, .25) * (1 - o) }, c => text(c, s, 0, 0, 74, { weight: 600, font: DISPLAY, align: 'center', ls: -.02, max: 950, color: D('#10151F', '#fff') }));
}
function app(c, t) {
  if (t < T.window - .2 || t > T.end + .6) return;
  const k = outExpo(prog(t, T.window - .15, .9)), o = inCubic(prog(t, T.end, .42));
  heading(c, t, L('Byeblue explique le crash.', 'Byeblue explains the crash.'), T.window + .25, T.before);
  heading(c, t, L('Il montre les minutes d’avant.', 'It shows the minutes before.'), T.before, T.investigation);
  heading(c, t, L('Il suit le correctif que tu essaies.', 'It follows the fix you try.'), T.investigation, T.end);
  at(c, { x: X0 + WW / 2, y: Y0 + WH / 2 + (1 - k) * 420 + o * 300, s: lerp(.94, 1, k) * lerp(1, .8, o), a: prog(t, T.window - .15, .3) * (1 - o) }, c => {
    c.translate(-WW / 2, -WH / 2); shell(c, t);
    const s = prog(t, T.investigation - .05, .25), n = outCubic(prog(t, T.investigation + .1, .4));
    if (s < 1) { c.save(); c.globalAlpha *= 1 - s; crashPage(c, t); c.restore(); }
    if (n > 0) { c.save(); c.globalAlpha *= n; c.translate(0, (1 - n) * 40); investigationPage(c, t); c.restore(); }
    c.restore(); // clip opened by shell()
    c.strokeStyle = D('rgba(0,0,0,.16)', 'rgba(255,255,255,.16)'); c.lineWidth = 2; c.beginPath(); c.roundRect(1, 1, WW - 2, WH - 2, 18); c.stroke();
  });
}

const BITS = [[284, 108, 48, 8, '#3F7DFA'], [332, 180, 48, 8, '#5A90FC'], [332, 280, 48, 8, '#5A90FC'], [284, 356, 48, 8, '#3F7DFA'], [356, 120, 32, 6, '#86ADFF'], [404, 232, 32, 6, '#A9C5FF'], [356, 364, 32, 6, '#86ADFF']];
function logo(c, t) { // drawn in the 512 box of branding/logo.svg, centred
  c.translate(-256, -256); const p = spring(prog(t, 0, .6)); c.save(); c.translate(256, 256); c.scale(p, p); c.translate(-256, -256);
  const g = c.createLinearGradient(16, 16, 496, 496); g.addColorStop(0, '#16223F'); g.addColorStop(1, '#080C17'); box(c, 16, 16, 480, 480, 124, g); c.restore();
  const b = c.createLinearGradient(92, 112, 312, 400); b.addColorStop(0, '#5C97FF'); b.addColorStop(1, '#1F5CF0'); const shape = new Path2D('M120 112H264V160H312V256H264V304H312V352H264V400H120A28 28 0 0 1 92 372V140A28 28 0 0 1 120 112Z');
  // the blue screen is put together from 48 px blocks
  c.save(); c.clip(shape); c.fillStyle = b; for (let y = 0; y < 6; y++) for (let x = 0; x < 5; x++) { const k = outExpo(prog(t, .2 + rnd(x + y * 5) * .4, .4)); if (k > 0) { const s = 48.6 * k; c.fillRect(92 + x * 48 - (x ? 4 : 0) + 24 - s / 2, 112 + y * 48 + 24 - s / 2, s, s); } } if (t > 1) c.fill(shape); c.restore();
  BITS.forEach(([x, y, w, r, f], i) => { const k = outExpo(prog(t, .5 + i * .06, .6)), o = (1 - k) * 300, fl = t > 1.2 ? Math.sin(t * 2.2 + i) * 4 : 0; c.save(); c.globalAlpha *= k; c.fillStyle = f; c.beginPath(); c.roundRect(x + o + fl * .6, y - o * .7 + fl, w, w, r); c.fill(); c.restore(); });
}
function sceneEnd(c, t) {
  if (t < 0) return; const y = WEB ? 0 : 60, ink = D('#10151F', '#fff');
  at(c, { x: W / 2, y: 520 + y, s: .62 }, c => logo(c, t));
  [[L('Adieu,', 'Bye,'), ink], [L('écran bleu.', 'blue screen.'), BLUE]].forEach(([s, col], i) => { const k = outExpo(prog(t, .55 + i * .12, .6)); at(c, { x: W / 2, y: 860 + y + i * 138 + (1 - k) * 60, a: prog(t, .55 + i * .12, .25) }, c => text(c, s, 0, 0, 138, { weight: 600, font: DISPLAY, align: 'center', ls: -.03, color: col })); });
  const k = show(t, 1.05); at(c, { x: W / 2, y: 1096 + y + k.y, a: k.a }, c => text(c, L('Gratuit et open source.', 'Free and open source.'), 0, 0, 46, { align: 'center', color: D('#3A4356', '#C6CDDA') }));
  if (WEB) return;
  const b = show(t, 1.8); at(c, { x: W / 2, y: 1270 + y + b.y, a: b.a }, c => { const w = L(700, 540); box(c, -w / 2, -66, w, 132, 14, ACCENT); text(c, L('Télécharger pour Windows', 'Download for Windows'), 0, 17, 48, { align: 'center', weight: 600, color: D('#fff', '#000'), max: w - 60 }); });
  const u = show(t, 2.1); at(c, { x: W / 2, y: 1440 + y + u.y, a: u.a }, c => text(c, 'byeblue.app', 0, 0, 68, { align: 'center', weight: 600, font: DISPLAY, color: ink }));
}

export function draw(c, t) {
  c.globalAlpha = 1; c.drawImage(wall, 0, 0);
  app(c, t); sceneEnd(c, t - T.end - .35); if (t < 3.9) crash(c, t); relapse(c, t);
}
