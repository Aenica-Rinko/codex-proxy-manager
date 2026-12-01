import { button, el } from '../js/ui.js';

export function startPalette(ctx, titles) {
  const dialog = document.querySelector('#palette');
  const search = dialog.querySelector('input');
  const results = document.querySelector('#palette-results');
  let commands = [], selected = 0;
  function build() {
    const safe = !ctx.state.privacy, idle = !ctx.state.active && !ctx.state.pending && !ctx.state.busy;
    const run = (method, args = {}) => async () => {
      try { await ctx.rpc(method, args); if (method === 'apps.activate' || method === 'profiles.activate') await ctx.reloadConfig(); }
      catch (error) { ctx.notify(error.message); }
    };
    return [
      ...titles.map((name, i) => [name, () => ctx.navigate(i)]),
      ...(ctx.state.busy ? [] : ctx.state.pending ? [['重试停止代理', run('session.stop')]] :
        ctx.state.active ? [['停止代理', run('session.stop')], ['测试所有节点延迟', run('nodes.test')], ['切换最低延迟节点', run('nodes.fastest')]] :
          [['启动代理', run('session.start')]]),
      [ctx.state.privacy ? '关闭截图隐私' : '开启截图隐私', run('privacy.screenshot', { enabled: !ctx.state.privacy })],
      ...(safe ? ['system', 'dark', 'light'].map((mode, i) => [['跟随系统外观', '深色外观', '浅色外观'][i], () => ctx.savePreferences({ mode })]) : []),
      ...(ctx.state.active && !ctx.state.busy ? ctx.nodes.slice(0, 500).map(n => ['切换节点 · ' + n.name, run('nodes.switch', { id: n.id })]) : []),
      ...(safe && idle ? [
        ...[['app-isolation', '应用隔离'], ['system-proxy', '系统代理']].filter(([id]) => id !== ctx.state.proxyMode)
          .map(([id, name]) => ['切换工作模式 · ' + name, () => ctx.changeProxyMode(id)]),
        ...ctx.config.profiles.map(p => ['切换档案 · ' + p.name, run('profiles.activate', { id: p.id })]),
      ] : []),
      ...(safe && ctx.state.active && !ctx.state.busy && !ctx.state.pending ?
        ctx.config.apps.filter(app => app.enabled).map(app => ['带代理启动 · ' + app.name, () => ctx.launchApp(app.id)]) : []),
    ];
  }
  function render() {
    const query = search.value.trim().toLocaleLowerCase();
    commands = build().filter(([title]) => title.toLocaleLowerCase().includes(query)).slice(0, 50);
    selected = Math.min(Math.max(selected, 0), commands.length - 1);
    results.replaceChildren(...commands.map(([name, act], index) => {
      const btn = button(name, () => { dialog.close(); act(); });
      btn.setAttribute('aria-pressed', String(index === selected)); return btn;
    }));
    if (!commands.length) results.append(el('p', 'muted', '未找到命令'));
  }
  function open() {
    if (dialog.open || document.querySelector('dialog[open]')) return;
    search.value = ''; selected = 0; render(); dialog.showModal();
  }
  dialog.addEventListener('close', () => { dialog.returnValue = ''; results.replaceChildren(); commands = []; });
  search.addEventListener('input', () => { selected = 0; render(); });
  dialog.addEventListener('keydown', event => {
    if (event.isComposing) return;
    if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
      event.preventDefault(); selected += event.key === 'ArrowUp' ? -1 : 1; render();
      results.children[selected]?.scrollIntoView({ block: 'nearest' });
    } else if (event.key === 'Enter' && event.target === search && commands[selected]) {
      event.preventDefault(); const act = commands[selected][1]; dialog.close(); act();
    }
  });
  window.addEventListener('keydown', event => {
    if (!event.isComposing && event.ctrlKey && event.key.toLowerCase() === 'k') {
      event.preventDefault(); if (dialog.open) dialog.close(); else open();
    }
  });
  return { open };
}
