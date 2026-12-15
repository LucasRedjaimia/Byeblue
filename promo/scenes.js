// Byeblue presentation video: every frame is a pure function of the time (seconds).
// Figures come from the app: screenshots in docs/img (developer's PC), BugCheckCatalog.cs (387 codes),
// DiagnosticsEngine.cs (19 fixes), src/Locales (14 languages).
const query = new URLSearchParams(location.search);
/** Loop for the website (?web=1): no end card, background of the page, one version per theme, cropped to CROP. */
export const WEB = query.get('web') === '1', DARK = WEB && query.get('theme') === 'dark';
export const W = 1080, H = 1920, FPS = WEB ? 30 : 60, DURATION = WEB ? 24.5 : 31;
export const CROP = { y: 170, h: 1480, w: 864, out: 1184 };
const D = (light, dark) => DARK ? dark : light;

/** Language of the video: index.html?lang=en, French by default. */
export const LANG = query.get('lang') === 'en' ? 'en' : 'fr';
const L = (fr, en) => LANG === 'en' ? en : fr;

const INK = D('#10151F', '#F4F6FB'), SOFT = D('#4C566A', '#A3ABBC'), BLUE = D('#1F5AE8', '#6BA0FF'), BSOD = '#1F5CF0', CORAL = D('#E2453B', '#FF7A6E'), GREEN = D('#0F8F57', '#3DD694'), AMBER = '#E98A15', TRACK = D('#E3E9F5', '#2A3142');
// Surfaces: cards, dark labels, and fills that carry white text
const CARD = D('#fff', '#151A25'), LABEL = D('#10151F', '#2A3348'), BLUE_FILL = '#1F5AE8', CORAL_FILL = '#E2453B', GREEN_FILL = '#0F8F57';
const DISPLAY = '"Segoe UI Variable Display","Segoe UI",sans-serif', MONO = '"Cascadia Mono",Consolas,monospace';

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

// ---------- timeline
export const CUT = { bsod: 0, title: 3, app: 4.5, history: 8, decode: 11, cause: 15, fixes: 17, test: 20.5, free: 24.5, end: 27 };
const ORDER = [['bsod', 3], ['title', 4.5], ['app', 8], ['history', 11], ['decode', 15], ['cause', 17], ['fixes', 20.5], ['test', 24.5], ['free', 27], ['end', 99]];
const CHART = [[40,367],[83,411],[127,402],[170,394],[213,423],[257,411],[300,402],[344,395],[387,425],[431,413],[474,403],[518,396],[561,390],[604,385],[648,421],[691,413],[735,407],[778,414],[821,406],[865,398],[908,394],[951,389],[995,386],[1038,424],[1082,415],[1125,405],[1168,397],[1212,394],[1255,390],[1298,385]];
const CRASH = [[1, L('17/11', 'Nov 17')], [4, L('20/11', 'Nov 20')], [8, L('24/11', 'Nov 24')], [14, L('30/11', 'Nov 30')], [23, L('09/12', 'Dec 9')]];
const crashTime = i => .45 + 1.35 * CRASH[i][0] / 29;
const STAGES = [[L('Processeur · tous les cœurs', 'CPU · all cores'), 4], [L('Processeur · cœur par cœur', 'CPU · core by core'), 4], [L('Mémoire vive', 'System memory (RAM)'), 5], [L('Carte graphique', 'GPU · verified compute'), 3], [L('Mémoire vidéo', 'Video memory (VRAM)'), 3], [L('Pics de charge CPU + GPU', 'CPU + GPU load spikes'), 2], [L('SSD · écriture + relecture', 'SSD · write + read back'), 2]];
const stageTime = i => .6 + i * .24;
const FIXES = [L('Désactiver le MPO', 'Disable MPO'), L('Délai GPU étendu à 10 s', 'GPU timeout extended to 10 s'), L('Pilote GPU verrouillé', 'GPU driver locked')];

/** Sound cues, in absolute seconds. */
export const CUES = [
  ...[0, .5, 1, 1.5].map(t => ['beep', t]), ['glitch', 2.1], ['crumble', 2.5],
  ['whoosh', 3], ['whoosh', 4.5], ['count', 4.8, 1], ...[0, 1, 2].map(i => ['pop', 5.35 + i * .16, i]),
  ['whoosh', 8], ...CRASH.map((_, i) => ['hit', CUT.history + crashTime(i), i]),
  ['whoosh', 11], ['count', 11.2, .75], ['pop', 12.0, 1], ['pop', 12.75, 2], ['count', 13.35, .7],
  ['whoosh', 15], ['sad', 15.35],
  ['whoosh', 17], ...[0, 1, 2].map(i => ['switch', 18 + i * .42, i]), ['pop', 19.35, 3],
  ['whoosh', 20.5], ...STAGES.map((_, i) => ['tick', CUT.test + stageTime(i) + .12, i]), ['success', 22.95],
  ['whoosh', 24.5], ...[0, 1, 2, 3, 4].map(i => ['pop', 24.75 + i * .13, i]),
  ['whoosh', 27], ['assemble', 27.1], ['success', 28.15], ['pop', 28.75, 2], ['pop', 29, 4]
];

