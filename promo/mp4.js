// Minimal MP4 writer: one H.264 track and one AAC track, index first so the file starts playing at once.
const str = s => [...s].map(x => x.charCodeAt(0)), u16 = n => [n >> 8 & 255, n & 255], u32 = n => [n >>> 24, n >>> 16 & 255, n >>> 8 & 255, n & 255];
const flat = p => { const out = []; const go = x => { if (typeof x === 'number') out.push(x); else for (const y of x) go(y); }; go(p); return out; };
const box = (type, ...p) => { const b = flat(p); return [...u32(b.length + 8), ...str(type), ...b]; };
const full = (type, v, f, ...p) => box(type, v, f >> 16 & 255, f >> 8 & 255, f & 255, ...p);
const MATRIX = [0x10000, 0, 0, 0, 0x10000, 0, 0, 0, 0x40000000].map(u32);

const desc = (tag, ...p) => { const b = flat(p); return [tag, 0x80, 0x80, 0x80, b.length, ...b]; };
function track(t, id, movieScale) {
  const dur = t.samples.reduce((a, s) => a + s.dur, 0), movieDur = Math.round(dur / t.scale * movieScale), v = t.kind === 'video';
  const entry = v
    ? box('avc1', [0, 0, 0, 0, 0, 0], u16(1), new Array(16).fill(0), u16(t.width), u16(t.height), u32(0x480000), u32(0x480000), u32(0), u16(1), new Array(32).fill(0), u16(24), [255, 255], box('avcC', t.config), box('colr', str('nclx'), u16(t.color[0]), u16(t.color[1]), u16(t.color[2]), t.color[3] ? 0x80 : 0), box('pasp', u32(1), u32(1)))
    : box('mp4a', [0, 0, 0, 0, 0, 0], u16(1), new Array(8).fill(0), u16(2), u16(16), u32(0), u16(t.scale), [0, 0], full('esds', 0, 0, desc(3, u16(id), 0, desc(4, 0x40, 0x15, [0, 0, 0], u32(t.bitrate), u32(t.bitrate), desc(5, t.config)), desc(6, 2))));
  const stts = []; for (const s of t.samples) { const l = stts[stts.length - 1]; if (l && l[1] === s.dur) l[0]++; else stts.push([1, s.dur]); }
  const keys = t.samples.map((s, i) => s.key ? i + 1 : 0).filter(Boolean);
  const stbl = box('stbl', full('stsd', 0, 0, u32(1), entry), full('stts', 0, 0, u32(stts.length), stts.map(x => x.map(u32))), v ? full('stss', 0, 0, u32(keys.length), keys.map(u32)) : [],
    full('stsc', 0, 0, u32(t.chunks.length), t.chunks.map((k, i) => [u32(i + 1), u32(k.n), u32(1)])), full('stsz', 0, 0, u32(0), u32(t.samples.length), t.samples.map(s => u32(s.data.length))), full('stco', 0, 0, u32(t.chunks.length), t.chunks.map(k => u32(k.offset))));
  return box('trak', full('tkhd', 0, 3, u32(0), u32(0), u32(id), u32(0), u32(movieDur), u32(0), u32(0), u16(0), u16(0), u16(v ? 0 : 0x100), u16(0), MATRIX, u32((t.width || 0) << 16), u32((t.height || 0) << 16)),
    box('mdia', full('mdhd', 0, 0, u32(0), u32(0), u32(t.scale), u32(dur), u16(0x55C4), u16(0)), full('hdlr', 0, 0, u32(0), str(v ? 'vide' : 'soun'), u32(0), u32(0), u32(0), str(v ? 'Video' : 'Sound'), 0),
      box('minf', v ? full('vmhd', 0, 1, new Array(8).fill(0)) : full('smhd', 0, 0, u32(0)), box('dinf', full('dref', 0, 0, u32(1), full('url ', 0, 1))), stbl)));
}

/** tracks: [{kind, scale, samples:[{data,dur,key}], config, ...}] */
export function mp4(tracks) {
  const order = []; tracks.forEach(t => { t.chunks = []; let i = 0, time = 0; while (i < t.samples.length) { const start = time, from = i; let n = 0; while (i < t.samples.length && (time - start) / t.scale < .5) { time += t.samples[i].dur; i++; n++; } const k = { n, offset: 0, at: start / t.scale, list: t.samples.slice(from, i) }; t.chunks.push(k); order.push(k); } });
  order.sort((a, b) => a.at - b.at);
  const head = box('ftyp', str('isom'), u32(512), str('isomiso2avc1mp41'));
  const moov = () => box('moov', full('mvhd', 0, 0, u32(0), u32(0), u32(1000), u32(Math.max(...tracks.map(t => Math.round(t.samples.reduce((a, s) => a + s.dur, 0) / t.scale * 1000)))), u32(0x10000), u16(0x100), new Array(10).fill(0), MATRIX, new Array(24).fill(0), u32(tracks.length + 1)), tracks.map((t, i) => track(t, i + 1, 1000)));
  let pos = head.length + moov().length + 8; for (const k of order) { k.offset = pos; for (const s of k.list) pos += s.data.length; }
  const m = moov(), out = new Uint8Array(pos); out.set(head, 0); out.set(m, head.length); let p = head.length + m.length; out.set([...u32(pos - p), ...str('mdat')], p); p += 8;
  for (const k of order) for (const s of k.list) { out.set(s.data, p); p += s.data.length; }
  return out;
}
