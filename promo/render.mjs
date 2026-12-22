// Renders the presentation video with the installed Chrome (nothing to install).
//   node promo/render.mjs                      writes promo/byeblue-presentation.mp4
//   node promo/render.mjs --lang en            English version: promo/byeblue-presentation-en.mp4 (works with every mode, like --theme dark)
//   node promo/render.mjs --web [--lang en] [--theme dark]   silent loop for the site: docs/video/loop-<lang>-<theme>.mp4
//   node promo/render.mjs shots 4 0.3 1,2,3    contact sheet: columns, scale, times  -> --out folder
//   node promo/render.mjs verify 1,5,9         compares the finished file with the source frames
//   node promo/render.mjs serve                live preview in a browser
import { spawn } from 'node:child_process';
import http from 'node:http'; import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'), args = process.argv.slice(2), oi = args.indexOf('--out'), out = oi >= 0 ? path.resolve(args.splice(oi, 2)[1]) : path.join(root, 'promo'), li = args.indexOf('--lang'), lang = li >= 0 ? args.splice(li, 2)[1] : 'fr', ti = args.indexOf('--theme'), theme = ti >= 0 ? args.splice(ti, 2)[1] : 'light', wi = args.indexOf('--web'), web = wi >= 0 && !!args.splice(wi, 1), mode = args[0] || 'render';
const types = { '.html': 'text/html', '.js': 'text/javascript', '.png': 'image/png', '.mp4': 'video/mp4', '.css': 'text/css', '.svg': 'image/svg+xml', '.webp': 'image/webp' };
const server = http.createServer((q, r) => {
  const u = new URL(q.url, 'http://x').pathname;
  if (q.method === 'POST' && u.startsWith('/save/')) { const b = path.basename(u), f = path.join(b.startsWith('loop-') ? path.join(root, 'docs/video') : b.endsWith('.mp4') ? path.join(root, 'promo') : out, b); fs.mkdirSync(path.dirname(f), { recursive: true }); q.pipe(fs.createWriteStream(f)).on('finish', () => { console.log('->', f); r.end(); }); return; }
  const f = path.join(root, decodeURIComponent(u)); if (!/^[\\/](promo|docs)[\\/]/.test(f.slice(root.length)) || !fs.existsSync(f) || fs.statSync(f).isDirectory()) { r.writeHead(404).end(); return; }
  const size = fs.statSync(f).size, m = /bytes=(\d+)-(\d*)/.exec(q.headers.range || ''), a = m ? +m[1] : 0, b = m && m[2] ? +m[2] : size - 1;
  r.writeHead(m ? 206 : 200, { 'content-type': types[path.extname(f)] || 'application/octet-stream', 'cache-control': 'no-store', 'accept-ranges': 'bytes', 'content-length': b - a + 1, ...(m && { 'content-range': `bytes ${a}-${b}/${size}` }) }); fs.createReadStream(f, { start: a, end: b }).pipe(r);
});
await new Promise(r => server.listen(mode === 'serve' ? 5178 : 0, '127.0.0.1', r)); const url = `http://127.0.0.1:${server.address().port}/promo/index.html?lang=${lang}&theme=${theme}${web ? '&web=1' : ''}`;
if (mode === 'serve') console.log(url); else {
  const wait = ms => new Promise(r => setTimeout(r, ms)), dir = fs.mkdtempSync(path.join(os.tmpdir(), 'byeblue-video-')), exe = process.env.CHROME || (process.platform === 'darwin' ? '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome' : 'C:/Program Files/Google/Chrome/Application/chrome.exe');
  const chrome = spawn(exe, ['--headless=new', '--remote-debugging-port=0', '--user-data-dir=' + dir, '--no-first-run', '--no-default-browser-check', '--autoplay-policy=no-user-gesture-required', url], { stdio: 'ignore' }); let code = 0;
  try {
    const pf = path.join(dir, 'DevToolsActivePort'); for (let i = 0; i < 150 && !(fs.existsSync(pf) && fs.readFileSync(pf, 'utf8').includes('\n')); i++) await wait(100);
    const port = fs.readFileSync(pf, 'utf8').split('\n')[0]; let page; for (let i = 0; i < 50 && !page; i++) { page = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find(x => x.type === 'page'); if (!page) await wait(100); }
    const ws = new WebSocket(page.webSocketDebuggerUrl), pending = new Map(); let id = 0; await new Promise(r => ws.onopen = r);
    ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id) { pending.get(m.id)(m); pending.delete(m.id); } else if (m.method === 'Runtime.consoleAPICalled') console.log(...m.params.args.map(a => a.value ?? a.description)); else if (m.method === 'Runtime.exceptionThrown') console.log('erreur', m.params.exceptionDetails.exception?.description); };
    const send = (method, params = {}) => new Promise(r => { pending.set(++id, r); ws.send(JSON.stringify({ id, method, params })); }); await send('Runtime.enable');
    const run = async x => { const r = await send('Runtime.evaluate', { expression: x, awaitPromise: true, returnByValue: true }), d = r.result?.exceptionDetails; if (d) throw new Error(d.exception?.description || d.text); return r.result.result.value; };
    for (let i = 0; i < 100 && !(await run('!!window.loaded')); i++) await wait(100);
    const list = s => JSON.stringify(s.split(',').map(Number));
    console.log(await run(mode === 'shots' ? `shots(${list(args[3])},${+args[1]},${+args[2]})` : mode === 'verify' ? `verify(${list(args[1])})` : 'render()'));
    await Promise.race([send('Browser.close'), wait(1500)]);
  } catch (e) { console.error(e); code = 1; chrome.kill(); }
  await wait(800); try { fs.rmSync(dir, { recursive: true, force: true }); } catch { } process.exit(code);
}