// ---------- drawing helpers
const assets = {};
export async function load() {
  const im = async src => { const r = await fetch(src); if (!r.ok) throw new Error(src + ' ' + r.status); return createImageBitmap(await r.blob()); };
  assets.app = await im('/docs/img/' + L('fr', 'en') + '-app.png');
  await document.fonts.ready;
}
function at(c, { x = 0, y = 0, s = 1, r = 0, a = 1, blur = 0, sy }, fn) {
  if (a <= .003 || s <= .001) return;
  c.save(); c.globalAlpha *= clamp(a); c.translate(x, y); if (r) c.rotate(r); c.scale(s, sy ?? s);
  if (blur > .4) c.filter = `blur(${blur.toFixed(2)}px)`;
  fn(c); c.restore();
}
function box(c, x, y, w, h, r, fill, shadow) {
  c.save(); if (shadow) { c.shadowColor = shadow === true ? D('rgba(28,58,130,.17)', 'rgba(0,0,0,.45)') : shadow; c.shadowBlur = 56; c.shadowOffsetY = 20; }
  c.beginPath(); c.roundRect(x, y, w, h, r); c.fillStyle = fill; c.fill(); c.restore();
  if (DARK && fill === CARD) { c.strokeStyle = '#2C3447'; c.lineWidth = 2; c.beginPath(); c.roundRect(x + 1, y + 1, w - 2, h - 2, r); c.stroke(); }
}
function text(c, s, x, y, size, { color = INK, weight = 700, align = 'left', font = DISPLAY, ls = -.03, max } = {}) {
  const set = z => { c.font = `${weight} ${z}px ${font}`; c.letterSpacing = (z * ls).toFixed(2) + 'px'; };
  set(size); if (max) { const w = c.measureText(s).width; if (w > max) set(size = size * max / w); }
  const w = c.measureText(s).width; c.fillStyle = color; c.textBaseline = 'alphabetic'; c.textAlign = 'left';
  c.fillText(s, align === 'center' ? x - w / 2 : align === 'right' ? x - w : x, y);
  return w;
}
const pop = (t, when, d = .55) => { const k = prog(t, when, d); return { s: lerp(.72, 1, spring(k)), a: prog(t, when, .12), blur: (1 - prog(t, when, .16)) * 14 }; };
const rise = (t, when, dist = 130, d = .6) => { const k = outExpo(prog(t, when, d)); return { y: (1 - k) * dist, a: prog(t, when, .16), blur: (1 - k) * 16 }; };

/** A number and its unit, sharing a baseline; returns the width. */
function metric(c, n, unit, x, y, size, color, align = 'left') {
  c.font = `700 ${size}px ${DISPLAY}`; c.letterSpacing = -size * .045 + 'px'; const w1 = c.measureText(n).width;
  c.font = `700 ${size * .36}px ${DISPLAY}`; c.letterSpacing = -size * .008 + 'px'; const gap = size * .1, w2 = unit ? c.measureText(unit).width + gap : 0;
  const x0 = align === 'center' ? x - (w1 + w2) / 2 : align === 'right' ? x - w1 - w2 : x;
  text(c, n, x0, y, size, { color, ls: -.045 }); if (unit) text(c, unit, x0 + w1 + gap, y, size * .36, { color, ls: -.02 });
  return w1 + w2;
}
function pill(c, s, x, y, color, t, when, { size = 40, align = 'left', fg = '#fff', step } = {}) {
  const p = pop(t, when); c.font = `700 ${size}px ${DISPLAY}`; c.letterSpacing = -size * .02 + 'px';
  const w = c.measureText(s).width + (step ? c.measureText(step).width + size * .35 : 0) + size * 1.3, h = size * 1.85;
  const cx = align === 'center' ? x : x + w / 2;
  at(c, { x: cx, y: y + h / 2, ...p }, c => {
    box(c, -w / 2, -h / 2, w, h, h * .34, color, 'rgba(28,58,130,.16)');
    let X = -w / 2 + size * .65; X += text(c, s, X, size * .35, size, { color: fg, ls: -.02 });
    if (step) text(c, step, X + size * .35, size * .35, size, { color: 'rgba(255,255,255,.5)', ls: -.02 });
  });
  return w;
}
const stepPill = (c, s, n, t) => pill(c, s, 80, 250, LABEL, t, .05, { size: 38, step: n + '/4' });

