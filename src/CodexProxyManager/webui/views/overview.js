import { add, el, button, panel, select, formatBytes, metric, pending, confirmAction, field, badge, segmented } from '../js/ui.js';
import { createSparkline } from '../components/sparkline.js';
import { appModeLabel } from './apps.js';

export function overview(root, ctx) {
  const hero = el('div', 'hero');
  const state = el('div', 'signal'), readiness = el('p', 'muted'), pickers = el('div', 'actions');
  const currentMode = () => ctx.state.proxyMode || 'app-isolation';
  let draftMode = null;
  const modes = segmented('工作模式', 'proxy-mode', [
    { id: 'app-isolation', name: '应用隔离' }, { id: 'system-proxy', name: '系统代理' }
  ], value => { draftMode = value; updateMode(); });
  const applyMode = button('应用模式', async () => {
    const next = draftMode;
    draftMode = null; updateMode();
    if (next) await ctx.changeProxyMode(next);
  }, 'secondary');
  modes.group.setAttribute('aria-describedby', 'proxy-mode-help');
  readiness.id = 'proxy-mode-help';
  function updateMode() {
    const { active, pending: cleanup, busy, privacy } = ctx.state;
    const locked = active || cleanup || busy || privacy;
    if (locked) draftMode = null;
    const mode = draftMode || currentMode();
    modes.update(mode, locked);
    applyMode.disabled = Boolean(locked || !draftMode || draftMode === currentMode());
    readiness.textContent = cleanup ? '清理未完成。请先选择「重试停止代理」。' : mode === 'system-proxy' ?
      '启动后临时接管 Windows 代理，只影响遵循系统设置的应用；不会接管 TUN 或 WinHTTP。' :
      '核心独立运行，只为已启用应用转发。不会启动应用，也不会修改 Windows 系统代理。';
  }
  const action = button('启动代理', async () => {
    const method = ctx.state.active || ctx.state.pending ? 'session.stop' : 'session.start';
    try { await ctx.rpc(method); } catch (error) { ctx.notify(error.message); }
  }, 'primary');
  add(hero, add(el('div', 'stack'), state, add(el('div', 'actions mode-controls'), modes.group, applyMode), pickers, readiness), action);
  const heroCard = panel('', hero); heroCard.classList.add('hero-card');
  const stats = el('div', 'metrics'), canvas = el('canvas');
  const appRows = el('div', 'launcher-list');
  const launcher = panel('已启用应用 · 快捷启动', appRows);
  const launchRows = new Map();
  let disposed = false, readingApps = false;
  async function refreshApps() {
    if (disposed || launcher.hidden || readingApps || !launchRows.size) return;
    readingApps = true;
    try {
      const statuses = await ctx.rpc('apps.status');
      if (!disposed && !ctx.state.privacy && !launcher.hidden)
        for (const { id, status } of statuses) if (launchRows.has(id)) launchRows.get(id).status.textContent = status;
    } catch { /* Running status is advisory. */ }
    finally { readingApps = false; }
  }
  function updateApps(rebuild) {
    launcher.hidden = Boolean(ctx.state.privacy || currentMode() === 'system-proxy');
    if (launcher.hidden) { appRows.replaceChildren(); launchRows.clear(); return; }
    const enabled = ctx.config.apps.filter(app => app.enabled);
    const disabled = () => !ctx.state.active || ctx.state.busy || ctx.state.pending;
    if (rebuild || (launchRows.size === 0 && enabled.length !== 0)) {
      appRows.replaceChildren(); launchRows.clear();
      for (const app of enabled) {
        const status = el('span', 'tag', '待检查');
        const start = button('启动', async () => { await ctx.launchApp(app.id); refreshApps(); }, 'secondary');
        start.setAttribute('aria-label', '带代理启动 ' + app.name);
        launchRows.set(app.id, { status, start });
        appRows.append(add(el('div', 'launcher-row'), el('strong', '', app.name), el('span', 'tag', appModeLabel(app.mode)), status, start));
      }
      if (!enabled.length) appRows.append(el('p', 'muted', '尚未启用应用。请在「管理应用」中勾选。'));
      refreshApps();
    }
    for (const { start } of launchRows.values()) start.disabled = Boolean(disabled());
  }
  const appTimer = setInterval(refreshApps, 5000);
  canvas.setAttribute('aria-label', '实时上下行流量图，当前读数见下方');
  const graphNote = el('p', 'graph-note mono muted');
  const graph = createSparkline(canvas, graphNote);
  let awaitingPreviewSample = Boolean(ctx.state.preview && ctx.state.active);
  if (awaitingPreviewSample) graph.seedPreview();
  const nodeName = el('h3'), nodeDetails = el('div', 'quick-current'), quickActions = el('div', 'quick-actions');
  const history = add(el('details', 'panel'), el('summary', '', '本次会话事件'));
  const historyList = el('ol', 'history mono');
  add(history, historyList, button('清空会话事件', async () => {
    if (await confirmAction('清空本次运行的内存事件记录？')) await ctx.rpc('history.clear').catch(e => ctx.notify(e.message));
  }));
  add(root, add(el('div', 'stack'), heroCard, stats, launcher,
    add(el('div', 'split'), panel('实时流量', add(el('div', 'legend'), el('span', '', '↓ 下载'), el('span', '', '↑ 上传')), canvas, graphNote),
      panel('节点快切', add(el('div', 'stack'), nodeDetails, quickActions))), history));
  async function activate(method, id) {
    try { await ctx.rpc(method, { id }); await ctx.reloadConfig(); }
    catch (error) { ctx.notify(error.message); update('config'); }
  }
  function update(kind) {
    const { state: s, traffic: t } = ctx;
    if (!kind || kind === 'state' || kind === 'config' || kind === 'readiness') {
      const disabled = s.active || s.busy || s.pending || s.privacy;
      state.textContent = s.status; state.dataset.indicator = s.indicator;
      heroCard.dataset.indicator = s.indicator;
      updateMode();
      action.textContent = s.pending ? '重试停止代理' : s.active ? '停止代理' : '启动代理';
      action.disabled = Boolean(s.busy);
      pickers.replaceChildren(
        field('当前档案', select('当前档案', ctx.config.profiles.length ? ctx.config.profiles : [{ id: '', name: s.profile || '未选择' }],
          ctx.config.profiles.length ? ctx.config.profileId : '', id => activate('profiles.activate', id), disabled || !ctx.config.profiles.length)));
      updateApps(!kind || kind === 'config');
      graph.refresh();
    }
    if (!kind || kind === 'state' || kind === 'nodes') {
      const current = s.active ? ctx.nodes.find(n => n.current) : null;
      nodeName.textContent = current?.name || (s.active && s.node !== '—' ? s.node : '') || '尚未选择节点';
      nodeDetails.replaceChildren(nodeName);
      if (current) add(nodeDetails, current.type && current.type !== '—' ? el('span', 'tag protocol-tag', current.type) : null, badge(current.delay));
      const proxyBusy = s.busy || !s.active;
      const choices = ctx.nodes.filter(n => n.id !== current?.id);
      const hint = !s.active ? '代理未运行' : choices.length ? '选择要切换的节点…' : '无其他可选节点';
      const node = select('快速切换节点', [{ id: '', name: hint }, ...choices], '',
        id => { if (id) { node.value = ''; activate('nodes.switch', id); } }, proxyBusy || !choices.length);
      node.options[0].disabled = true;
      quickActions.replaceChildren(node, add(el('div', 'quick-tools'), ...[['全部测速', 'nodes.test'], ['切换最低延迟节点', 'nodes.fastest']].map(([label, method]) =>
        button(label, event => pending(event.currentTarget, async () => {
          try { await ctx.rpc(method); } catch (error) { ctx.notify(error.message); }
        }), '', proxyBusy))));
    }
    if (!kind || kind === 'traffic') {
      const values = [formatBytes(t.down) + '/s', formatBytes(t.up) + '/s', (t.connections || 0).toString(),
        formatBytes(t.totalDown) + ' / ' + formatBytes(t.totalUp)];
      if (!stats.children.length) stats.append(...['下载速率', '上传速率', '活动连接', '累计下载 / 上传'].map((label, i) => metric(label, values[i])));
      else values.forEach((value, i) => { stats.children[i].lastElementChild.textContent = value; });
      const blank = !Number(t.down) && !Number(t.up);
      if (!(awaitingPreviewSample && s.active && blank)) {
        awaitingPreviewSample = false;
        graph.record(t.down, t.up);
      }
    }
    if (!kind || kind === 'history') {
      historyList.replaceChildren(...ctx.history.map(text => el('li', '', text)));
      if (!ctx.history.length) historyList.append(el('li', 'muted', '暂无事件。'));
    }
  }
  update();
  return { update, dispose() { disposed = true; clearInterval(appTimer); graph.dispose(); } };
}
