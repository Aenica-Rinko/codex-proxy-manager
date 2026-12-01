import { add, el, button, panel, select, input, badge, popup } from '../js/ui.js';

export function nodes(root, ctx) {
  const stack = add(el('div', 'stack')); root.append(stack);
  const groupBody = el('div', 'stack');
  const toolbar = el('div', 'actions'), list = el('div'), total = el('small');
  const search = input('search', '', '搜索名称或协议'); search.setAttribute('aria-label', '搜索节点');
  let filter = 'all', sort = 'source', groups = [], breadcrumb = [], generation = 0;
  const filters = [['all', '全部'], ['favorite', '收藏'], ['available', '可用'], ['low', '低延迟']];
  const menu = document.querySelector('#node-menu');
  const busy = () => ctx.state.busy || !ctx.state.active || ctx.state.pending;
  async function run(method, args) {
    try { return await ctx.rpc(method, args); }
    catch (error) { ctx.notify(error.message); return null; }
  }
  function renderGroups() {
    groupBody.replaceChildren();
    if (ctx.state.privacy) { groupBody.append(el('p', 'muted', '截图隐私模式下不读取策略组。')); return; }
    if (!ctx.state.active) { groupBody.append(el('p', 'muted', '启动代理后读取控制接口中的策略组。')); return; }
    const group = groups.find(g => g.name === breadcrumb.at(-1));
    const selector = select('策略组', groups.map(g => ({ id: g.name, name: g.name + ' · ' + g.kind })), group?.name || '', name => {
      breadcrumb = [name]; renderGroups();
    }, !groups.length || busy());
    add(groupBody, add(el('div', 'actions'), selector, button('刷新策略组', loadGroups, '', busy())));
    if (!group) return;
    if (breadcrumb.length > 1) {
      const trail = el('nav', 'bread'); trail.setAttribute('aria-label', '策略组路径');
      breadcrumb.forEach((name, i) => {
        if (i) {
          const divider = el('span', 'muted', '›'); divider.setAttribute('aria-hidden', 'true'); trail.append(divider);
        }
        if (i === breadcrumb.length - 1) {
          const step = el('span', 'bread-current', name); step.setAttribute('aria-current', 'location'); trail.append(step);
        } else {
          trail.append(button(name, () => {
            breadcrumb = breadcrumb.slice(0, i + 1); renderGroups();
            groupBody.querySelector('select')?.focus();
          }));
        }
      });
      groupBody.append(trail);
    }
    const members = el('div', 'actions');
    for (const name of group.members) {
      const nested = groups.some(g => g.name === name) && !breadcrumb.includes(name);
      const act = button(name === group.current ? name + ' · 当前' : name, async () => {
        const result = await run('groups.select', { group: group.name, member: name });
        if (result && root.contains(groupBody) && !ctx.state.privacy) { groups = result; renderGroups(); }
      }, name === group.current ? 'current' : '', group.kind !== 'Selector' || busy());
      add(members, act, nested ? button('展开 ' + name, () => {
        breadcrumb.push(name); renderGroups();
        groupBody.querySelector('.bread button')?.focus();
      }) : null);
    }
    groupBody.append(members);
  }
  async function loadGroups() {
    const request = ++generation;
    if (busy() || ctx.state.privacy) return;
    const result = await run('groups.get');
    if (!result || request !== generation || ctx.state.privacy || !ctx.state.active) return;
    groups = result; if (!groups.some(g => g.name === breadcrumb.at(-1))) breadcrumb = groups.length ? [groups[0].name] : [];
    renderGroups();
  }
  function contextMenu(node, anchor) {
    popup(menu, false); menu.replaceChildren();
    const action = (label, method, disabled = false) => button(label, () => {
      popup(menu, false); if (anchor.isConnected) anchor.focus(); run(method, { id: node.id });
    }, '', disabled);
    add(menu, action('切换到此节点', 'nodes.switch', busy()), action(node.favorite ? '取消收藏' : '收藏节点', 'nodes.favorite', ctx.state.busy || ctx.state.privacy),
      action('测试节点延迟', 'nodes.probe', busy()));
    popup(menu, true);
    const rect = anchor.getBoundingClientRect();
    menu.style.left = Math.min(Math.max(8, rect.left), innerWidth - menu.offsetWidth - 8) + 'px';
    const below = rect.bottom + 4;
    menu.style.top = (below + menu.offsetHeight <= innerHeight - 8 ? below : Math.max(8, rect.top - menu.offsetHeight - 4)) + 'px';
    menu.querySelector('button:not(:disabled)')?.focus();
  }
  function renderList() {
    const query = ctx.state.privacy ? '' : search.value.trim().toLocaleLowerCase();
    const filtered = ctx.nodes.filter(n => (!query || (n.name + ' ' + n.type).toLocaleLowerCase().includes(query)) &&
      (filter !== 'favorite' || n.favorite) && (filter !== 'available' || n.delay > 0) && (filter !== 'low' || (n.delay > 0 && n.delay < 150)));
    if (sort === 'name') filtered.sort((a, b) => a.name.localeCompare(b.name));
    if (sort === 'delay') filtered.sort((a, b) => (a.delay || Infinity) - (b.delay || Infinity));
    const activeId = list.contains(document.activeElement) ? document.activeElement.dataset.nodeId : null;
    const activators = [];
    const make = n => {
      const anchor = button(n.name, () => {}, 'node-name');
      anchor.dataset.nodeId = n.id;
      anchor.addEventListener('dblclick', () => { if (!busy()) run('nodes.switch', { id: n.id }); });
      anchor.addEventListener('keydown', event => {
        if (event.isComposing) return;
        if (event.key === 'Enter' && !busy()) { event.preventDefault(); run('nodes.switch', { id: n.id }); }
        if (event.key === 'ContextMenu' || (event.shiftKey && event.key === 'F10')) {
          event.preventDefault(); contextMenu(n, anchor);
        }
      });
      anchor.addEventListener('contextmenu', event => { event.preventDefault(); contextMenu(n, anchor); });
      activators.push(anchor); return anchor;
    };
    const more = (n, anchor) => {
      const item = button('⋯', () => contextMenu(n, anchor)); item.setAttribute('aria-label', '节点操作'); return item;
    };
    list.replaceChildren();
    if (ctx.state.preferences?.nodeView === 'cards') {
      const grid = el('div', 'node-grid');
      for (const n of filtered) {
        const anchor = make(n);
        add(grid, add(el('article', n.current ? 'node-tile current' : 'node-tile'), anchor, el('small', '', n.type),
          add(el('div', 'section-head'), badge(n.delay), more(n, anchor))));
      }
      list.append(grid);
    } else {
      const body = el('tbody');
      const headings = add(el('tr'), ...['节点', '协议', '延迟', '收藏', '操作'].map(label => {
        const th = el('th', '', label); th.scope = 'col'; return th;
      }));
      for (const n of filtered) {
        const anchor = make(n);
        const row = add(el('tr', n.current ? 'current' : ''), add(el('td'), anchor), el('td', '', n.type), add(el('td'), badge(n.delay)),
          el('td', n.favorite ? 'note' : 'muted', n.favorite ? '已收藏' : '—'), add(el('td'), more(n, anchor)));
        row.addEventListener('contextmenu', event => { if (!event.defaultPrevented) { event.preventDefault(); contextMenu(n, anchor); } });
        body.append(row);
      }
      list.append(add(el('div', 'scroll'), add(el('table'), add(el('thead'), headings), body)));
    }
    total.textContent = filtered.length + ' / ' + ctx.nodes.length + ' 个节点 · 双击或 Enter 切换';
    if (!filtered.length) list.append(el('p', 'muted', '没有符合条件的节点。'));
    if (activeId) activators.find(node => node.dataset.nodeId === activeId)?.focus({ preventScroll: true });
  }
  function buildToolbar() {
    toolbar.replaceChildren(search,
      select('节点排序', [{ id: 'source', name: '原始顺序' }, { id: 'name', name: '按名称' }, { id: 'delay', name: '按延迟' }],
        sort, value => { sort = value; renderList(); }),
      button(ctx.state.preferences?.nodeView === 'list' ? '切换到卡片' : '切换到表格',
        () => ctx.savePreferences({ nodeView: ctx.state.preferences.nodeView === 'list' ? 'cards' : 'list' }), '', !ctx.state.preferences),
      button('全部测速', () => run('nodes.test'), '', busy()), button('刷新订阅', () => run('nodes.refresh'), '', busy()));
  }
  const chips = add(el('div', 'chips'), ...filters.map(([key, label]) => {
    const chip = button(label, () => {
      filter = key; [...chips.children].forEach((item, i) => item.setAttribute('aria-pressed', String(filters[i][0] === key))); renderList();
    });
    chip.setAttribute('aria-pressed', String(key === filter)); return chip;
  }));
  add(stack, panel('策略组与引用', groupBody), panel('节点目录', add(el('div', 'stack'), toolbar, chips, list, total)));
  search.addEventListener('input', renderList);
  search.addEventListener('keydown', event => {
    if (event.key === 'Escape' && search.value) { event.preventDefault(); search.value = ''; renderList(); }
  });
  search.disabled = ctx.state.privacy;
  buildToolbar(); renderList(); renderGroups(); loadGroups();
  return { update(kind) {
    if (kind === 'nodes') renderList();
    if (kind === 'state') {
      if (!ctx.state.active) { groups = []; breadcrumb = []; }
      buildToolbar(); renderList(); renderGroups();
    }
  }, dispose() { generation++; popup(menu, false); menu.replaceChildren(); } };
}
