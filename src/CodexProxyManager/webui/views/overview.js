import { add, el, button, panel, select, formatBytes, metric, pending, confirmAction, field, badge } from '../js/ui.js';
import { createSparkline } from '../components/sparkline.js';

export function overview(root, ctx) {
  const hero = el('div', 'hero');
  const state = el('div', 'signal'), readiness = el('p', 'muted'), pickers = el('div', 'actions');
  const action = button('启动代理', async () => {
    const method = ctx.state.active || ctx.state.pending ? 'session.stop' : 'session.start';
    try { await ctx.rpc(method); } catch (error) { ctx.notify(error.message); }
  }, 'primary');
  add(hero, add(el('div', 'stack'), state, pickers, readiness), action);
  const heroCard = panel('', hero); heroCard.classList.add('hero-card');
  const stats = el('div', 'metrics'), canvas = el('canvas');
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
  add(root, add(el('div', 'stack'), heroCard, stats,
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
      readiness.textContent = s.active ? '入口可用不等于目标网站可达。停止代理不会关闭应用。' :
        s.pending ? '清理未完成。请先选择「重试停止代理」。' : ctx.readiness.hint || '正在检查启动条件…';
      action.textContent = s.pending ? '重试停止代理' : s.active ? '停止代理' : ctx.readiness.action || '启动代理';
      action.disabled = s.busy || (!s.active && !s.pending && ctx.readiness.kind === 'Checking');
      pickers.replaceChildren(
        field('当前应用', select('当前应用', ctx.config.apps.length ? ctx.config.apps : [{ id: '', name: s.app || '未选择' }],
          ctx.config.apps.length ? ctx.config.appId : '', id => activate('apps.activate', id), disabled || !ctx.config.apps.length)),
        field('当前档案', select('当前档案', ctx.config.profiles.length ? ctx.config.profiles : [{ id: '', name: s.profile || '未选择' }],
          ctx.config.profiles.length ? ctx.config.profileId : '', id => activate('profiles.activate', id), disabled || !ctx.config.profiles.length)));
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
  return { update, dispose: graph.dispose };
}
