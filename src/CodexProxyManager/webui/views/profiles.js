import { add, el, button, panel, input, field, select, toggle, table, pending } from '../js/ui.js';

const sources = [
  ['subscription', '远程订阅'], ['share-links', '分享链接'], ['local-file', '本地 YAML 文件'],
  ['local-upstream', '本地代理'], ['external-mihomo', '外部 Clash / Mihomo'],
];
export function profiles(root, ctx) {
  if (ctx.state.privacy) { root.append(panel('', el('p', 'muted', '截图隐私模式下不读取或修改代理档案。'))); return {}; }
  const list = el('div', 'list'), form = el('div', 'stack'), topology = el('div', 'stack');
  const sourceOptions = el('div', 'actions'), fields = el('div', 'stack'), name = input('text');
  name.maxLength = 120;
  const note = el('p', 'muted');
  const canEdit = () => !ctx.state.preview && !ctx.state.active && !ctx.state.busy && !ctx.state.pending && !ctx.state.privacy;
  let source = 'subscription', importSnapshot, editorFields = {}, alive = true;
  async function run(method, args) {
    try { return { ok: true, data: await ctx.rpc(method, args) }; }
    catch (error) { ctx.notify(error.message); return { ok: false }; }
  }
  let newestProbe = 0, importPending = false;
  async function resetImport() {
    importSnapshot = null; topology.replaceChildren();
    await run('profiles.cancelImport');
  }
  function drawList() {
    list.replaceChildren(...ctx.config.profiles.map(p => {
      const current = p.id === ctx.config.profileId;
      return add(el('div', 'stack'), el('strong', '', p.name),
        el('small', '', (sources.find(([id]) => id === p.kind)?.[1] || p.kind) + (current ? ' · 当前' : '')),
        add(el('div', 'actions'), button('设为当前', async () => {
          if ((await run('profiles.activate', { id: p.id })).ok) await ctx.reloadConfig();
        }, '', current || ctx.state.active || ctx.state.pending || ctx.state.busy),
        button('移除…', async () => { if ((await run('profiles.delete', { id: p.id })).data) await ctx.reloadConfig(); },
          'danger', !canEdit() || ctx.config.profiles.length <= 1)));
    }));
    const automation = (fastest, failover) => run('profiles.automation', { fastest, failover }).then(() => ctx.reloadConfig());
    list.append(el('h3', '', '自动化'),
      toggle('启动后自动选最快', ctx.config.fastest, enabled => automation(enabled, ctx.config.failover), !canEdit()).holder,
      toggle('自动故障切换', ctx.config.failover, enabled => automation(ctx.config.fastest, enabled), !canEdit()).holder);
  }
  const save = button('保存并设为当前', async event => {
    await pending(event.currentTarget, async () => {
      const values = { name: name.value, kind: source };
      for (const [key, control] of Object.entries(editorFields)) values[key] = key === 'port' ? Number(control.value) : control.value;
      if (importSnapshot) values.token = importSnapshot.token;
      if ((await run('profiles.add', values)).ok) {
        name.value = ''; importSnapshot = null; topology.replaceChildren(); drawFields(); await ctx.reloadConfig();
      }
    });
    updatePermissions();
  }, 'primary');
  function updatePermissions() {
    name.disabled = !canEdit();
    save.disabled = !canEdit() || importPending || (source === 'local-file' && !importSnapshot);
    save.textContent = source === 'local-file' ? '确认导入并设为当前' : '保存并设为当前';
    fields.querySelectorAll('button,input,textarea,select').forEach(control => { control.disabled = !canEdit() || importPending; });
  }
  function drawFields() {
    editorFields = {}; fields.replaceChildren(); note.textContent = '';
    const addField = (key, label, control) => { editorFields[key] = control; fields.append(field(label, control)); };
    if (source === 'subscription') addField('value', 'HTTP / HTTPS 订阅地址', input('password'));
    if (source === 'share-links') addField('value', '分享链接或 Base64 内容', el('textarea'));
    if (source === 'local-upstream' || source === 'external-mihomo') {
      addField('host', '回环地址', input('text', '127.0.0.1'));
      addField('port', '流量端口', input('number', '7890'));
      if (source === 'local-upstream') {
        addField('protocol', '上游协议', select('上游协议', [{ id: 'socks5', name: 'SOCKS5' }, { id: 'http', name: 'HTTP' }], 'socks5'));
        addField('username', '用户名（可选）', input('text'));
        addField('password', '密码（可选）', input('password'));
      } else {
        addField('controller', '控制接口地址', input('text', 'http://127.0.0.1:9090'));
        addField('group', '控制策略组（可选）', input('text'));
        addField('secret', '控制密钥（可选）', input('password'));
      }
      const probe = button(source === 'local-upstream' ? '测试本地端口' : '测试控制接口', event => pending(event.currentTarget, async () => {
        const version = ++newestProbe;
        const result = source === 'local-upstream'
          ? await run('profiles.probePort', { host: editorFields.host.value, port: Number(editorFields.port.value) })
          : await run('profiles.probeController', { controller: editorFields.controller.value, secret: editorFields.secret.value });
        if (!alive || version !== newestProbe || !result.ok) return;
        note.textContent = typeof result.data === 'boolean' ? (result.data ? '本地端口可连接；不代表外网可用。' : '本地端口无法连接或超时。') :
          '控制接口可读取，发现 ' + result.data + ' 个可切换策略组；未验证外网。';
      }, '测试中…'));
      fields.append(probe);
    }
    if (source === 'local-file') fields.append(button('选择并预览本地文件…', async event => {
      const target = event.currentTarget;
      await pending(target, async () => {
        importPending = true; updatePermissions(); importSnapshot = null; topology.replaceChildren();
        try {
          const result = await run('profiles.previewImport');
          if (!alive || ctx.state.privacy || source !== 'local-file' || !result.data) return;
          importSnapshot = result.data;
          const { nodes, groups, entry, rows } = importSnapshot;
          add(topology, el('h3', '', '即将导入 ' + nodes + ' 个节点 · ' + groups + ' 个原策略组'),
            el('p', 'muted', '管理器入口：' + entry + '。确认前未写入档案。'),
            table(['策略组', '类型', '成员引用'], rows),
            button('取消此导入', async () => { await resetImport(); updatePermissions(); }));
        } finally { importPending = false; updatePermissions(); }
      }, '校验中…');
      updatePermissions();
    }));
    updatePermissions();
  }
  for (const [key, label] of sources) {
    const tab = button(label, () => {
      if (importPending) return;
      newestProbe++;
      if (source === 'local-file') resetImport();
      source = key;
      [...sourceOptions.children].forEach((child, i) => child.setAttribute('aria-pressed', String(sources[i][0] === source)));
      drawFields();
    });
    tab.setAttribute('aria-pressed', String(key === source)); sourceOptions.append(tab);
  }
  add(form, sourceOptions, field('档案名称', name), fields, topology, note, add(el('div', 'actions'), save));
  add(root, add(el('div', 'editor'), panel('已有档案', list), panel('新增代理档案', form)));
  drawList(); drawFields();
  return { update(kind) { if (kind === 'state' || kind === 'config') { drawList(); updatePermissions(); } },
    dispose() { alive = false; if (importSnapshot || importPending) ctx.rpc('profiles.cancelImport').catch(() => {}); } };
}
