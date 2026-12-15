// Проверка связи дока 0.8 с хабом: образцовый хаб из kit.txt (в этом же процессе), выдуманные kapsula.txt,
// metla.txt и core.txt и док без окна (--headless --testhook, настройки во временной папке).
// Смотрим, что док публикует (dock.settings, dock.tray, dock.keys, dock.apps, dock.widgets) и что отвечает на
// settings.set, settings.run, tray.run, quit и проверочные команды test.* — так, как это написано в src/DockHub.cs,
// src/Model.cs (Describe, Apply) и src/DockWindow.cs. Второй запуск — с state.json от 0.7.x: вид читается как «нет»,
// а уборка за 0.7.x (Legacy) без окна не идёт.
// Без окна док не рисует верхнюю полосу, не пишет в реестр и не перезапускает Проводник: TabletPostureTaskbar,
// запись Run\Dock и процессы explorer.exe здесь только читаются (reg query, tasklist) — до, по ходу и после.
// Чего здесь нет. Верхняя полоса без окна не создаётся (DockWindow.BarMode), поэтому её связь с хабом не проверяется:
// Ctrl+Alt+F2 в dock.keys с on: true, focus.set для core.txt, menu.run разделам <app>.menu, show для core.txt и
// metla.txt из её меню, switcher.show для smena.txt, окно острова (hwnd, expanded) и уход полосы от игры. dock.keys
// здесь всегда с on: false. Что док сделал с hub.theme, kapsula.island и <app>.menu, в test.state не видно:
// проверяется только, что он их обработал без ошибки (метка metla.bin после них, в конце нет dock.log) и живёт дальше.
//   node tools/hubtest.js <папка kit.txt> <Dock.exe>
// Порт хаба — 48971 (не 42080: там настоящий хаб core.txt). HUBTEST_PORT=0 — любой свободный: для двух проверок разом.
// Код выхода: 0 — всё прошло, 1 — хоть одна проверка не прошла (или проверка не запустилась).
'use strict';
const { spawn, execFileSync } = require('child_process');
const path = require('path');
const fs = require('fs');
const os = require('os');

const KIT = process.argv[2], EXE = process.argv[3];
if (!KIT || !EXE) {
  console.log('usage: node tools/hubtest.js <kit.txt folder> <path to Dock.exe>');
  process.exit(1);
}
const PORT = process.env.HUBTEST_PORT ? Number(process.env.HUBTEST_PORT) : 48971;
if (!(Number.isInteger(PORT) && PORT >= 0 && PORT < 65536) || PORT === 42080) {
  console.log('HUBTEST_PORT: 0 or a free port other than 42080 (the real core.txt hub)');
  process.exit(1);
}
const LIMIT_MS = 180000;                    // вся проверка; дольше — что-то зависло
const DOCK_SECONDS = LIMIT_MS / 1000 + 30;  // док сам выйдет через столько секунд, даже если эту проверку убили без уборки
const START_MS = 30000;                     // первое подключение дока: WPF, значки и список приложений на медленной машине
const exe = path.resolve(EXE);
const { start: startHub } = require(path.resolve(KIT, 'hub', 'hub.js'));
const { connect } = require(path.resolve(KIT, 'hub', 'client.js'));
const VERSION = fs.readFileSync(path.join(__dirname, '..', 'version.txt'), 'utf8').replace(/^﻿/, '').trim();

// Тексты из src: отказ без окна (ShellRestart.Check, DockWindow.RestartExplorer) и «Док» в 0.9 (Store.DockLater)
const HEADLESS_NO = 'Проводник перезапускает только настоящий док';
const DOCK_LATER = 'Док вернётся в одной из следующих версий';
const NO_SUCH_SETTING = 'такой настройки нет';
const DOCK_COMMANDS = ['settings.set', 'settings.run', 'test.act', 'test.state', 'test.shell', 'test.quit', 'tray.run', 'quit'];
const ISLAND_WIDGETS = ['music', 'calendar', 'weather'];
const TOPICS = ['dock.settings', 'dock.tray', 'dock.keys', 'dock.apps', 'dock.widgets'];

let failed = 0, passed = 0;
let hub = null, hubPort = PORT;
const clients = [];
const docks = [];
let dock = null;   // док, который проверяется сейчас: { proc, dir, exited, code }
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'dock-hubtest-'));
const firstDir = path.join(root, 'first'), upDir = path.join(root, 'upgrade');

const sleep = ms => new Promise(r => setTimeout(r, ms));
const check = (ok, what, detail) => {
  if (ok) passed++; else failed++;
  console.log((ok ? 'ok    ' : 'FAIL  ') + what + (!ok && detail !== undefined ? ' — ' + (typeof detail === 'string' ? detail : JSON.stringify(detail)) : ''));
  return !!ok;
};
const note = text => console.log('      ' + text);
const until = async (fn, ms) => {
  const end = Date.now() + ms;
  for (;;) {
    let v = false;
    try { v = fn(); } catch (e) { v = false; }
    if (v) return true;
    if (Date.now() >= end) return false;
    await sleep(50);
  }
};
// Сравнение без учёта порядка ключей в объектах (порядок в массивах важен)
const canon = x => Array.isArray(x) ? x.map(canon)
  : x && typeof x === 'object' ? Object.keys(x).sort().reduce((o, k) => { o[k] = canon(x[k]); return o; }, {}) : x;
const same = (a, b) => JSON.stringify(canon(a)) === JSON.stringify(canon(b));

