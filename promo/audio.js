// Soundtrack made from oscillators and noise only: no sample, no voice, no rights to clear.
import { CUES, DURATION } from './scenes.js';

export async function soundtrack(rate = 48000) {
  const a = new OfflineAudioContext(2, Math.ceil(DURATION * rate), rate);
  const master = a.createGain(), comp = a.createDynamicsCompressor(); master.gain.value = .8; comp.threshold.value = -14; comp.ratio.value = 5; comp.attack.value = .004; comp.release.value = .16;
  master.connect(comp).connect(a.destination); master.gain.setValueAtTime(.8, DURATION - 1.1); master.gain.linearRampToValueAtTime(0, DURATION - .02);
  const music = a.createGain(); music.gain.value = .75; music.connect(master); const fx = a.createGain(); fx.gain.value = .85; fx.connect(master);
  let seed = 7; const noise = a.createBuffer(1, rate * 2, rate), nd = noise.getChannelData(0); for (let i = 0; i < nd.length; i++) { seed = (seed * 16807) % 2147483647; nd[i] = seed / 1073741823.5 - 1; }

  const env = (g, t, v, at, dec) => { g.gain.setValueAtTime(.0001, t); g.gain.linearRampToValueAtTime(v, t + at); g.gain.exponentialRampToValueAtTime(.0001, t + at + dec); };
  const tone = (t, f, v, dec, { type = 'sine', to, at = .004, out = fx, lp, pan = 0 } = {}) => {
    const o = a.createOscillator(), g = a.createGain(), p = a.createStereoPanner(); o.type = type; o.frequency.setValueAtTime(f, t); if (to) o.frequency.exponentialRampToValueAtTime(to, t + at + dec * .7); env(g, t, v, at, dec); p.pan.value = pan;
    if (lp) { const q = a.createBiquadFilter(); q.type = 'lowpass'; q.frequency.value = lp; o.connect(q).connect(g); } else o.connect(g); g.connect(p).connect(out); o.start(t); o.stop(t + at + dec + .05);
  };
  const hiss = (t, v, at, dec, f0, f1, { q = 1, type = 'bandpass', out = fx } = {}) => {
    const s = a.createBufferSource(), b = a.createBiquadFilter(), g = a.createGain(); s.buffer = noise; s.loop = true; b.type = type; b.Q.value = q; b.frequency.setValueAtTime(f0, t); b.frequency.exponentialRampToValueAtTime(f1, t + at + dec); env(g, t, v, at, dec); s.connect(b).connect(g).connect(out); s.start(t, (t * .37) % 1.5); s.stop(t + at + dec + .05);
  };
  const scale = [523.25, 587.33, 659.25, 783.99, 880, 1046.5, 1174.66, 1318.5];

  const play = {
    beep: t => tone(t, 220, .09, .12, { type: 'square', lp: 900 }),
    glitch: t => { for (let i = 0; i < 9; i++) tone(t + i * .043, 90 + (i * 137) % 700, .12, .035, { type: 'sawtooth', lp: 2600, pan: i % 2 ? .5 : -.5 }); hiss(t, .16, .01, .4, 3000, 900, { q: .6 }); },
    crumble: t => { tone(t, 120, .5, .5, { to: 34 }); for (let i = 0; i < 26; i++) tone(t + Math.pow(i / 26, .8) * .8, 500 + i * 62, .035, .05, { type: 'square', lp: 4000, pan: (i % 5 - 2) / 3 }); hiss(t, .22, .02, .7, 700, 5200, { q: .7 }); },
    whoosh: t => { hiss(t - .2, .34, .2, .28, 380, 3600, { q: .9 }); tone(t, 95, .42, .24, { to: 42 }); },
    pop: (t, i = 0) => tone(t, scale[i] * .75, .2, .13, { to: scale[i] * 1.12 }),
    hit: (t, i) => { tone(t, 190, .34, .18, { to: 70 }); tone(t, 392 - i * 14, .08, .22, { type: 'triangle' }); },
    switch: (t, i) => { hiss(t, .16, .001, .03, 3800, 2600, { q: 1.4 }); tone(t + .03, scale[2 + i], .13, .2, { type: 'triangle' }); },
    tick: (t, i) => tone(t, scale[i], .13, .2, { type: 'triangle', pan: i / 6 - .5 }),
    count: (t, d) => { for (let i = 0; i < 18; i++) { const k = 1 - Math.pow(1 - i / 18, .5); tone(t + k * d, 1300 + i * 45, .035, .025, { type: 'square', lp: 5200 }); } },
    sad: t => { tone(t, 330, .16, .3, { type: 'triangle', to: 294 }); tone(t + .28, 262, .16, .5, { type: 'triangle', to: 220 }); },
    success: t => [523.25, 659.25, 783.99, 1046.5].forEach((f, i) => { tone(t + i * .07, f, .15, .65, { type: 'triangle', pan: (i - 1.5) / 3 }); tone(t + i * .07, f * 2, .035, .5); }),
    assemble: t => { for (let i = 0; i < 16; i++) tone(t + i * .042, 320 + i * 55, .04, .06, { type: 'square', lp: 3600, pan: (i % 5 - 2) / 3 }); }
  };
  CUES.forEach(([n, t, x]) => play[n](t, x));

  // Bed: 120 BPM, so every cut of the video falls on a beat
  tone(.02, 55, .22, 2.4, { type: 'sawtooth', lp: 190, at: .3, out: music });
  const chords = [[174.6, 220, 261.6, 329.6], [196, 246.9, 293.7, 392], [220, 261.6, 329.6, 392], [164.8, 246.9, 293.7, 392]];
  for (let bar = 0, t = 3; t < DURATION - 1; bar++, t += 2) {
    const ch = chords[bar % 4], len = Math.min(2, DURATION - t);
    ch.forEach((f, i) => { const o = a.createOscillator(), q = a.createBiquadFilter(), g = a.createGain(), p = a.createStereoPanner(); o.type = 'sawtooth'; o.frequency.value = f; o.detune.value = i % 2 ? 6 : -6; q.type = 'lowpass'; q.frequency.setValueAtTime(420, t); q.frequency.linearRampToValueAtTime(1050, t + len * .6); g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(.05, t + .12); g.gain.setValueAtTime(.05, t + len - .15); g.gain.linearRampToValueAtTime(0, t + len + .12); p.pan.value = (i - 1.5) / 2.2; o.connect(q).connect(g).connect(p).connect(music); o.start(t); o.stop(t + len + .2); });
    for (let b = 0; b < 4 && t + b * .5 < DURATION - 1.5; b++) {
      const tb = t + b * .5; tone(tb, 130, .42, .2, { to: 44, out: music }); hiss(tb + .25, .05, .001, .05, 8200, 7600, { type: 'highpass', q: .7, out: music }); tone(tb, ch[0] / 2, .2, .3, { type: 'triangle', lp: 420, out: music }); tone(tb + .25, ch[0] / 2, .13, .2, { type: 'triangle', lp: 420, out: music });
      if (b % 2) hiss(tb, .09, .001, .11, 1900, 1500, { q: .6, out: music });
      for (let e = 0; e < 2; e++) tone(tb + e * .25, ch[(b * 2 + e * 3 + bar) % 4] * 2, .06, .24, { type: 'triangle', out: music, pan: e ? .35 : -.35 });
    }
  }
  // Louder, with peaks rounded off below 0 dB
  const mix = await a.startRendering();
  for (let c = 0; c < 2; c++) { const d = mix.getChannelData(c); for (let i = 0; i < d.length; i++) { const x = d[i] * 3.2, m = Math.abs(x); d[i] = m < .55 ? x : Math.sign(x) * (.55 + .36 * Math.tanh((m - .55) / .36)); } }
  return mix;
}
