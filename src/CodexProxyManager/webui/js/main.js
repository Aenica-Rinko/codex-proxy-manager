import { el, add, button, icon, brandMark, popup, emptyConfig, confirmAction } from './ui.js';
import { startPalette } from '../components/command-palette.js';
import { overview } from '../views/overview.js';
import { nodes } from '../views/nodes.js';
import { apps } from '../views/apps.js';
import { profiles } from '../views/profiles.js';
import { privacy } from '../views/privacy.js';
import { settings } from '../views/settings.js';

const web = window.chrome?.webview;
const waiters = new Map();
let sequence = 0;
let generation = 0;
const ctx = {
  state: { busy: true, status: '正在连接界面' }, readiness: {}, traffic: {}, nodes: [], history: [],
  config: emptyConfig(), page: 0, rpc, notify, redraw, navigate, reloadConfig, savePreferences, changeProxyMode, launchApp,
};
const pages = [
  ['连接概览', 'M3 11l9-8 9 8M5 10v10h14V10M10 20v-6h4v6', overview],
  ['节点与策略', 'M5 4h14l-3 5H8zM8 13h8l-2 4h-4zM12 17v3', nodes],
  ['管理应用', 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z', apps],
  ['代理档案', 'M3 7h7l2 2h9v10H3zM3 7V5h7l2 2h8', profiles],
  ['隐私与诊断', 'M12 3l8 3v6c0 5-5 8-8 9-3-1-8-4-8-9V6zM9 12l2 2 4-4', privacy],
  ['外观与帮助', 'M4 4h16v12H4zM8 20h8m-4-4v4M7 13l3-5 3 3 3-4', settings],
];
const nav = document.querySelector('#navigation');
const view = document.querySelector('#view');
const rail = document.querySelector('#rail-state');
const toolbarMode = document.querySelector('#toolbar-mode');
const toolbarProfile = document.querySelector('#toolbar-profile');
const toolbarEntry = document.querySelector('#toolbar-entry');
const toolbarEndpoint = document.querySelector('#toolbar-endpoint');
let mounted;
let first = true;
let transition;
let palette;
let toastTimer;

function updateToolbar(state) {
  toolbarMode.textContent = state.proxyMode === 'system-proxy' ? '系统代理' :
    '应用隔离（已启用 ' + (state.enabledAppCount || 0) + ' 个应用）';
  toolbarProfile.textContent = state.privacy ? '档案已隐藏' : state.profile || '未选择';
  const endpoint = state.privacy ? '' : state.endpoint || '';
  toolbarEndpoint.textContent = endpoint;
  toolbarEntry.hidden = !endpoint;
}

function rpc(method, params = {}) {
  if (!web) return Promise.reject(new Error('请从 Windows 管理器打开此界面。'));
  return new Promise((resolve, reject) => {
    const id = ++sequence;
    const timer = setTimeout(() => { waiters.delete(id); reject(new Error('等待宿主响应超时。')); }, 240000);
    waiters.set(id, { resolve, reject, timer });
    try { web.postMessage({ id, method, params }); }
    catch (error) { clearTimeout(timer); waiters.delete(id); reject(error); }
  });
}
function applyAppearance() {
  if (!ctx.state.preferences) return;
  const light = window.appearance.apply(ctx.state.preferences);
  rpc('settings.color', { light }).catch(() => {});
}
window.addEventListener('appearance:system', ({ detail: light }) => rpc('settings.color', { light }).catch(() => {}));
function notify(message) {
  if (document.querySelector('dialog[open]')) return;
  const toast = document.querySelector('#toast');
  toast.textContent = typeof message === 'string' ? message : '操作已完成。';
  popup(toast, true);
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => popup(toast, false), 3700);
}
function clearPrivateSurfaces() {
  generation++;
  transition?.skipTransition?.();
  ctx.config = emptyConfig();
  ctx.nodes = [];
  for (const dialog of document.querySelectorAll('dialog[open]')) dialog.close();
  for (const dialog of document.querySelectorAll('dialog p')) dialog.textContent = '';
  document.querySelector('#palette-results').replaceChildren();
  document.querySelector('#palette input').value = '';
  for (const id of ['node-menu', 'toast']) {
    const node = document.getElementById(id); popup(node, false); node.replaceChildren();
  }
}
async function reloadConfig(silent = false) {
  if (ctx.state.privacy) return;
  const rev = generation;
  try {
    const config = await rpc('configuration.get');
    if (rev !== generation || ctx.state.privacy) return;
    ctx.config = config; mounted?.update?.('config');
  } catch (error) { if (!silent && rev === generation) notify(error.message); }
}
async function savePreferences(changes) {
  const next = { ...ctx.state.preferences, ...changes };
  try { await rpc('settings.save', next); }
  catch (error) { notify(error.message); }
}
async function changeProxyMode(mode) {
  if (ctx.state.privacy || ctx.state.active || ctx.state.pending || ctx.state.busy || mode === ctx.state.proxyMode) return;
  if (mode === 'system-proxy' && !await confirmAction('系统代理模式在启动后会接管 Windows 代理。遵循系统代理的其他软件也可能受影响。确定切换工作模式？')) return;
  try { await rpc('settings.proxyMode', { mode }); await reloadConfig(); }
  catch (error) { notify(error.message); }
}
async function launchApp(id) {
  if (ctx.state.privacy || !ctx.state.active || ctx.state.pending || ctx.state.busy) return;
  try {
    const result = await rpc('apps.launch', { id });
    if (!ctx.state.privacy) notify(result);
  } catch (error) { notify(error.message); }
}
function redraw(focus = false) {
  mounted?.dispose?.();
  const [title, , render] = pages[ctx.page];
  const heading = el('h1', '', title); heading.tabIndex = -1;
  view.replaceChildren(heading);
  mounted = render(view, ctx);
  document.title = title + ' · Codex Proxy Manager';
  for (const [index, item] of [...nav.children].entries()) {
    if (index === ctx.page) item.setAttribute('aria-current', 'page'); else item.removeAttribute('aria-current');
  }
  if (focus) heading.focus({ preventScroll: true });
}
function navigate(page) {
  if (page === ctx.page || !pages[page]) return;
  const go = () => { ctx.page = page; redraw(true); window.scrollTo(0, 0); };
  transition?.skipTransition?.();
  if (document.startViewTransition && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
    transition = document.startViewTransition(go);
    transition.finished.catch(() => {});
  } else go();
}
document.querySelector('.brand-mark').append(brandMark());
for (const [index, [title, glyph]] of pages.entries()) {
  const item = button(title, () => navigate(index));
  item.prepend(icon(glyph)); nav.append(item);
}
palette = startPalette(ctx, pages.map(p => p[0]));
document.querySelector('#open-palette').addEventListener('click', palette.open);
if (web) {
  web.addEventListener('message', ({ data: message }) => {
    if (!message || typeof message !== 'object') return;
    if ('id' in message) {
      const pending = waiters.get(message.id);
      if (pending) {
        waiters.delete(message.id); clearTimeout(pending.timer);
        if (message.ok) pending.resolve(message.data);
        else pending.reject(new Error(message.error || '操作未完成。'));
      }
      return;
    }
    const data = message.data;
    switch (message.event) {
      case 'state.snapshot': {
        const previous = ctx.state;
        ctx.state = data;
        if (data.privacy && !previous.privacy) clearPrivateSurfaces();
        updateToolbar(data);
        rail.textContent = data.preview ? '本地预览 · ' + data.status : data.status;
        rail.dataset.indicator = data.indicator;
        document.querySelector('#private-banner').hidden = !data.privacy;
        document.querySelector('#version').textContent = data.version;
        if (JSON.stringify(data.preferences) !== JSON.stringify(previous.preferences)) applyAppearance();
        if (first || previous.privacy !== data.privacy) {
          first = false; redraw();
          if (!data.privacy) reloadConfig(true);
        } else {
          mounted?.update?.('state');
          if (!data.privacy && (previous.profile !== data.profile || previous.app !== data.app)) reloadConfig(true);
        }
        break;
      }
      case 'readiness.updated': ctx.readiness = data; mounted?.update?.('readiness'); break;
      case 'traffic.tick': ctx.traffic = data; mounted?.update?.('traffic'); break;
      case 'nodes.updated': ctx.nodes = data; mounted?.update?.('nodes'); break;
      case 'history.updated': ctx.history = data; mounted?.update?.('history'); break;
      case 'toast': notify(data); break;
    }
  });
  rpc('state.get').catch(error => notify(error.message));
} else add(view, el('p', 'muted', '此页面由 WebView2 宿主加载。请运行管理器的 --preview 模式。'));
