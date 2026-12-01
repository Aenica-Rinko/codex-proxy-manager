import { add, el, button, panel, input, field, select, toggle, table, pending } from '../js/ui.js';

const modeOptions = [
  { id: 'chromium', name: 'Chromium / Electron', badge: 'Chromium' },
  { id: 'environment', name: '环境变量', badge: '环境变量' },
  { id: 'in-app', name: '应用内置代理（Telegram 等原生客户端）', badge: '应用内置代理' }
];
export const appModeLabel = mode => (modeOptions.find(option => option.id === mode) || modeOptions[0]).badge;

export function apps(root, ctx) {
  if (ctx.state.privacy) { root.append(panel('', el('p', 'muted', '截图隐私模式下不读取应用名称、路径或进程。'))); return {}; }
  let editing = ctx.config.appId || null, picked = null, scanVersion = 0, scanTimer = 0;
  let mutating = false;
  const list = el('div', 'list'), editor = el('div', 'stack'), processRows = el('div', 'stack');
  const idle = () => !ctx.state.busy && !ctx.state.active && !ctx.state.pending && !ctx.state.privacy;
  const left = panel('应用列表', add(el('div', 'stack'), list, button('新增应用', () => edit(''), 'secondary', !idle())));
  const scanButton = button('扫描所选应用', e => pending(e.currentTarget, scan, '扫描中…'));
  const auto = toggle('自动刷新（20 秒）', false, checked => {
    clearInterval(scanTimer);
    if (checked) { scan(); scanTimer = setInterval(scan, 20000); }
  });
  add(root, add(el('div', 'stack'), add(el('div', 'editor'), left, panel('应用设置', editor)),
    panel('后台进程', add(el('div', 'stack'), el('p', 'muted', '只匹配已核验的程序路径。结束单个进程前会再次确认，不会自动结束。'),
      add(el('div', 'actions'), scanButton, auto.holder), processRows))));
  async function run(method, args) {
    try { return { ok: true, data: await ctx.rpc(method, args) }; }
    catch (error) { ctx.notify(error.message); return { ok: false }; }
  }
  function showList() {
    list.replaceChildren(...ctx.config.apps.map(app => {
      const btn = button('', () => edit(app.id), 'app-list-entry');
      add(btn, el('strong', '', app.name), el('small', '', (app.enabled ? '已启用' : '未启用') + ' · ' + appModeLabel(app.mode)));
      btn.setAttribute('aria-pressed', String(editing === app.id));
      return btn;
    }));
    left.querySelector('button.secondary').disabled = !idle() || ctx.state.preview;
  }
  function edit(id) {
    editing = id; picked = null; scanVersion++; processRows.replaceChildren(); showList(); showEditor();
  }
  function showEditor() {
    editor.replaceChildren();
    const app = ctx.config.apps.find(a => a.id === editing);
    const system = app?.id === 'codex';
    const name = input('text', app?.name || ''); name.maxLength = 120;
    const base = select('启动方式', modeOptions,
      app?.mode || 'chromium', updatePermissions);
    const enabled = toggle('在应用隔离模式中启用此应用', app?.enabled ?? false);
    const enableHelp = el('p', 'muted', '启用的应用共享当前代理档案。系统代理模式不使用此列表限制流量。');
    enableHelp.id = 'app-enabled-help';
    enabled.box.setAttribute('aria-describedby', enableHelp.id);
    const rtc = toggle('限制 WebRTC 直连', app?.rtc ?? true);
    const dns = toggle('限制浏览器本机 DNS', app?.dns ?? false);
    const quic = toggle('关闭 QUIC / HTTP3', app?.quic ?? false);
    const browserOptions = add(el('div', 'actions app-browser-options'), rtc.holder, dns.holder, quic.holder);
    const guideHelp = el('p', 'muted', '在目标应用内一次性配置自定义 SOCKS5 或 HTTP 代理为下方地址。例如 Telegram：设置 → 高级 → 连接类型 → 自定义代理 → SOCKS5。配置后，已运行的应用无需重启即可开启代理。浏览器启动参数不适用。');
    guideHelp.id = 'in-app-proxy-help';
    const endpoint = input('text');
    endpoint.readOnly = true;
    endpoint.classList.add('mono');
    const endpointField = field('本地 SOCKS5 / HTTP 入口', endpoint);
    const copyStatus = el('div', 'muted');
    copyStatus.setAttribute('role', 'status');
    const copy = button('复制本地入口', async () => {
      const value = visibleEndpoint();
      if (!value) return;
      let message;
      try { await navigator.clipboard.writeText(value); message = '已复制本地入口。'; }
      catch { message = '剪贴板不可用，请手动复制上方入口。'; }
      if (copy.isConnected && visibleEndpoint() === value) copyStatus.textContent = message;
    }, 'secondary');
    const guide = panel('应用内置代理', add(el('div', 'stack'), guideHelp,
      add(el('div', 'actions in-app-entry'), endpointField, copy), copyStatus));
    guide.id = 'in-app-proxy-guide';
    function visibleEndpoint() {
      return !ctx.state.privacy && base.value === 'in-app' ? ctx.state.endpoint || '' : '';
    }
    const directory = toggle('允许同安装目录子进程共享代理', app?.includeAppDirectoryChildren ?? false);
    const extraNames = el('textarea');
    extraNames.rows = 2;
    extraNames.maxLength = 4096;
    extraNames.value = (app?.extraProcessNames ?? []).join('\n');
    const scopeHelp = el('p', 'muted', '适用于 Antigravity / VS Code / Cursor 等应用。仅放行此独立安装目录树；附加名称也必须在该目录树中，最多 16 项。用逗号或换行分隔，例如 language_server.exe。');
    scopeHelp.id = 'app-process-scope-help';
    directory.box.setAttribute('aria-describedby', scopeHelp.id);
    extraNames.setAttribute('aria-describedby', scopeHelp.id);
    const filename = input('text', app?.executable ?? '', system ? '自动发现 Codex' : '未指定');
    filename.readOnly = true;
    const choose = button('选择 EXE…', async event => {
      await pending(event.currentTarget, async () => {
        const saved = await run('apps.pickExe');
        if (saved.data && name.isConnected) { picked = saved.data; filename.value = picked; }
      });
      updatePermissions();
    });
    const save = button('保存应用', async event => {
      await pending(event.currentTarget, async () => {
        mutating = true;
        try {
          const result = await run('apps.save', { id: editing, name: name.value, launchMode: base.value, usePickedExe: Boolean(picked),
            enabled: enabled.box.checked, rtc: rtc.box.checked, dns: dns.box.checked, quic: quic.box.checked,
            includeAppDirectoryChildren: directory.box.checked, extraProcessNames: extraNames.value });
          if (result.ok) { await ctx.reloadConfig(); if (!editing) editing = ctx.config.apps.at(-1)?.id || ''; showList(); showEditor(); }
        } finally { mutating = false; }
      });
    }, 'primary');
    const activate = button('用于诊断', async () => {
      if ((await run('apps.activate', { id: editing })).ok) await ctx.reloadConfig();
    });
    const remove = button('删除', async () => {
      if ((await run('apps.delete', { id: editing })).data) { editing = null; await ctx.reloadConfig(); }
    }, 'danger');
    const launch = button('带代理启动（核心运行时可用）', () => { if (app?.enabled) ctx.launchApp(app.id); });
    function updatePermissions() {
      const canEdit = idle() && !ctx.state.preview;
      name.disabled = !canEdit || system; base.disabled = !canEdit || system;
      choose.disabled = !canEdit || system; enabled.box.disabled = !canEdit;
      launch.disabled = !app?.enabled || ctx.state.busy || !ctx.state.active || ctx.state.pending || ctx.state.privacy;
      for (const sw of [rtc, dns, quic]) sw.box.disabled = !canEdit || base.value !== 'chromium';
      browserOptions.dataset.native = String(base.value === 'in-app');
      guide.hidden = base.value !== 'in-app' || ctx.state.privacy;
      if (guide.hidden) base.removeAttribute('aria-describedby');
      else base.setAttribute('aria-describedby', guideHelp.id);
      const value = visibleEndpoint();
      if (endpoint.value !== value) { endpoint.value = value; copyStatus.textContent = ''; }
      endpointField.hidden = copy.hidden = copy.disabled = !value;
      if (!value) copyStatus.textContent = guide.hidden ? '' : '未读取到有效的本地入口。';
      directory.box.disabled = extraNames.disabled = !canEdit || system;
      save.disabled = !canEdit; remove.disabled = !canEdit || !app || system;
      activate.disabled = !idle() || !app || ctx.config.appId === app.id;
      scanButton.disabled = !idle() || !app || ctx.state.preview;
      auto.box.disabled = scanButton.disabled;
    }
    add(editor, ...(!idle() ? [el('p', 'muted', '停止代理并完成清理后才能修改或切换应用。')] : []),
      add(el('div', 'fields'), field('名称', name), field('启动模式', base)),
      field('可执行文件', filename), add(el('div', 'actions'), choose, launch),
      enabled.holder, enableHelp,
      guide,
      browserOptions,
      system ? null : add(el('div', 'stack'), directory.holder, field('附加子进程名（可选）', extraNames), scopeHelp),
      add(el('div', 'actions'), save, activate, remove));
    editor.refresh = updatePermissions;
    updatePermissions();
  }
  async function scan() {
    const app = editing, version = ++scanVersion;
    if (!idle() || !app || ctx.state.preview || !root.contains(processRows)) return;
    const result = await run('apps.scan', { id: app });
    if (scanVersion !== version || !result.ok || !idle() || !root.contains(processRows) || !result.data) return;
    const { processes, unverified } = result.data;
    processRows.replaceChildren(el('p', 'muted', '已核验 ' + processes.length + ' 个 · 无法核验 ' + unverified + ' 个'),
      table(['PID', '启动时间', '程序路径', '操作'], processes.map(p =>
        [el('span', 'mono', p.pid), p.started, p.executable, button('结束…', async event => {
          await pending(event.currentTarget, async () => {
            const end = await run('apps.terminateProcess', { pid: p.pid, token: p.token, app });
            if (end.ok) { ctx.notify(({ Ended: '进程已结束。', Gone: '进程已退出。', IdentityChanged: '身份已变更，未结束进程。', Failed: '无法确认进程结束。' })[end.data] || end.data); await scan(); }
          });
        }, 'danger')])));
  }
  showList(); showEditor();
  return { update(kind) {
    if (kind === 'config') {
      if (editing === null) edit(ctx.config.appId);
      else { showList(); if (!mutating) showEditor(); }
    }
    if (kind === 'state') {
      editor.refresh?.();
      left.querySelector('button.secondary').disabled = !idle() || ctx.state.preview;
      if (!idle()) { scanVersion++; processRows.replaceChildren(); auto.box.checked = false; clearInterval(scanTimer); }
    }
  }, dispose() { scanVersion++; clearInterval(scanTimer); processRows.replaceChildren(); } };
}
