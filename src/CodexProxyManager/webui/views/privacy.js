import { add, el, button, panel, toggle, table, pending, metric } from '../js/ui.js';

export function privacy(root, ctx) {
  const description = el('p', 'muted', '正在读取当前应用的隐私限制…'), result = el('p', 'muted');
  const diag = el('div', 'stack'), probeNote = el('p', 'muted');
  let canProbe = false, report = null, disposed = false;
  async function run(method, params = {}) {
    try { return { ok: true, data: await ctx.rpc(method, params) }; }
    catch (error) { if (!disposed) ctx.notify(error.message); return { ok: false }; }
  }
  const screenshot = toggle('截图隐私模式', ctx.state.privacy, async enabled => {
    if (!(await run('privacy.screenshot', { enabled })).ok && !disposed) screenshot.box.checked = ctx.state.privacy;
  });
  const browserProbe = button('运行本地 WebRTC 检测', e => pending(e.currentTarget, async () => {
    const check = await run('privacy.probe'); if (check.ok) result.textContent = check.data;
  }, '检测中…'), 'secondary', true);
  const clear = button('清理项目日志…', async () => {
    const cleared = await run('privacy.clearLogs'); if (cleared.data != null) ctx.notify('已清理 ' + cleared.data + ' 个项目日志文件。');
  }, 'danger');
  const open = button('打开日志目录', () => run('privacy.openLogs'));
  const probe = toggle('包含节点延迟探测', false);
  const collect = button('运行诊断', e => pending(e.currentTarget, async () => {
    const response = await run('diagnostics.collect', { probe: probe.box.checked });
    if (!response.data || disposed) return;
    report = response.data; exportBtn.disabled = ctx.state.preview;
    diag.replaceChildren(add(el('div', 'metrics'),
      ...[['通过', 'pass', 'good'], ['注意', 'warn', 'note'], ['跳过', 'skip', ''], ['失败', 'fail', 'bad']].map(([label, key, tone]) => metric(label, report[key], tone))),
      table(['项目', '状态', '说明'], report.rows.map(row => [el('span', 'mono', row.code), row.state, row.message])));
  }, '诊断中…'), 'primary');
  const exportBtn = button('导出脱敏报告…', async () => { if ((await run('diagnostics.export')).data) ctx.notify('脱敏报告已保存。'); }, '', true);
  add(root, add(el('div', 'stack'), panel('当前应用隐私', add(el('div', 'stack'), description,
    el('p', 'muted', '启动参数不等同实际泄漏保护。仅支持对 Chrome / Edge 做本地隔离测试，不使用公网 STUN。'),
    add(el('div', 'actions'), browserProbe, button('编辑应用选项', () => ctx.navigate(2), '', ctx.state.privacy)), result)),
    panel('截图与本地日志', add(el('div', 'stack'), screenshot.holder, el('p', 'muted', '新日志仅记录固定事件。每份 1 MB 并保留一份轮转备份，最多保留 7 天。'),
      add(el('div', 'actions'), open, clear))),
    panel('连接诊断', add(el('div', 'stack'), el('p', 'muted', '这是脱敏状态快照，不代表目标网站登录或真实隐私效果。'),
      add(el('div', 'actions'), collect, exportBtn, probe.holder), probeNote, diag))));
  diag.append(el('p', 'muted', '暂无报告。'));
  async function refresh() {
    const value = await run('privacy.status');
    if (disposed || !value.ok) return;
    description.textContent = value.data.description; canProbe = value.data.canProbe;
    controls();
  }
  function controls() {
    const s = ctx.state;
    screenshot.box.disabled = s.busy; browserProbe.disabled = s.privacy || s.active || s.pending || s.busy || !canProbe;
    clear.disabled = s.preview || s.privacy || s.active || s.pending || s.busy; open.disabled = s.preview || s.privacy || s.busy;
    collect.disabled = s.busy; probe.box.disabled = s.pending || !s.active; exportBtn.disabled = s.preview || !report || s.busy;
    if (probe.box.disabled) probe.box.checked = false;
  }
  refresh(); controls();
  return { update(kind) { if (kind === 'state') { controls(); refresh(); } }, dispose() { disposed = true; } };
}
