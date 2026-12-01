export const emptyConfig = () => ({ apps: [], profiles: [], appId: '', profileId: '', fastest: false, failover: false });
export function el(tag, classes = '', text = '') {
  const node = document.createElement(tag);
  if (classes) node.className = classes;
  if (text !== '') node.textContent = text;
  return node;
}
export function add(parent, ...children) {
  parent.append(...children.filter(Boolean)); return parent;
}
export function button(label, handler, style = '', disabled = false) {
  const node = el('button', style, label); node.type = 'button'; node.disabled = disabled;
  node.addEventListener('click', handler); return node;
}
export function panel(title, ...children) {
  return add(el('section', 'panel'), title ? el('h2', '', title) : null, ...children);
}
export function select(labelText, entries, value, listener, disabled = false) {
  const input = el('select'); input.disabled = disabled;
  for (const entry of entries) {
    const option = el('option', '', entry.name); option.value = entry.id; input.append(option);
  }
  input.value = value; input.setAttribute('aria-label', labelText);
  if (listener) input.addEventListener('change', () => listener(input.value));
  return input;
}
export function input(type, value = '', placeholder = '') {
  const node = el('input'); node.type = type; node.value = value; node.placeholder = placeholder; return node;
}
export function field(label, control) { return add(el('label', 'field'), el('span', '', label), control); }
export function segmented(label, name, choices, change) {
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
export function toggle(label, checked, change, disabled = false) {
  const box = input('checkbox'); box.checked = checked; box.disabled = disabled; box.setAttribute('role', 'switch');
  if (change) box.addEventListener('change', () => change(box.checked));
  const holder = add(el('label', 'toggle'), box, el('span', '', label)); return { holder, box };
}
export function table(columns, rows) {
  const header = add(el('tr'), ...columns.map(column => { const th = el('th', '', column); th.scope = 'col'; return th; }));
  const body = el('tbody');
  for (const row of rows) add(body, add(el('tr'), ...row.map(cell => cell instanceof Node ? add(el('td'), cell) : el('td', '', cell ?? '—'))));
  return add(el('div', 'scroll'), add(el('table'), add(el('thead'), header), body));
}
export function formatBytes(n) {
  let count = Math.max(0, Number(n) || 0);
  if (count < 1024) return Math.round(count) + ' B';
  for (const unit of ['KB', 'MB', 'GB', 'TB']) {
    count /= 1024; if (count < 1024 || unit === 'TB') return count.toFixed(count < 10 ? 2 : 1) + ' ' + unit;
  }
  return '0 B';
}
export function tone(delay) { return delay <= 0 ? '' : delay < 150 ? 'good' : delay < 400 ? 'note' : 'bad'; }
export function badge(delay) { return el('span', 'tag mono ' + tone(delay), delay > 0 ? delay + ' ms' : '未测 / 超时'); }
export function metric(name, value, toneClass = '') { return add(el('div', 'metric'), el('small', '', name), el('strong', toneClass, value)); }
export async function pending(control, task, label = '处理中…') {
  if (control.disabled) return;
  const original = control.textContent;
  control.disabled = true; control.textContent = label;
  try { return await task(); } finally { control.textContent = original; control.disabled = false; }
}
export function popup(node, show) {
  if (show) { node.hidden = false; if (node.showPopover && !node.matches(':popover-open')) node.showPopover(); }
  else if (node.hidePopover) { if (node.matches(':popover-open')) node.hidePopover(); }
  else node.hidden = true;
}
export function confirmAction(message) {
  const dialog = document.getElementById('confirmation');
  dialog.querySelector('p').textContent = message;
  return new Promise(resolve => {
    dialog.addEventListener('close', () => {
      const yes = dialog.returnValue === 'accept'; dialog.returnValue = ''; resolve(yes);
    }, { once: true });
    dialog.returnValue = '';
    dialog.showModal();
  });
}
export function brandMark() {
  const draw = (name, attributes) => {
    const part = document.createElementNS('http://www.w3.org/2000/svg', name);
    for (const [key, value] of Object.entries(attributes)) part.setAttribute(key, value);
    return part;
  };
  const svg = draw('svg', { viewBox: '0 0 36 36', focusable: 'false' });
  const gradient = add(draw('linearGradient', { id: 'brand-route-gradient', x1: '0%', y1: '0%', x2: '100%', y2: '100%' }),
    draw('stop', { offset: '0', class: 'brand-light' }), draw('stop', { offset: '1', class: 'brand-deep' }));
  return add(svg, add(draw('defs', {}), gradient),
    draw('rect', { x: '1', y: '1', width: '34', height: '34', rx: '10', fill: 'url(#brand-route-gradient)', stroke: '#fff', 'stroke-opacity': '.24' }),
    draw('path', { d: 'M18 7.8 26 11v5.7c0 5-3.2 8.8-8 11.5-4.8-2.7-8-6.5-8-11.5V11Z', fill: 'none', stroke: '#fff', 'stroke-width': '1.5', 'stroke-linejoin': 'round' }),
    draw('path', { d: 'M14.7 19.9 18 15.5l3.3 4.4', fill: 'none', stroke: '#fff', 'stroke-width': '1.15', 'stroke-linecap': 'round' }),
    ...[[18, 15.5], [14.7, 19.9], [21.3, 19.9]].map(([cx, cy]) => draw('circle', { cx, cy, r: '1.35', fill: '#fff' })));
}

export function icon(path) {
  const ns = 'http://www.w3.org/2000/svg';
  const svg = document.createElementNS(ns, 'svg'); svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('class', 'nav-icon'); svg.setAttribute('aria-hidden', 'true');
  const line = document.createElementNS(ns, 'path');
  line.setAttribute('d', path); line.setAttribute('fill', 'none'); line.setAttribute('stroke', 'currentColor');
  line.setAttribute('stroke-width', '1.65'); line.setAttribute('stroke-linecap', 'round'); line.setAttribute('stroke-linejoin', 'round');
  svg.append(line); return svg;
}