/** Black caption with the current word highlighted, as short-form videos do (no voice here, so it carries the story). */
function caption(c, t, words, when, each = .2, y = 1500) {
  const p = pop(t, when, .4), size = 50; c.font = `700 ${size}px ${DISPLAY}`; c.letterSpacing = '-1px';
  const list = words.split(' '), sp = 14, ws = list.map(w => c.measureText(w).width), w = ws.reduce((a, b) => a + b, 0) + sp * (list.length - 1) + 56, cur = Math.floor((t - when) / each);
  at(c, { x: W / 2, y, ...p, blur: 0 }, c => {
    box(c, -w / 2, -48, w, 96, 22, D('#0B0F18', '#2A3348')); let X = -w / 2 + 28;
    list.forEach((s, i) => { text(c, s, X, 17, size, { color: i === cur ? '#7FACFF' : '#fff', ls: -.02 }); X += ws[i] + sp; });
  });
}
function title(c, t, lines, y, size, when = 0) {
  let n = 0;
  lines.forEach(([s, color], li) => {
    let z = size; c.font = `700 ${z}px ${DISPLAY}`; c.letterSpacing = -z * .04 + 'px';
    const full = c.measureText(s).width; if (full > 940) { z *= 940 / full; c.font = `700 ${z}px ${DISPLAY}`; c.letterSpacing = -z * .04 + 'px'; }
    const words = s.split(' '), sp = z * .24, ws = words.map(w => c.measureText(w).width); let X = W / 2 - (ws.reduce((a, b) => a + b, 0) + sp * (words.length - 1)) / 2;
    words.forEach((w, i) => {
      const r = rise(t, when + n++ * .07, 110, .55);
      at(c, { x: X + ws[i] / 2, y: y + li * size * 1.12 + r.y, a: r.a, blur: r.blur }, c => text(c, w, -ws[i] / 2, 0, z, { color, ls: -.04 })); X += ws[i] + sp;
    });
  });
}
function check(c, x, y, r, k, color = GREEN_FILL) {
  if (k <= 0) return;
  at(c, { x, y, s: spring(k) }, c => {
    c.beginPath(); c.arc(0, 0, r, 0, 7); c.fillStyle = color; c.fill();
    c.strokeStyle = '#fff'; c.lineWidth = r * .24; c.lineCap = c.lineJoin = 'round'; c.beginPath(); c.moveTo(-r * .42, r * .02); c.lineTo(-r * .1, r * .34); c.lineTo(r * .44, -r * .3); c.stroke();
  });
}
/** Byeblue's mascot (docs/index.html): a blue screen losing its pixels. mood 0 = sad, 1 = happy. */
function mascot(c, x, y, s, t, mood) {
  at(c, { x, y, s }, c => {
    c.translate(-56, -68); c.fillStyle = BSOD; c.fill(new Path2D('M0 16H96V40H112V72H96V96H112V120H0Z'));
    c.fillStyle = 'rgba(92,151,255,.55)'; c.fillRect(0, 16, 96, 12);
    const blink = (t % 1.7) > 1.55 ? .15 : 1; c.fillStyle = '#fff';
    for (const ex of [28, 64]) c.fillRect(ex, 48 + 8 * (1 - blink), 12, 16 * blink);
    const cy = lerp(94, 78, mood); c.fillRect(24, cy, 8, 8); c.fillRect(72, cy, 8, 8); c.fillRect(32, 86, 40, 8);
    [[112, 8, 16, '#5A90FC'], [120, 56, 16, '#5A90FC'], [136, 28, 10, '#86ADFF'], [130, 88, 10, '#86ADFF']].forEach(([px, py, w, f], i) => {
      const k = (t * .55 + i * .27) % 1; c.save(); c.globalAlpha *= Math.sin(Math.PI * Math.min(1, k * 1.15 + .12)); c.fillStyle = f; c.fillRect(px - 8 + k * 30, py + 6 - k * 34, w, w); c.restore();
    });
  });
}

// ---------- backdrop: soft moving glows and the site's pixel grid
function backdrop(c, t) {
  if (WEB) { c.fillStyle = D('#EDF2FC', '#070B16'); c.fillRect(0, 0, W, H); return; }
  c.fillStyle = '#FBFCFF'; c.fillRect(0, 0, W, H);
  [[.12 + .12 * Math.sin(t * .7), .3 + .07 * Math.cos(t * .6), 620, '130,172,255'], [.95 + .1 * Math.cos(t * .55), .62 + .1 * Math.sin(t * .8), 700, '150,190,255'], [.45 + .25 * Math.sin(t * .4 + 2), .98, 520, '176,214,255']].forEach(([x, y, r, rgb]) => {
    const g = c.createRadialGradient(x * W, y * H, 0, x * W, y * H, r); g.addColorStop(0, `rgba(${rgb},.5)`); g.addColorStop(.5, `rgba(${rgb},.19)`); g.addColorStop(1, `rgba(${rgb},0)`); c.fillStyle = g; c.fillRect(0, 0, W, H);
  });
  c.fillStyle = 'rgba(31,92,240,.13)'; const o = (t * 14) % 45; for (let y = -45 + o; y < H; y += 45) for (let x = 18; x < W; x += 45) c.fillRect(x, y, 5, 5);
}

