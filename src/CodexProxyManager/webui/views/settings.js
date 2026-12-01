import { add, el, button, panel, input, table } from '../js/ui.js';

function segmented(label, name, choices, change) {
  const controls = choices.map(({ id, name: text }) => {
    const radio = input('radio', id);
    radio.name = name;
    radio.addEventListener('change', () => { if (radio.checked) change(radio.value); });
    return { radio, item: add(el('label', 'segment'), radio, el('span', '', text)) };
  });
  const group = add(el('fieldset', 'segment-group'), el('legend', '', label),
    add(el('div', 'segment-track'), ...controls.map(({ item }) => item)));
  return { group, update(value, disabled) {
    group.disabled = disabled;
    for (const { radio } of controls) radio.checked = radio.value === value;
  } };
}

function swatchWindow(mode) {
  return add(el('span', 'swatch-window ' + mode), el('span', 'swatch-rail'),
    add(el('span', 'swatch-body'), el('span'), el('span')));
}

export function settings(root, ctx) {
  const modes = [{ id: 'system', name: '跟随系统' }, { id: 'dark', name: '深色' }, { id: 'light', name: '浅色' }];
  const presets = [['obsidian', '曜石靛蓝'], ['emerald', '翡翠终端'], ['nordic', '北欧灰蓝'], ['paper', '温润纸墨']];
  const mode = segmented('配色模式', 'appearance-mode', modes, async value => {
    await ctx.savePreferences({ mode: value }); refresh();
  });
  const density = segmented('界面密度', 'appearance-density', [{ id: 'comfortable', name: '舒适' }, { id: 'compact', name: '紧凑' }],
    async value => { await ctx.savePreferences({ density: value }); refresh(); });
  const swatches = add(el('div', 'swatches'), ...presets.map(([id, name]) => {
    const buttonNode = button('', () => ctx.savePreferences({ preset: id }), 'swatch');
    buttonNode.dataset.preset = id;
    const preview = add(el('span', 'swatch-preview'), swatchWindow('dark'), swatchWindow('light'));
    const dot = el('span', 'swatch-dot'), check = el('span', 'swatch-check', '✓');
    for (const decoration of [preview, dot, check]) decoration.setAttribute('aria-hidden', 'true');
    return add(buttonNode, preview, add(el('span', 'swatch-label'), dot, el('span', '', name), check));
  }));
  const components = el('div', 'stack');
  function refresh() {
    const state = ctx.state.preferences;
    mode.update(state.mode, ctx.state.privacy); density.update(state.density, ctx.state.privacy);
    [...swatches.children].forEach(item => { item.disabled = ctx.state.privacy; item.setAttribute('aria-pressed', String(item.dataset.preset === state.preset)); });
  }
  add(root, add(el('div', 'stack'),
    panel('配色与密度', add(el('div', 'stack'), add(el('div', 'appearance-controls'), mode.group, density.group), swatches)),
    add(el('div', 'editor'), panel('环境组件', components),
      panel('快捷键', table(['按键', '操作'], [
        [el('kbd', '', 'Ctrl K'), '打开或关闭命令面板'],
        [el('kbd', '', '↑ ↓ / Enter'), '筛选并执行命令 / 切换聚焦节点'],
        [el('kbd', '', 'Esc'), '关闭对话框或清空节点搜索'],
        [el('kbd', '', 'Shift F10'), '打开所选节点的操作菜单'],
      ]))),
    panel('关于', add(el('div', 'stack'), el('h3', '', 'Codex Proxy Manager ' + ctx.state.version),
      el('p', 'muted', 'Rinko · GPL-3.0-only + Microsoft Edge WebView2 链接附加许可。'),
      el('p', 'muted', '仅对显式启动或恢复的目标应用建立进程级代理。缺少 WebView2 Runtime 时可使用旧界面，也可手动传入 --legacy-ui。组件与网络状态不等于外网可用。')))));
  components.append(el('p', 'muted', '检查中…'));
  ctx.rpc('settings.components').then(flags => components.replaceChildren(
    ...Object.entries({ mihomo: 'Mihomo', geosite: 'GeoSite', geoip: 'GeoIP' }).map(([key, label]) =>
      el('p', flags[key] ? 'good' : 'note', label + (flags[key] ? ' · 就绪' : ' · 未检测到')))), error =>
    components.replaceChildren(el('p', 'muted', error.message)));
  refresh();
  return { update(kind) { if (kind === 'state') refresh(); } };
}