// ───────── Только чтение: реестр и процессы Проводника ─────────
const regValue = (key, name) => {
  try {
    const out = execFileSync('reg', ['query', key, '/v', name], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true });
    const m = new RegExp('^\\s*' + name + '\\s+(REG_\\w+)\\s+(.*?)\\s*$', 'm').exec(out);
    return m ? m[1] + ' ' + m[2] : 'unreadable';
  } catch (e) { return 'absent'; }
};
const taskbarValue = () => regValue('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer', 'TabletPostureTaskbar');
// Запуск вместе с Windows (Autostart.RunKey, Autostart.Name). В вывод — только есть или нет: там путь к программе.
const runValue = () => regValue('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run', 'Dock');
const presence = v => v === 'absent' ? 'absent' : 'present';
const explorerPids = () => {
  try {
    const out = execFileSync('tasklist', ['/FI', 'IMAGENAME eq explorer.exe', '/FO', 'CSV', '/NH'],
      { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true });
    return out.split(/\r?\n/).filter(l => l.startsWith('"')).map(l => Number(l.split('","')[1])).filter(n => n > 0).sort((a, b) => a - b);
  } catch (e) { return null; }
};

// ───────── Хаб, выдуманные приложения и док ─────────
// Все dock.*, hub.apps, hub.theme и kapsula.* записывает один наблюдатель: так видно, сколько раз пришло каждое
// состояние и что хаб уже разослал (подписчикам он шлёт разом — раз видит наблюдатель, ушло и доку)
const states = {}, counts = {};
const record = (topic, data) => { states[topic] = data; counts[topic] = (counts[topic] || 0) + 1; };
const forget = () => { for (const k of Object.keys(states)) { delete states[k]; delete counts[k]; } };
const client = o => { const c = connect(Object.assign({ version: 'test', port: hubPort }, o)); clients.push(c); return c; };
const newWatcher = () => client({ app: 'watcher', name: 'watcher', topics: ['dock.*', 'hub.apps', 'hub.theme', 'kapsula.*'], onState: record });
let watcher = null;

async function openHub(port, tries) {
  for (let i = 0; ; i++) {
    try { return await startHub({ port }); }
    catch (e) { if (i >= tries) throw e; await sleep(300); }
  }
}

// Только так: без окна, с проверочными командами, настройки — во временной папке, хаб — наш
const startDock = dir => {
  const d = { dir, exited: false, code: null, proc: null };
  d.proc = spawn(exe, ['--headless', '--testhook', '--seconds', String(DOCK_SECONDS), '--state', dir],
    { env: Object.assign({}, process.env, { DOCK_HUB_PORT: String(hubPort) }), stdio: 'ignore', windowsHide: true });
  d.proc.on('exit', code => { d.exited = true; d.code = code; });
  d.proc.on('error', e => { d.exited = true; check(false, 'Dock.exe starts', String(e && e.message || e)); });
  docks.push(d);
  return d;
};
const published = () => TOPICS.every(t => states[t]) && appsNow().some(a => a.app === 'dock');

const cmd = (name, args, ms) => watcher.command('dock', name, args || {}, ms || 8000);
const set = (key, value) => cmd('settings.set', { key, value });
const stateNow = async () => { const r = await cmd('test.state'); return r.ok ? r.data || {} : null; };
const waitState = async (fn, ms) => {
  const end = Date.now() + ms;
  let s = null;
  for (;;) {
    s = await stateNow();
    let ok = false;
    try { ok = !!s && fn(s); } catch (e) { ok = false; }
    if (ok || Date.now() >= end) return s || {};
    await sleep(100);
  }
};
const alive = async what => {
  const s = await stateNow();
  return check(!!s && !dock.exited, what + ': the dock still answers test.state', s ? 'dock exited with ' + dock.code : 'no answer to test.state');
};
const readJson = dir => {
  try { return JSON.parse(fs.readFileSync(path.join(dir, 'state.json'), 'utf8').replace(/^﻿/, '')); }
  catch (e) { return {}; }
};
const saved = dir => readJson(dir || firstDir).settings || {};
const readText = f => { try { return fs.readFileSync(f, 'utf8'); } catch (e) { return null; } };
// Без окна dock.log пишется только для ошибок, которые док проглотил (Program.cs, DispatcherUnhandledException):
// журнал перезапуска, сторожа панели задач и полосы без окна молчат
const noLog = (dir, what) => {
  const text = readText(path.join(dir, 'dock.log'));
  return check(text === null, what + ': no error was swallowed (no dock.log in the --state folder)', text === null ? '' : text.slice(0, 2000));
};
const settingsNow = () => states['dock.settings'] || { groups: [] };
const item = key => { for (const g of settingsNow().groups || []) for (const i of g.items || []) if (i.key === key) return i; return {}; };
const keysIn = () => [].concat(...(settingsNow().groups || []).map(g => (g.items || []).map(i => i.key)));
const shown = () => (states['dock.widgets'] && states['dock.widgets'].shown) || [];
const appsNow = () => states['hub.apps'] || [];