// ---------- scenes (t = seconds since the scene started)
const bs = new OffscreenCanvas(W, H);
function bluescreen(t) {
  const c = bs.getContext('2d'); c.fillStyle = BSOD; if (WEB) { c.clearRect(0, 0, W, H); c.beginPath(); c.roundRect(...PANEL, 56); c.fill(); } else c.fillRect(0, 0, W, H);
  const face = spring(prog(t, -.25, .6)); at(c, { x: 110, y: 640, s: lerp(.8, 1, face) }, c => text(c, ':(', 0, 0, 330, { color: '#fff', weight: 400, ls: 0 }));
  const type = (s, when, sp = 46) => s.slice(0, Math.max(0, Math.floor((t - when) * sp)));
  text(c, type(L('Ton PC vient', 'Your PC just'), .1), 110, 850, 84, { color: '#fff', weight: 600 }); text(c, type(L('encore de planter.', 'crashed. Again.'), .36), 110, 956, 84, { color: '#fff', weight: 600 });
  text(c, Math.round(100 * Math.pow(prog(t, .3, 1.8), 1.4)) + L(' % terminé', '% complete'), 110, 1110, 56, { color: '#fff', weight: 500, ls: -.01 });
  text(c, type(L('Code d’arrêt :', 'Stop code:'), .8, 60), 110, 1270, 38, { color: '#C9DAFF', weight: 500, ls: 0 }); text(c, type('VIDEO_TDR_FAILURE', 1, 40), 110, 1326, 42, { color: '#fff', weight: 600, font: MONO, ls: 0 });
  return bs;
}
const CELL = 90, PANEL = [0, 290, W, 1200];
function sceneBsod(c, t) {
  if (!WEB) return crash(c, t);
  const k = spring(prog(t, 0, .6)), s = .84 * lerp(.8, 1, k); c.save(); c.globalAlpha *= prog(t, 0, .15); c.translate(W / 2, 890); c.scale(s, s); c.translate(-W / 2, -890); crash(c, t); c.restore();
}
function crash(c, t) {
  const img = bluescreen(t), g = prog(t, 2.1, .4);
  if (t < 2.5) {
    c.drawImage(img, 0, 0);
    if (g > 0) { const f = Math.floor(t * 24); for (let i = 0; i < 9; i++) { const y = rnd(f * 13 + i) * H, h = 20 + rnd(f * 7 + i * 3) * 130, d = (rnd(f * 5 + i * 9) - .5) * 260 * g; c.drawImage(img, 0, y, W, h, d, y, W, h); } }
    return;
  }
  // the screen leaves as pixels, from the top right corner, like the logo
  for (let y = 0; y < H; y += CELL) for (let x = 0; x < W; x += CELL) {
    const id = x / CELL + y / CELL * 12, order = ((W - x) / W * .45 + y / H * .55), k = prog(t, 2.5 + order * .5 + rnd(id) * .14, .6);
    if (k >= 1) continue; const e = inCubic(k) * .6 + k * .4, s = CELL * (1 - e * .85), h = Math.min(CELL, H - y);
    c.save(); c.globalAlpha = 1 - Math.pow(k, 3); c.translate(x + CELL / 2 + e * (300 + rnd(id + 9) * 420), y + CELL / 2 - e * (420 + rnd(id + 4) * 600)); c.rotate(e * (rnd(id + 2) - .5) * 1.2);
    c.drawImage(img, x, y, CELL, h, -s / 2, -s / 2, s + (k ? 0 : 1), s * h / CELL + (k ? 0 : 1)); c.restore();
  }
}
function sceneTitle(c, t) { title(c, t, [[L('Encore planté.', 'Crashed again.'), INK], [L('Mais pourquoi ?', 'But why?'), BLUE]], 880, 146, .12); }

function ring(c, x, y, r, w, k, color, track = TRACK) {
  c.lineWidth = w; c.lineCap = 'round'; c.strokeStyle = track; c.beginPath(); c.arc(x, y, r, 0, 7); c.stroke();
  if (k > .002) { c.strokeStyle = color; c.beginPath(); c.arc(x, y, r, -Math.PI / 2, -Math.PI / 2 + Math.PI * 2 * k); c.stroke(); }
}
function sceneApp(c, t) {
  const k = spring(prog(t, 0, .85)), zoom = 1 + t * .018, iw = 1500, ih = iw * 1290 / 1800;
  at(c, { x: 130, y: lerp(H + 260, 840, k), r: lerp(.2, -.05, k) + Math.sin(t * 1.3) * .004, s: zoom }, c => {
    box(c, 0, 0, iw, ih, 34, '#0A0C12', 'rgba(12,28,74,.5)'); c.save(); c.beginPath(); c.roundRect(0, 0, iw, ih, 34); c.clip(); c.imageSmoothingQuality = 'high'; c.drawImage(assets.app, 0, 0, iw, ih); c.restore();
    c.lineWidth = 3; c.strokeStyle = '#3A4460'; c.beginPath(); c.roundRect(0, 0, iw, ih, 34); c.stroke();
  });
  const p = pop(t, .22, .7), v = outCubic(prog(t, .3, 1));
  at(c, { x: 330, y: 440 + Math.sin(t * 2) * 5, ...p }, c => {
    box(c, -250, -165, 500, 330, 44, CARD, true); text(c, L('Score de stabilité', 'Stability score'), -206, -96, 36, { color: SOFT, weight: 600, ls: -.015 });
    metric(c, String(Math.round(51 * v)), '/100', -212, 62, 178, INK); text(c, L('Instable', 'Unstable'), -206, 124, 42, { color: CORAL, ls: -.02 });
  });
  [[L('5 écrans bleus', '5 blue screens'), CORAL_FILL], [L('14 crashs au total', '14 crashes in all'), AMBER], [L('30 derniers jours', 'Last 30 days'), BLUE_FILL]].forEach(([s, col], i) => pill(c, s, 610, 296 + i * 102, col, t, .85 + i * .16, { size: 41 }));
  caption(c, t, L('Byeblue lit ce que Windows a noté', 'Byeblue reads what Windows logged'), .7, .27);
}

function sceneHistory(c, t) {
  stepPill(c, L('L’historique', 'History'), 1, t);
  const n = CRASH.filter((_, i) => t >= crashTime(i)).length, last = n ? t - crashTime(n - 1) : 9, r = rise(t, .05, 160, .65);
  at(c, { x: 80, y: 370 + r.y, a: r.a, blur: r.blur }, c => {
    box(c, 0, 0, 920, 720, 48, CARD, true);
    text(c, L('Stabilité', 'Stability'), 52, 96, 52); text(c, L('sur 30 jours', 'over 30 days'), 52, 148, 38, { color: SOFT, weight: 600, ls: -.015 });
    at(c, { x: 868, y: 150, s: 1 + .14 * Math.exp(-last * 9) }, c => metric(c, String(n), n > 1 ? L('écrans bleus', 'blue screens') : L('écran bleu', 'blue screen'), 0, 0, 132, CORAL, 'right'));
    const X = i => 52 + (CHART[i][0] - 40) / 1258 * 816, Y = i => 250 + (CHART[i][1] - 360) * 4.1, head = prog(t, .45, 1.35) * 29;
    c.fillStyle = D('#EDF1F9', '#232A39'); for (const y of [260, 380, 500]) c.fillRect(52, y, 816, 3);
    const path = new Path2D(); let hx = X(0), hy = Y(0); path.moveTo(hx, hy);
    for (let i = 1; i < 30; i++) { if (head >= i) { hx = X(i); hy = Y(i); path.lineTo(hx, hy); } else { const f = head - i + 1; if (f > 0) { hx = lerp(X(i - 1), X(i), f); hy = lerp(Y(i - 1), Y(i), f); path.lineTo(hx, hy); } break; } }
    const fill = new Path2D(path); fill.lineTo(hx, 610); fill.lineTo(X(0), 610); fill.closePath(); const g = c.createLinearGradient(0, 260, 0, 610); g.addColorStop(0, 'rgba(31,90,232,.24)'); g.addColorStop(1, 'rgba(31,90,232,0)'); c.fillStyle = g; c.fill(fill);
    c.strokeStyle = BLUE; c.lineWidth = 8; c.lineJoin = c.lineCap = 'round'; c.stroke(path);
    CRASH.forEach(([i], j) => { const e = t - crashTime(j); if (e < 0) return; const s = spring(clamp(e / .5)); c.fillStyle = `rgba(226,69,59,${.22 + .4 * Math.exp(-e * 5)})`; c.beginPath(); c.arc(X(i), Y(i), 30 * s + 60 * outCubic(clamp(e / .5)) * Math.exp(-e * 5), 0, 7); c.fill(); c.fillStyle = CORAL; c.beginPath(); c.arc(X(i), Y(i), 15 * s, 0, 7); c.fill(); });
    [[L('16 nov.', 'Nov 16'), 0], [L('23 nov.', 'Nov 23'), 7], [L('30 nov.', 'Nov 30'), 14], [L('7 déc.', 'Dec 7'), 21]].forEach(([s, i]) => text(c, s, X(i), 665, 31, { color: SOFT, weight: 600, ls: -.01 }));
    text(c, L('Auj.', 'Today'), 868, 665, 31, { color: SOFT, weight: 600, ls: -.01, align: 'right' });
  });
  CRASH.forEach(([, d], i) => at(c, { x: 80 + 84 + i * 188, y: 1200, ...pop(t, crashTime(i) + .05) }, c => {
    box(c, -84, -66, 168, 132, 30, CARD, true); text(c, d, 0, -8, 40, { align: 'center' }); text(c, '0x116', 0, 40, 34, { align: 'center', color: CORAL, font: MONO, weight: 600, ls: -.02 });
  }));
  caption(c, t, L('Cinq écrans bleus, un seul code', 'Five blue screens, one code'), 1.2, .25);
}

function sceneDecode(c, t) {
  stepPill(c, L('Le diagnostic', 'Diagnosis'), 2, t);
  const r = rise(t, .05, 160, .65), m = prog(t, .25, .75), from = '0x00000116', to = 'VIDEO_TDR_FAILURE', len = Math.round(lerp(from.length, to.length, inOut(m)));
  let s = ''; const G = '0123456789ABCDEF_#'; for (let i = 0; i < len; i++) { const k = m * 1.5 - i / len * .5; s += k < .12 ? (from[i] ?? '_') : k > .9 ? to[i] : G[Math.floor(rnd(i * 31 + Math.floor(t * 28) * 7) * G.length)]; }
  at(c, { x: 80, y: 370 + r.y, a: r.a, blur: r.blur }, c => { box(c, 0, 0, 920, 232, 44, CARD, true); text(c, L('Windows dit', 'Windows says'), 48, 78, 36, { color: SOFT, weight: 600, ls: -.015 }); text(c, s, 46, 172, 82, { color: CORAL, font: MONO, weight: 600, ls: -.02, max: 826 }); });
  at(c, { x: 540, y: 745, ...pop(t, 1) }, c => {
    box(c, -460, -115, 920, 230, 44, CARD, true); text(c, L('Module fautif', 'Faulting module'), -412, -38, 36, { color: SOFT, weight: 600, ls: -.015 }); text(c, 'nvlddmkm.sys', -414, 50, 70, { font: MONO, weight: 600, ls: -.03 });
    const w = 236; box(c, 412 - w, -76, w, 62, 20, D('#FDE9E7', '#3A1A1C')); text(c, L('5 fois sur 5', '5 out of 5'), 412 - w / 2, -33, 36, { align: 'center', color: D('#C0302A', '#FF9A90'), ls: -.02 });
    text(c, L('Le pilote NVIDIA', 'NVIDIA driver'), 412, 46, 36, { align: 'right', color: SOFT, weight: 600, ls: -.02 });
  });
  at(c, { x: 540, y: 1028, ...pop(t, 1.75) }, c => {
    box(c, -460, -135, 920, 270, 44, BLUE_FILL, 'rgba(31,90,232,.4)'); text(c, L('Byeblue traduit', 'Byeblue explains'), -412, -62, 36, { color: '#C9DAFF', weight: 600, ls: -.015 }); text(c, L('La carte graphique', 'The graphics card'), -414, 12, 70, { color: '#fff' }); text(c, L('a cessé de répondre.', 'stopped responding.'), -414, 88, 70, { color: '#fff' });
  });
  const b = pop(t, 2.3), v = outCubic(prog(t, 2.35, .7));
  at(c, { x: 540, y: 1290, ...b }, c => { const n = String(Math.round(387 * v)); c.font = `700 116px ${DISPLAY}`; const full = 250; metric(c, n, '', -400, 40, 116, BLUE); text(c, L('codes d’arrêt Windows', 'Windows stop codes'), -400 + full, -6, 46, { ls: -.02 }); text(c, L('reconnus par l’app', 'known to the app'), -400 + full, 46, 46, { color: SOFT, weight: 600, ls: -.02 }); });
  caption(c, t, L('Un code illisible devient une phrase', 'A cryptic code, in plain words'), .7, .42);
}