// Ожидаемое описание настроек (Store.Describe) без подсказок: группы, ключи, типы, названия, значения по умолчанию
const expectSettings = (view, values) => {
  const v = Object.assign({ autostart: false, taskbar: 'default', topBarAutoHide: false, bin: true }, values);
  const bar = [{ key: 'view', type: 'choice', label: 'Вид', value: view, options: [{ value: 'none', label: 'Только панель Windows' }, { value: 'topbar', label: 'Верхняя полоса' }] }];
  if (view === 'topbar') bar.push(
    { key: 'topBarAutoHide', type: 'switch', label: 'Скрывать полосу автоматически', value: v.topBarAutoHide },
    { key: 'bin', type: 'switch', label: 'Корзина на полосе', value: v.bin });
  return {
    groups: [
      { title: '', items: [{ key: 'autostart', type: 'switch', label: 'Запускать вместе с Windows', value: v.autostart, section: 'startup' }] },
      { title: 'Панель задач Windows', items: [
        { key: 'taskbar', type: 'choice', label: 'Панель задач', value: v.taskbar, options: [{ value: 'compact', label: 'Компактная' }, { value: 'default', label: 'Обычная' }] },
        { key: 'restartExplorer', type: 'action', label: 'Перезапустить Проводник', button: 'Перезапустить' }] },
      { title: 'Верхняя полоса', items: bar },
    ],
  };
};
const withoutHints = s => ({
  groups: ((s && s.groups) || []).map(g => ({ title: g.title, items: (g.items || []).map(i => { const c = Object.assign({}, i); delete c.hint; return c; }) })),
});
const settingsAre = (view, values) => same(withoutHints(settingsNow()), expectSettings(view, values)) && same(Object.keys(settingsNow()), ['groups']);
// Тексты для человека: названия групп, пунктов, вариантов, кнопок и подсказки — не пустые, без трёх точек и прямых
// кавычек (в семье — «» и …). Подсказка есть у каждого пункта.
const plain = t => typeof t === 'string' && t.trim().length > 0 && !t.includes('...') && !/["']/.test(t);
const textsBad = () => {
  const bad = [];
  for (const g of settingsNow().groups || []) {
    if (g.title !== '' && !plain(g.title)) bad.push(g.title);
    for (const i of g.items || []) {
      for (const t of [i.label, i.hint].concat(i.button !== undefined ? [i.button] : [], (i.options || []).map(o => o.label)))
        if (!plain(t)) bad.push(i.key + ': ' + JSON.stringify(t));
    }
  }
  return bad;
};
const EXPECT_TRAY = { items: [{ key: 'settings', label: 'Настройки' }, { key: 'restartExplorer', label: 'Перезапустить Проводник' }] };
const EXPECT_KEYS = { keys: [{ id: 'topbar.keyboard', label: 'Верхняя полоса с клавиатуры', keys: 'Ctrl+Alt+F2', on: false }] };

// ───────── Проверка ─────────
async function main() {
  if (!check(fs.existsSync(exe), 'Dock.exe exists: ' + exe)) return;
  const regBefore = taskbarValue(), runBefore = runValue(), pidsBefore = explorerPids();
  note('before: TabletPostureTaskbar = ' + regBefore + ', Run\\Dock ' + presence(runBefore) + ', explorer.exe = ' + JSON.stringify(pidsBefore));

  try { hub = await openHub(PORT, 3); }
  catch (e) {
    check(false, 'the reference hub from kit.txt starts on 127.0.0.1:' + PORT,
      e && e.code === 'EADDRINUSE' ? 'the port is taken: is another hub test running? HUBTEST_PORT=0 picks any free port' : String(e && e.stack || e));
    return;
  }
  hubPort = hub.port;
  check(PORT === 0 || hubPort === PORT, 'the reference hub from kit.txt listens on 127.0.0.1:' + hubPort);
  watcher = newWatcher();
  check(await until(() => watcher.online, 5000), 'the watcher is connected to the hub');

  fs.mkdirSync(firstDir);
  dock = startDock(firstDir);

  // ── 1. Что док публикует ──
  await until(() => dock.exited || published(), START_MS);
  check(TOPICS.every(t => states[t]), 'the dock connects and publishes ' + TOPICS.join(', '), 'missing: ' + TOPICS.filter(t => !states[t]).join(', ') + (dock.exited ? '; dock exited with ' + dock.code : ''));
  if (!states['dock.settings']) return;   // док не подключился — проверять дальше нечего
  const me = appsNow().find(a => a.app === 'dock') || {};
  check(me.name === 'Dock' && me.version === VERSION, 'hub.apps: the dock is «Dock» ' + VERSION + ' (version.txt)', me);
  check(same([...(me.commands || [])].sort(), [...DOCK_COMMANDS].sort()), 'hub.apps: the dock accepts exactly ' + DOCK_COMMANDS.join(', '), me.commands);

  check(settingsAre('none'), 'dock.settings: groups «», «Панель задач Windows», «Верхняя полоса» with autostart, taskbar, restartExplorer, view — exact keys, types, labels and defaults', withoutHints(settingsNow()));
  let bad = textsBad();
  check(bad.length === 0, 'every title, label, option, button and hint is plain text: not empty, no three dots, no straight quotes; every item has a hint', bad);
  check(item('autostart').section === 'startup' && keysIn().filter(k => item(k).section).length === 1, 'only autostart has a section: startup («Общие» → «Запуск и обновления» in core.txt)');
  check(item('restartExplorer').type === 'action', 'the restartExplorer action is in dock.settings');
  check(!keysIn().includes('topBarAutoHide') && !keysIn().includes('bin'), 'without the top bar: no topBarAutoHide and no bin', keysIn());
  check(!keysIn().some(k => ['autoHide', 'magnify', 'showRunning', 'size', 'badges', 'bar', 'winKey', 'topBar'].includes(k) || /^widget/.test(k)), 'no dock (0.9) or 0.7 settings are offered', keysIn());

  // Без окна реестр не читается и не пишется (Program.Main: Autostart.Live и TaskbarMode.Live выключены): оба значения
  // живут в памяти и начинаются с «выкл.» и «Обычная», что бы ни было в реестре. Иначе док читает реестр — тогда шаги,
  // которые бы его записали (autostart, taskbar), пропускаются: настоящие Run\Dock и TabletPostureTaskbar не тронуты.
  let live = item('autostart').value !== false || item('taskbar').value !== 'default';
  check(!live, 'headless: autostart starts off and taskbar starts default — kept in memory, not read from the registry',
    { autostart: item('autostart').value, taskbar: item('taskbar').value, runDock: presence(runBefore), tabletPosture: regBefore });

  check(same(states['dock.tray'], EXPECT_TRAY), 'dock.tray: «Настройки» and «Перезапустить Проводник»', states['dock.tray']);
  check(same(states['dock.keys'], EXPECT_KEYS), 'dock.keys: Ctrl+Alt+F2 «Верхняя полоса с клавиатуры», off without a bar on screen', states['dock.keys']);
  const apps = states['dock.apps'];
  check(Array.isArray(apps) && apps.every(a => typeof a.name === 'string' && typeof a.path === 'string' && typeof a.running === 'boolean'), 'dock.apps: a list of { name, path, running }', apps);
  note('dock.apps: ' + (Array.isArray(apps) ? apps.length : '?') + ' items (depends on this PC), dock.widgets.shown = ' + JSON.stringify(shown()));
  const w = states['dock.widgets'] || {};
  check(Array.isArray(w.shown) && Array.isArray(w.badges) && !ISLAND_WIDGETS.some(x => w.shown.includes(x)), 'dock.widgets: { shown, badges }; no music, calendar or weather (nothing from kapsula.txt yet)', w);

  const first = saved();
  check(first.view === 'none' && first.view08 === true && first.islandWidgets === true && first.topBarAutoHide === false && first.bin === true,
    'first run: state.json in the --state folder has view none, the 0.8 mark and the island mark', first);
  check(first.widgetMusic === false && first.widgetCalendar === false && first.widgetWeather === false,
    'first run: music, calendar and weather are off by default (the kapsula.txt island shows them)', first);
  check(!('autostart' in first) && !('taskbar' in first), 'autostart and taskbar are not kept in state.json: Windows keeps them', first);

  let s = await stateNow();
  check(!!s, 'test.state answers (--testhook)');
  s = s || {};
  check(s.view === 'none' && s.taskbar === 'default' && s.restarting === false && s.shellHook === false, 'test.state: view none, taskbar default (in memory), no restart running, no shell hook without a window', s);
  check(same(s.topBar, { on: false, setting: false, registered: false }) && s.appBar && s.appBar.registered === false, 'test.state: no top bar and no place taken at Windows', { topBar: s.topBar, appBar: s.appBar });

  // ── 2. Вид: верхняя полоса и обратно; «Док» — в 0.9 ──
  let n = counts['dock.settings'];
  let r = await set('view', 'topbar');
  check(r.ok === true && await until(() => counts['dock.settings'] > n && item('view').value === 'topbar', 3000), 'settings.set view=topbar is accepted and dock.settings comes again', r);
  check(settingsAre('topbar'), 'with the top bar: «Скрывать полосу автоматически» (topBarAutoHide, off) and «Корзина на полосе» (bin, on) appear', withoutHints(settingsNow()));
  bad = textsBad();
  check(bad.length === 0, 'with the top bar: every title, label, option, button and hint is still plain text', bad);
  check(saved().view === 'topbar' && saved().view08 === true, 'view topbar is saved to state.json with the 0.8 mark', saved());
  s = await stateNow() || {};
  check(s.view === 'topbar' && same(s.topBar, { on: false, setting: true, registered: false }), 'headless: the setting is topbar, but no bar is shown and nothing is registered at the top', s.topBar);
  await sleep(500);
  check(same(states['dock.keys'], EXPECT_KEYS), 'headless: dock.keys keeps Ctrl+Alt+F2 off (always so without a bar window)', states['dock.keys']);

  r = await set('topBarAutoHide', true);
  check(r.ok === true && await until(() => item('topBarAutoHide').value === true, 3000) && saved().topBarAutoHide === true, 'settings.set topBarAutoHide=true: republished and saved', r);
  r = await set('topBarAutoHide', false);
  check(r.ok === true && await until(() => item('topBarAutoHide').value === false, 3000) && saved().topBarAutoHide === false, '…and off again');
  r = await set('bin', false);
  s = await stateNow() || {};
  check(r.ok === true && await until(() => item('bin').value === false, 3000) && saved().bin === false && s.bin && s.bin.setting === false, 'settings.set bin=false: republished, saved, test.state.bin.setting false', s.bin);
  r = await set('bin', true);
  check(r.ok === true && await until(() => item('bin').value === true, 3000) && saved().bin === true, '…and on again');

  n = counts['dock.settings'];
  r = await set('view', 'dock');
  check(r.ok === false && r.error === DOCK_LATER, 'settings.set view=dock is refused: «' + DOCK_LATER + '»', r);
  s = await stateNow() || {};
  check(await until(() => counts['dock.settings'] > n, 3000) && item('view').value === 'topbar' && s.view === 'topbar' && saved().view === 'topbar', 'after the refusal the view stays topbar (dock.settings comes again anyway)', { view: s.view, saved: saved().view });
  r = await set('view', 'panel');
  check(r.ok === false && r.error === 'нужно одно из: none, topbar', 'settings.set view=panel (0.7) is refused', r);

  r = await set('view', 'none');
  check(r.ok === true && await until(() => item('view').value === 'none', 3000) && settingsAre('none'), 'settings.set view=none: back to three items, no topBarAutoHide and bin', withoutHints(settingsNow()));
  s = await stateNow() || {};
  check(saved().view === 'none' && s.view === 'none' && same(s.topBar, { on: false, setting: false, registered: false }), 'view none is saved and test.state agrees', { saved: saved().view, topBar: s.topBar });

  // ── 3. Остальные ключи; запуск вместе с Windows — только в памяти ──
  if (live) check(false, 'autostart steps skipped: the headless dock seems to read the registry (see above)');
  else {
    r = await set('autostart', true);
    const runOn = runValue();
    check(r.ok === true && await until(() => item('autostart').value === true, 3000), 'settings.set autostart=true is accepted and republished', r);
    if (!check(runOn === runBefore, 'headless: autostart=true stays in memory — HKCU\\…\\Run\\Dock is as before (' + presence(runBefore) + ')', presence(runOn))) live = true;
    r = await set('autostart', false);
    check(r.ok === true && await until(() => item('autostart').value === false, 3000) && !('autostart' in saved()) && runValue() === runBefore,
      '…off again; autostart never lands in state.json, Run\\Dock is still as before');
  }
  for (const k of ['bar', 'winKey', 'topBar', 'replaceTaskbar', 'restoreWindows', 'widgetNope']) {
    r = await set(k, true);
    check(r.ok === false && r.error === NO_SUCH_SETTING, 'settings.set ' + k + ' is refused: «' + NO_SUCH_SETTING + '»', r);
  }
  r = await set('autoHide', true);
  s = await stateNow() || {};
  check(r.ok === true && s.autoHide === true && saved().autoHide === true && !keysIn().includes('autoHide'), 'a dock (0.9) key (autoHide) is accepted and kept, but not offered in dock.settings', r);
  await set('autoHide', false);
  r = await set('showRunning', false);   // меньше значков в dock.widgets ниже: виджетам хватит места на любом экране
  check(r.ok === true && saved().showRunning === false, 'settings.set showRunning=false is accepted and kept for 0.9', r);

  // ── 4. Панель задач Windows: без окна — ни реестра, ни Проводника ──
  if (live) check(false, 'taskbar steps skipped: the headless dock seems to read the registry (see above)');
  else {
    n = counts['dock.settings'];
    r = await set('taskbar', 'compact');
    check(r.ok === false && r.error === HEADLESS_NO, 'settings.set taskbar=compact in --headless is refused: «' + HEADLESS_NO + '»', r);
    s = await stateNow() || {};
    check(await until(() => counts['dock.settings'] > n, 3000) && item('taskbar').value === 'default' && s.taskbar === 'default' && s.restarting === false,
      'the value stays default (not even in memory), no restart is running', { setting: item('taskbar').value, state: s.taskbar, restarting: s.restarting });
    r = await set('taskbar', 'default');
    const asked = readText(path.join(firstDir, 'compact-asked.txt'));
    check(r.ok === true && item('taskbar').value === 'default', 'settings.set taskbar=default: already so, nothing to do', r);
    check(asked !== null && /^no \S+ setting\s*$/.test(asked), 'the choice is remembered as the answer to the compact question: compact-asked.txt in the --state folder says «no … setting»', asked);
  }
  r = await set('taskbar', 'auto');
  check(r.ok === false && r.error === 'нужно одно из: compact, default', 'settings.set taskbar=auto is refused', r);
  check(!('taskbar' in saved()), 'taskbar is not kept in state.json');

  // ── 5. «Перезапустить Проводник» со страницы дока ──
  r = await cmd('settings.run', { key: 'restartExplorer' });
  check(r.ok === false && r.error === HEADLESS_NO, 'settings.run restartExplorer in --headless is refused: «' + HEADLESS_NO + '»', r);
  r = await cmd('settings.run', { key: 'nope' });
  check(r.ok === false && r.error === 'такой кнопки нет', 'settings.run with an unknown key is refused', r);

  // ── 6. Выдуманный core.txt: трей и семья ──
  const shows = [];
  let core = client({ app: 'core', name: 'core.txt', commands: { show: a => { shows.push(a); return null; }, 'focus.set': () => null } });
  check(await until(() => core.online && appsNow().some(a => a.app === 'core'), 5000), 'fake core.txt is connected');
  r = await core.command('dock', 'tray.run', { key: 'settings' });
  check(r.ok === true && await until(() => shows.length === 1, 3000) && same(shows[0], { page: 'app:dock' }), 'tray.run settings: the dock asks core.txt show { page: "app:dock" }', { r, shows });
  r = await core.command('dock', 'tray.run', { key: 'restartExplorer' });
  check(r.ok === false && r.error === HEADLESS_NO, 'tray.run restartExplorer in --headless is refused: «' + HEADLESS_NO + '»', r);
  for (const k of ['autoHide', 'show', 'nope']) {
    r = await core.command('dock', 'tray.run', { key: k });
    check(r.ok === false && r.error === 'такого пункта нет', 'tray.run ' + k + ' (no such item) is refused', r);
  }
  s = await stateNow() || {};
  check(s.restarting === false && shows.length === 1, 'nothing restarts and core.txt was asked only once');

  core.state('core.family', { tray: true, focus: true, focusUntil: 0, game: false, gameApp: '' });
  s = await waitState(x => x.coreOnline === true && x.quiet === true, 3000);
  check(s.coreOnline === true && s.quiet === true && s.coreGame === false, 'core.family «Не беспокоить»: the dock knows core.txt and is quiet', s);
  core.state('core.family', { tray: true, focus: false, focusUntil: 0, game: true, gameApp: 'game' });
  s = await waitState(x => x.coreGame === true && x.fullscreen === x.screen, 4000);
  check(s.coreGame === true && s.quiet === false && s.fullscreen === s.screen, 'core.family game: steps aside only if the window ahead is on the main monitor (screen ' + s.screen + ')', s);
  if (s.screen === false) note('the window ahead is on another monitor: the «steps aside» part was not exercised in this run');
  core.state('core.family', { tray: true, focus: false, focusUntil: 0, game: false, gameApp: '' });
  s = await waitState(x => x.coreGame === false && x.fullscreen === false, 4000);
  check(s.coreGame === false && s.fullscreen === false, 'core.family without a game: back', s);
  await alive('core.family');

  // ── 7. Общая тема, остров, разделы меню, погода, календарь, корзина ──
  // metla.txt — первой: её metla.bin служит меткой. Хаб шлёт доку всё по одному соединению, а док ставит состояния из
  // хаба в одну очередь окна: когда новая метка видна в test.state, всё, что хаб отправил доку раньше неё, обработано.
  const metlaGot = [];
  const metla = client({ app: 'metla', name: 'metla.txt', commands: { 'bin.open': a => { metlaGot.push('bin.open'); return null; }, show: a => { metlaGot.push('show:' + (a && a.page)); return null; } } });
  check(await until(() => metla.online && appsNow().some(a => a.app === 'metla'), 5000), 'fake metla.txt is connected');
  let mark = 1000;
  const settled = async (what, relayed) => {
    const m = ++mark;
    metla.state('metla.bin', { count: m, bytes: 0 });
    const x = await waitState(y => y.bin && y.bin.count === m, 5000);
    return check(relayed && !dock.exited && !!x.bin && x.bin.count === m, what + ': the dock handled it and still answers test.state', { relayed, bin: x.bin, exited: dock.exited });
  };
  // Состояние приложения: сначала его видит наблюдатель (значит, хаб уже отправил его и доку), потом — метка
  const publish = async (c, topic, data, what) => { c.state(topic, data); return settled(what, await until(() => same(states[topic], data), 3000)); };

  r = await watcher.command('hub', 'theme.set', { reducedMotion: true });
  await settled('hub.theme with reducedMotion on (from the hub)', r.ok === true && await until(() => states['hub.theme'] && states['hub.theme'].reducedMotion === true, 3000));
  r = await watcher.command('hub', 'theme.set', { reducedMotion: false });
  await settled('hub.theme with reducedMotion off again', r.ok === true && await until(() => states['hub.theme'] && states['hub.theme'].reducedMotion === false, 3000));

  const kapsula = client({ app: 'kapsula', name: 'kapsula.txt', commands: { 'media.prev': () => null, 'media.toggle': () => null, 'media.next': () => null } });
  check(await until(() => kapsula.online, 5000), 'fake kapsula.txt is connected');
  await publish(kapsula, 'kapsula.island', { width: 236, expanded: false, inBar: true, hwnd: 74565 }, 'kapsula.island in the bar (width, inBar, hwnd)');
  await publish(kapsula, 'kapsula.island', { width: 360, expanded: true, inBar: true, hwnd: 74565 }, 'kapsula.island expanded');
  await publish(kapsula, 'kapsula.island', { width: 236, expanded: false, inBar: false }, 'kapsula.island out of the bar, no hwnd');
  await publish(kapsula, 'kapsula.menu', { processes: ['Kapsula.exe'], items: [{ key: 'library', label: 'Библиотека' }, { key: '-' }, { key: 'quit', label: 'Выйти', danger: true }] }, 'kapsula.menu (a <app>.menu section)');

  // Остальные виджеты дока (0.9) — выключить: погоде и календарю хватит места и на узком экране (Rebuild убирает
  // не поместившиеся виджеты слева)
  const offs = [];
  for (const k of ['widgetClock', 'widgetVolume', 'widgetBattery']) offs.push((await set(k, false)).ok === true);
  check(offs.every(x => x), 'dock (0.9) widget keys widgetClock, widgetVolume, widgetBattery are accepted (off: room for weather and calendar)');
  await publish(kapsula, 'kapsula.weather', { temp: 8, text: 'Переменная облачность', icon: 'cloudy', city: 'Москва' }, 'kapsula.weather');
  check(!shown().includes('weather'), 'weather from kapsula.txt with widgetWeather off (the default): not in dock.widgets', shown());
  r = await set('widgetWeather', true);
  const r2 = await set('widgetCalendar', true);
  check(r.ok === true && r2.ok === true, 'dock (0.9) widget keys are accepted: widgetWeather, widgetCalendar');
  check(await until(() => shown().includes('weather'), 4000), 'widgetWeather on: the weather from kapsula.txt is in dock.widgets', shown());
  await publish(kapsula, 'kapsula.calendar', { events: [{ title: 'Весь день', start: '00:00', end: '23:59', allDay: true }] }, 'kapsula.calendar');
  check(await until(() => shown().includes('calendar'), 4000), 'kapsula.calendar is read: with widgetCalendar on it is in dock.widgets', shown());

  metla.state('metla.bin', { count: 3, bytes: 1048576 });
  s = await waitState(x => x.bin && x.bin.count === 3 && x.bin.bytes === 1048576 && x.bin.online === true, 4000);
  check(s.bin && s.bin.count === 3 && s.bin.bytes === 1048576 && s.bin.online === true, 'metla.bin is read: 3 items, 1 MB, metla.txt online', s.bin);
  r = await cmd('test.act', { widget: 'bin', action: 'open' });
  check(r.ok === true && r.data && r.data.sent === 'bin.open' && await until(() => metlaGot.includes('bin.open'), 3000), 'the bin item «open» goes to metla.txt as bin.open, not to Explorer', { r, metlaGot });
  r = await cmd('test.act', { widget: 'bin', action: 'clean' });
  check(r.ok === true && r.data && r.data.sent === 'show:bin' && await until(() => metlaGot.includes('show:bin'), 3000), 'the bin item «clean» asks metla.txt show { page: "bin" }', { r, metlaGot });

  r = await cmd('test.act', { widget: 'music', action: 'next' });
  check(r.ok === false, 'test.act music is refused without music', r);
  r = await cmd('test.shell', { event: 'nope' });
  check(r.ok === false && /^такого сообщения нет/.test(r.error || ''), 'test.shell with an unknown message is refused', r);

  // ── 8. kapsula.txt, metla.txt и core.txt уходят: хаб обнуляет их состояния, док живёт ──
  kapsula.close();
  check(await until(() => !shown().includes('weather') && !shown().includes('calendar'), 5000), 'kapsula.txt disconnects: the hub nulls its states, weather and calendar leave dock.widgets', shown());
  await alive('kapsula.txt left');
  metla.close();
  s = await waitState(x => x.bin && x.bin.count === null && x.bin.online === false, 4000);
  check(s.bin && s.bin.count === null && s.bin.online === false, 'metla.txt disconnects: no bin data, metla.txt offline', s.bin);
  core.close();
  s = await waitState(x => x.coreOnline === false, 4000);
  check(s.coreOnline === false && s.coreGame === false && s.quiet === false, 'core.txt disconnects: the dock decides by itself again', s);
  await alive('core.txt left');

  // ── 9. Хаб пропал целиком (HubGone) и вернулся ──
  const kapsula2 = client({ app: 'kapsula', name: 'kapsula.txt' });
  const metla2 = client({ app: 'metla', name: 'metla.txt', commands: { 'bin.open': () => null, show: () => null } });
  core = client({ app: 'core', name: 'core.txt', commands: { show: () => null } });
  await until(() => kapsula2.online && metla2.online && core.online, 5000);
  kapsula2.state('kapsula.weather', { temp: -3, text: 'Снег', icon: 'snow', city: 'Москва' });
  kapsula2.state('kapsula.island', { width: 236, expanded: false, inBar: true, hwnd: 74565 });
  metla2.state('metla.bin', { count: 12, bytes: 2048 });
  core.state('core.family', { tray: true, focus: true, focusUntil: 0, game: false, gameApp: '' });
  s = await waitState(x => x.bin && x.bin.count === 12 && x.coreOnline === true, 4000);
  check(await until(() => shown().includes('weather'), 4000) && s.bin && s.bin.count === 12 && s.coreOnline === true, 'they are back with new data');

  const stopping = hub.stop();
  hub = null;
  for (const c of [watcher, kapsula2, metla2, core]) c.close();   // иначе они сами подключатся к новому хабу
  await stopping;
  await sleep(2500);
  check(!dock.exited, 'the hub is gone: the dock keeps running', 'exit code ' + dock.code);
  forget();
  try { hub = await openHub(hubPort, 20); }
  catch (e) { check(false, 'the hub comes back on 127.0.0.1:' + hubPort, e && e.code === 'EADDRINUSE' ? 'the port was taken meanwhile: another hub test?' : String(e && e.stack || e)); return; }
  watcher = newWatcher();
  check(await until(() => watcher.online && published(), 25000), 'the hub is back: the dock reconnects by itself and publishes its states again',
    'missing: ' + TOPICS.filter(t => !states[t]).join(', '));
  check(settingsAre('none') && same(states['dock.tray'], EXPECT_TRAY) && same(states['dock.keys'], EXPECT_KEYS), 'after reconnecting dock.settings, dock.tray and dock.keys are the same');
  check(!shown().includes('weather'), 'HubGone: the dock forgot the weather from kapsula.txt', shown());
  s = await stateNow() || {};
  check(s.bin && s.bin.count === null && s.coreOnline === false && s.quiet === false, 'HubGone: no bin data and no core.txt', { bin: s.bin, coreOnline: s.coreOnline, quiet: s.quiet });
  await alive('after the hub came back');

  // ── 10. Выход по слову core.txt («Закрыть» в его трее): команда quit ──
  const closer = client({ app: 'core', name: 'core.txt' });
  check(await until(() => closer.online && appsNow().some(a => a.app === 'core'), 5000), 'fake core.txt is connected again');
  r = await closer.command('dock', 'quit', {});
  check(r.ok === true && await until(() => dock.exited, 8000) && dock.code === 0, 'quit from core.txt: the dock exits with code 0', { r, code: dock.code });
  closer.close();
  noLog(firstDir, 'first run');

  // ── 11. Настройки от 0.7.x: вид «нет», отметки 0.8, уборка за 0.7.x без окна не идёт ──
  // Отметка rework-asked.txt — только файл (Legacy.Undo стирает её и пишет compact-asked.txt). taskbar.txt и tray.txt
  // здесь не кладутся: с ними уборка, запущенная по ошибке, говорила бы с Windows.
  fs.mkdirSync(upDir);
  const OLD = { pins: [{ name: 'Notes', path: 'C:\\Apps\\Notes\\notes.exe' }],
    settings: { view: 'topbar', topBar: true, bar: 'dock', winKey: true, replaceTaskbar: true, autoHide: true, size: 40, widgetWeather: true, widgetMusic: true } };
  const REWORK = 'restore 2026-11-30T10:00:00';
  fs.writeFileSync(path.join(upDir, 'state.json'), JSON.stringify(OLD));
  fs.writeFileSync(path.join(upDir, 'rework-asked.txt'), REWORK);
  await until(() => !appsNow().some(a => a.app === 'dock'), 3000);   // прежний док ушёл и из хаба
  forget();
  dock = startDock(upDir);
  await until(() => dock.exited || published(), START_MS);
  check(TOPICS.every(t => states[t]), '0.7.x state.json: the dock connects and publishes ' + TOPICS.join(', '), 'missing: ' + TOPICS.filter(t => !states[t]).join(', ') + (dock.exited ? '; dock exited with ' + dock.code : ''));
  if (!states['dock.settings']) return;
  check(settingsAre('none', { autostart: false }), '0.7.x view topbar without the 0.8 mark is read as none: dock.settings shows view none', withoutHints(settingsNow()));
  const up = readJson(upDir), upSet = up.settings || {};
  check(upSet.view === 'none' && upSet.view08 === true && upSet.islandWidgets === true && upSet.autoHide === true && upSet.size === 40,
    '0.7.x state.json is rewritten at once: view none, the 0.8 and island marks, autoHide and size kept', upSet);
  check(upSet.widgetWeather === false && upSet.widgetMusic === false && upSet.widgetCalendar === false, '0.7.x: music, calendar and weather are switched off once (the island shows them)', upSet);
  check(!['topBar', 'bar', 'winKey', 'replaceTaskbar'].some(k => k in upSet), '0.7.x keys topBar, bar, winKey and replaceTaskbar are dropped', upSet);
  check(same(up.pins, OLD.pins) && (states['dock.apps'] || []).some(a => a.path === OLD.pins[0].path && a.running === false), 'the pins are kept and in dock.apps', { pins: up.pins });
  s = await stateNow() || {};
  check(s.view === 'none' && s.autoHide === true && same(s.topBar, { on: false, setting: false, registered: false }), 'test.state: view none, no top bar', { view: s.view, topBar: s.topBar });
  check(readText(path.join(upDir, 'rework-asked.txt')) === REWORK && readText(path.join(upDir, 'compact-asked.txt')) === null,
    'headless: no cleanup after 0.7.x (Legacy) — rework-asked.txt is still there, no compact-asked.txt');
  r = await cmd('test.quit');
  check(await until(() => dock.exited, 8000) && dock.code === 0, 'the dock exits on test.quit with code 0', 'exit code ' + dock.code);
  noLog(upDir, '0.7.x run');

  // ── 12. Ничего не тронуто ──
  const regAfter = taskbarValue(), runAfter = runValue(), pidsAfter = explorerPids();
  note('after: TabletPostureTaskbar = ' + regAfter + ', Run\\Dock ' + presence(runAfter) + ', explorer.exe = ' + JSON.stringify(pidsAfter));
  check(regAfter === regBefore, 'TabletPostureTaskbar in the registry is the same before and after: ' + regBefore, regAfter);
  check(runAfter === runBefore, 'HKCU\\…\\Run\\Dock is the same before and after (' + presence(runBefore) + ')', presence(runAfter));
  check(pidsBefore !== null && pidsAfter !== null && pidsBefore.every(p => pidsAfter.includes(p)), 'every explorer.exe that ran before still runs: nothing was restarted', { before: pidsBefore, after: pidsAfter });
}

// ───────── Уборка: всегда — и после ошибки, и по таймеру ─────────
let finishing = false;
async function finish() {
  if (finishing) return;
  finishing = true;
  clearTimeout(watchdog);
  for (const c of clients) { try { c.close(); } catch (e) { } }
  for (const d of docks) {
    if (d.exited) continue;
    try { d.proc.kill(); } catch (e) { }
    await until(() => d.exited, 5000);
  }
  if (hub) { try { await Promise.race([hub.stop(), sleep(3000)]); } catch (e) { } hub = null; }
  try { fs.rmSync(root, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 }); } catch (e) { }
  check(!fs.existsSync(root), 'the temp --state folder is deleted', root);
  console.log(failed ? failed + ' of ' + (failed + passed) + ' checks failed' : 'hub test passed: ' + passed + ' checks');
  process.exit(failed ? 1 : 0);
}
const watchdog = setTimeout(() => { check(false, 'the whole test finishes within ' + LIMIT_MS / 1000 + ' s'); finish(); }, LIMIT_MS);
process.on('exit', () => { for (const d of docks) if (!d.exited) { try { d.proc.kill(); } catch (e) { } } });
process.on('SIGINT', () => { check(false, 'interrupted'); finish(); });
process.on('uncaughtException', e => { check(false, 'no exceptions', String(e && e.stack || e)); finish(); });
process.on('unhandledRejection', e => { check(false, 'no exceptions', String(e && e.stack || e)); finish(); });

main().catch(e => check(false, 'no exceptions', String(e && e.stack || e))).finally(finish);