function sceneCause(c, t) {
  title(c, t, [[L('Cause probable :', 'Likely cause:'), INK], [L('le pilote graphique', 'the graphics driver'), BLUE]], WEB ? 480 : 620, 132, .08);
  const k = spring(prog(t, .28, .9)); at(c, { x: 530, y: lerp(H + 500, WEB ? 1130 : 1370, k), s: 1, r: Math.sin(t * 3) * .02 }, c => mascot(c, 0, 0, 5.6, t + .3, 0));
}

function sceneFixes(c, t) {
  stepPill(c, L('Les correctifs', 'Fixes'), 3, t);
  const v = outCubic(prog(t, .15, .7)); at(c, { x: 540, y: 600, ...pop(t, .1) }, c => { metric(c, String(Math.round(19 * v)), L('correctifs', 'fixes'), 0, 0, 230, INK, 'center'); text(c, L('triés selon ton matériel', 'sorted for your hardware'), 0, 72, 46, { color: SOFT, weight: 600, align: 'center', ls: -.02 }); });
  FIXES.forEach((s, i) => {
    const r = rise(t, .4 + i * .12, 120, .6), on = outExpo(prog(t, 1 + i * .42, .35)), y = 760 + i * 172;
    at(c, { x: 80, y: y + r.y, a: r.a, blur: r.blur }, c => {
      box(c, 0, 0, 920, 146, 38, CARD, true); text(c, s, 46, 89, 47, { ls: -.025, max: 690 });
      const col = `rgb(${lerp(D(203, 62), 15, on)},${lerp(D(211, 71), 143, on)},${lerp(D(226, 92), 87, on)})`; box(c, 766, 43, 112, 60, 30, col); c.save(); c.shadowColor = 'rgba(0,0,0,.25)'; c.shadowBlur = 8; c.beginPath(); c.arc(lerp(796, 848, on), 73, 23, 0, 7); c.fillStyle = '#fff'; c.fill(); c.restore();
      const f = t - 1 - i * .42; if (f > 0) { c.strokeStyle = `rgba(15,143,87,${.8 * Math.exp(-f * 3)})`; c.lineWidth = 5; c.beginPath(); c.roundRect(0, 0, 920, 146, 38); c.stroke(); }
    });
  });
  pill(c, L('↺  Réglages annulables', '↺  Settings can be undone'), 540, 1300, D('#DDF3E8', '#10301F'), t, 2.35, { size: 42, align: 'center', fg: D('#0A6B40', '#5FE0A5') });
  caption(c, t, L('Rien ne change sans ton accord', 'Nothing changes without your OK'), .75, .4);
}

function confetti(c, t, x, y, n, seed) {
  if (t < 0 || t > 2.4) return; const cols = ['#1F5CF0', '#5A90FC', '#A9C5FF', '#0F8F57', '#5FD6A0', '#FFB648'];
  for (let i = 0; i < n; i++) {
    const a = rnd(i + seed) * Math.PI * 2, v = 500 + rnd(i * 3 + seed) * 1300, d = (1 - Math.exp(-2.6 * t)) / 2.6, s = (12 + rnd(i * 7) * 22) * (1 - prog(t, 1, 1.3));
    c.save(); c.globalAlpha *= 1 - prog(t, 1.3, 1); c.translate(x + Math.cos(a) * v * d, y + Math.sin(a) * v * d + 420 * t * t); c.rotate(a + t * (rnd(i * 5) - .5) * 12); c.fillStyle = cols[i % 6]; c.fillRect(-s / 2, -s / 2, s, s); c.restore();
  }
}
function sceneTest(c, t) {
  stepPill(c, L('Le test de stabilité', 'Stability test'), 4, t);
  const done = STAGES.filter((_, i) => t >= stageTime(i) + .12).length, k = inOut(prog(t, .5, 1.85)), ok = prog(t, 2.45, .5), col = ok > 0 ? GREEN : BLUE, r = rise(t, .05, 150, .65);
  at(c, { x: 80, y: 365 + r.y, a: r.a, blur: r.blur }, c => {
    box(c, 0, 0, 920, 350, 48, CARD, true); ring(c, 190, 175, 112, 24, k, col); at(c, { x: 190, y: 196, s: 1 + .12 * Math.exp(-Math.max(0, t - 2.45) * 8) * (ok > 0) }, c => text(c, done + '/7', 0, 8, 88, { align: 'center', color: col, ls: -.05 }));
    metric(c, String(Math.round(24 * k)), L('min sous charge', 'min under load'), 356, 160, 128, INK);
    if (!ok) text(c, L('Test rapide en cours…', 'Quick test running…'), 360, 240, 44, { color: SOFT, weight: 600, ls: -.02 }); else at(c, { x: 360, y: 226, s: lerp(.9, 1, spring(ok)), a: ok * 4 }, c => { check(c, 26, 0, 28, 1); text(c, L('Aucune erreur détectée', 'No errors found'), 70, 16, 46, { color: GREEN, ls: -.025, max: 455 }); });
  });
  STAGES.forEach(([s, m], i) => {
    const e = rise(t, .2 + i * .05, 100, .5), d = prog(t, stageTime(i) + .12, .4), y = 752 + i * 93;
    at(c, { x: 80, y: y + e.y, a: e.a, blur: e.blur }, c => {
      box(c, 0, 0, 920, 80, 26, CARD, D('rgba(28,58,130,.1)', 'rgba(0,0,0,.3)')); const run = prog(t, stageTime(i) - .12, .24); if (run > 0 && d < 1) { c.save(); c.globalAlpha *= 1 - d; c.beginPath(); c.roundRect(0, 0, 920, 80, 26); c.clip(); c.fillStyle = D('#DCE8FF', '#1B2A4A'); c.fillRect(0, 0, 920 * run, 80); c.restore(); }
      c.lineWidth = 5; c.strokeStyle = TRACK; c.beginPath(); c.arc(52, 40, 20, 0, 7); c.stroke(); check(c, 52, 40, 24, d);
      text(c, s, 98, 54, 40, { weight: 600, ls: -.02 }); text(c, m + ' min', 884, 53, 36, { align: 'right', color: SOFT, weight: 600, font: MONO, ls: -.03 });
    });
  });
  caption(c, t, L('Il vérifie que ton matériel tient', 'It checks your hardware holds up'), .6, .3);
  confetti(c, t - 2.45, 270, 540, 90, 5); confetti(c, t - 2.5, 860, 560, 70, 90);
}

function sceneFree(c, t) {
  title(c, t, [[L('Gratuit.', 'Free.'), INK], ['Open source.', BLUE]], 480, 140, .03);
  const cards = [[L('€', 'cents'), L('à payer', 'to pay'), 9], [L('compte', 'accounts'), L('à créer', 'to create'), 8], [L('pub', 'ads'), L('dans l’app', 'in the app'), 7], [L('télémétrie', 'telemetry'), L('envoyée', 'sent'), 9]];
  cards.forEach(([u, l, from], i) => {
    const x = 80 + 220 + (i % 2) * 480, y = 850 + Math.floor(i / 2) * 290, n = Math.round(from * (1 - outCubic(prog(t, .3 + i * .13, .55))));
    at(c, { x, y, ...pop(t, .25 + i * .13) }, c => { box(c, -220, -128, 440, 256, 44, CARD, true); metric(c, String(n), u, -176, 26, 148, BLUE); text(c, l, -172, 88, 42, { color: SOFT, weight: 600, ls: -.02 }); });
  });
  at(c, { x: 540, y: 1420, ...pop(t, .77) }, c => { box(c, -460, -110, 920, 220, 44, INK, 'rgba(16,21,31,.35)'); metric(c, String(Math.round(14 * outCubic(prog(t, .8, .6)))), L('langues', 'languages'), -412, 46, 140, '#fff'); text(c, L('Windows 10 et 11', 'Windows 10 and 11'), 412, -4, 42, { color: '#fff', align: 'right', ls: -.02 }); text(c, L('Rien à installer', 'Nothing to install'), 412, 50, 42, { color: '#A3ABBC', weight: 600, align: 'right', ls: -.02 }); });
}

const BITS = [[284, 108, 48, 8, '#3F7DFA'], [332, 180, 48, 8, '#5A90FC'], [332, 280, 48, 8, '#5A90FC'], [284, 356, 48, 8, '#3F7DFA'], [356, 120, 32, 6, '#86ADFF'], [404, 232, 32, 6, '#A9C5FF'], [356, 364, 32, 6, '#86ADFF']];
function logo(c, t) { // drawn in the 512 box of branding/logo.svg, centred
  c.translate(-256, -256); const p = spring(prog(t, 0, .6)); c.save(); c.translate(256, 256); c.scale(p, p); c.translate(-256, -256);
  const g = c.createLinearGradient(16, 16, 496, 496); g.addColorStop(0, '#16223F'); g.addColorStop(1, '#080C17'); box(c, 16, 16, 480, 480, 124, g, 'rgba(12,28,74,.4)'); c.restore();
  const b = c.createLinearGradient(92, 112, 312, 400); b.addColorStop(0, '#5C97FF'); b.addColorStop(1, '#1F5CF0'); const shape = new Path2D('M120 112H264V160H312V256H264V304H312V352H264V400H120A28 28 0 0 1 92 372V140A28 28 0 0 1 120 112Z');
  // the blue screen is put together from 48 px blocks
  c.save(); c.clip(shape); c.fillStyle = b; for (let y = 0; y < 6; y++) for (let x = 0; x < 5; x++) { const k = outExpo(prog(t, .2 + rnd(x + y * 5) * .4, .4)); if (k > 0) { const s = 48.6 * k; c.fillRect(92 + x * 48 - (x ? 4 : 0) + 24 - s / 2, 112 + y * 48 + 24 - s / 2, s, s); } } if (t > 1) c.fill(shape); c.restore();
  BITS.forEach(([x, y, w, r, f], i) => { const k = outExpo(prog(t, .5 + i * .06, .6)), o = (1 - k) * 300, fl = t > 1.2 ? Math.sin(t * 2.2 + i) * 4 : 0; c.save(); c.globalAlpha *= k; c.fillStyle = f; c.beginPath(); c.roundRect(x + o + fl * .6, y - o * .7 + fl, w, w, r); c.fill(); c.restore(); });
}
function sceneEnd(c, t) {
  const k = inOut(prog(t, 1, .5)); c.font = `700 170px ${DISPLAY}`; c.letterSpacing = '-7px'; const wb = c.measureText('Bye').width, w = wb + c.measureText('blue').width, total = 230 + 36 + w, lx = W / 2 - total / 2 + 115;
  at(c, { x: lerp(W / 2, lx, k), y: lerp(620, 470, k), s: lerp(1, .49, k) }, c => logo(c, t));
  c.save(); c.beginPath(); c.rect(lx + 130, 300, 900, 340); c.clip(); at(c, { x: lx + 151 - (1 - outExpo(prog(t, 1.25, .6))) * 420, y: 526, a: prog(t, 1.25, .2) }, c => { text(c, 'Bye', 0, 0, 170, { ls: -.041 }); text(c, 'blue', wb, 0, 170, { color: BLUE, ls: -.041 }); }); c.restore();
  title(c, t, [[L('Adieu,', 'Bye,'), INK], [L('écran bleu.', 'blue screen.'), BLUE]], 800, 144, 1.4);
  const b = pop(t, 1.75), pulse = 1 + .018 * Math.max(0, Math.sin((t - 2.3) * 4)) * (t > 2.3);
  at(c, { x: 540, y: 1105, ...b, s: b.s * pulse }, c => { const bw = L(760, 580); box(c, -bw / 2, -70, bw, 140, 40, INK, 'rgba(16,21,31,.35)'); c.translate(380 - bw / 2, 0); c.strokeStyle = '#fff'; c.lineWidth = 7; c.lineCap = c.lineJoin = 'round'; c.beginPath(); c.moveTo(-312, -26); c.lineTo(-312, 12); c.moveTo(-328, -4); c.lineTo(-312, 12); c.lineTo(-296, -4); c.moveTo(-338, 30); c.lineTo(-286, 30); c.stroke(); text(c, L('Télécharger gratuitement', 'Download for free'), -254, 18, 52, { color: '#fff', ls: -.025, max: 590 }); });
  at(c, { x: 540, y: 1270, ...pop(t, 2) }, c => text(c, 'byeblue.app', 0, 0, 78, { align: 'center', color: BLUE }));
  const m = spring(prog(t, 1.9, .9)); at(c, { x: 530, y: lerp(H + 420, 1660, m), r: Math.sin(t * 2.4) * .025 }, c => mascot(c, 0, 0, 3.5, t, 1));
}

const SCENES = { bsod: sceneBsod, title: sceneTitle, app: sceneApp, history: sceneHistory, decode: sceneDecode, cause: sceneCause, fixes: sceneFixes, test: sceneTest, free: sceneFree, end: sceneEnd };
function compose(c, t) {
  backdrop(c, t);
  ORDER.forEach(([name, end]) => {
    const start = CUT[name]; if (name === 'bsod' || t < start || t >= end) return;
    const out = inCubic(prog(t, end - .22, .22)); c.save();
    if (out > 0 && name !== 'end') { c.globalAlpha = 1 - out; c.translate(W / 2, H / 2 - out * 260); c.scale(1 + out * .05, 1 + out * .05); c.translate(-W / 2, -H / 2); }
    SCENES[name](c, t - start); c.restore();
  });
  if (t < 3.8) sceneBsod(c, t);
}

// ---------- final pass: motion blur around the cuts, then a red/blue split
const mk = () => { const o = new OffscreenCanvas(W, H); return [o, o.getContext('2d')]; };
const [sub, subC] = mk(), [acc, accC] = mk(), [tint, tintC] = mk();
export function draw(c, t) {
  const near = Object.values(CUT).some(s => t > s - .24 && t < s + .5), n = near ? 14 : 1;
  for (let i = 0; i < n; i++) { subC.globalAlpha = 1; compose(subC, t + i / n * .6 / FPS); accC.globalAlpha = 1 / (i + 1); accC.drawImage(sub, 0, 0); }
  let a = t > 2.1 && t < 2.5 ? 10 + 22 * rnd(Math.floor(t * 24)) : 0;
  for (const s of Object.values(CUT)) if (s >= 3 || WEB) { const d = t - s; if (d > -.2 && d < .45) a = Math.max(a, d < 0 ? 26 * inCubic(1 + d / .2) : 26 * Math.pow(1 - d / .45, 2)); }
  c.globalCompositeOperation = 'source-over'; c.globalAlpha = 1;
  if (a < .5) { c.drawImage(acc, 0, 0); return; }
  c.fillStyle = '#000'; c.fillRect(0, 0, W, H);
  for (const [col, d] of [['#f00', -1], ['#0f0', 0], ['#00f', 1]]) {
    tintC.globalCompositeOperation = 'source-over'; tintC.drawImage(acc, 0, 0); tintC.globalCompositeOperation = 'multiply'; tintC.fillStyle = col; tintC.fillRect(0, 0, W, H);
    c.globalCompositeOperation = 'lighter'; const m = Math.abs(a) * 1.02; c.drawImage(tint, d * a - (d ? m : 0), d * a * .35 - (d ? m : 0), W + (d ? 2 * m : 0), H + (d ? 2 * m : 0));
  }
  c.globalCompositeOperation = 'source-over';
}
