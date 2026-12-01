import { formatBytes } from '../js/ui.js';

export function createSparkline(canvas, label) {
  const ctx = canvas.getContext('2d');
  const points = Array.from({ length: 42 }, () => [0, 0]);
  const duration = matchMedia('(prefers-reduced-motion: reduce)').matches ? 0 : 180;
  let frame = 0, hover = -1, start = performance.now(), scale = 1024;
  const formatter = n => formatBytes(n) + '/s';
  const resize = new ResizeObserver(() => draw(performance.now()));
  resize.observe(canvas);
  function draw(now) {
    cancelAnimationFrame(frame);
    const width = canvas.clientWidth, height = canvas.clientHeight;
    if (!width || !height || !canvas.isConnected) return;
    const dpr = Math.min(devicePixelRatio || 1, 3);
    const pixelsWide = Math.round(width * dpr), pixelsHigh = Math.round(height * dpr);
    if (canvas.width !== pixelsWide || canvas.height !== pixelsHigh) { canvas.width = pixelsWide; canvas.height = pixelsHigh; }
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0); ctx.clearRect(0, 0, width, height);
    const computed = getComputedStyle(canvas);
    // getPropertyValue of a custom property can still be "light-dark(...)";
    // Canvas gradients need a concrete color and throw on unsupported values.
    const dark = document.documentElement.dataset.scheme === 'dark';
    const color = (lightToken, darkToken) => computed.getPropertyValue(dark ? darkToken : lightToken).trim();
    const gradientColor = (hue, amount) => 'color-mix(in srgb, ' + hue + ', transparent ' + amount + '%)';
    const target = Math.max(1024, ...points.flat()) * 1.18;
    const t = duration ? Math.min(1, (now - start) / duration) : 1;
    scale += (target - scale) * (.12 + t * .16);
    const x0 = 63, y0 = 13, graphWidth = Math.max(1, width - x0 - 11), graphHeight = height - 32;
    ctx.strokeStyle = color('--ll', '--ld'); ctx.fillStyle = color('--ml', '--md'); ctx.font = '11px Consolas';
    for (let row = 0; row <= 3; row++) {
      const y = y0 + row * graphHeight / 3;
      ctx.save(); ctx.globalAlpha = .64; ctx.setLineDash([3, 4]);
      ctx.beginPath(); ctx.moveTo(x0, y); ctx.lineTo(width - 9, y); ctx.stroke();
      ctx.restore();
      ctx.fillText(formatBytes(scale * (1 - row / 3)), 2, y + 3);
    }
    function position(i, series) {
      return [x0 + i * graphWidth / (points.length - 1), y0 + graphHeight - graphHeight * points[i][series] / scale];
    }
    function path(series) {
      const first = position(0, series); ctx.beginPath(); ctx.moveTo(...first);
      for (let i = 1; i < points.length; i++) {
        const [x0, y0] = position(i - 1, series), [x, y] = position(i, series);
        const mid = (x0 + x) / 2;
        ctx.bezierCurveTo(mid, y0, mid, y, x, y);
      }
    }
    const seriesColors = [['--al', '--ad'], ['--gl', '--gd']];
    for (const [series, pair] of seriesColors.entries()) {
      const hue = color(...pair);
      path(series); ctx.lineTo(width - 11, y0 + graphHeight); ctx.lineTo(x0, y0 + graphHeight); ctx.closePath();
      const gradient = ctx.createLinearGradient(0, y0, 0, height);
      gradient.addColorStop(0, hue);
      try { gradient.addColorStop(1, gradientColor(hue, 100)); } catch { gradient.addColorStop(1, 'transparent'); }
      ctx.save(); ctx.globalAlpha = .16; ctx.fillStyle = gradient; ctx.fill(); ctx.restore();
      path(series); ctx.lineWidth = 2; ctx.strokeStyle = hue; ctx.stroke(); ctx.lineWidth = 1;
    }
    if (hover >= 0) {
      const [x] = position(hover, 0); ctx.strokeStyle = color('--ml', '--md');
      ctx.save(); ctx.globalAlpha = .58; ctx.setLineDash([2, 4]);
      ctx.beginPath(); ctx.moveTo(x, y0); ctx.lineTo(x, height - 18); ctx.stroke();
      ctx.restore();
      for (const [series, pair] of seriesColors.entries()) {
        const [px, py] = position(hover, series);
        ctx.fillStyle = color(...pair); ctx.strokeStyle = color('--sl', '--sd'); ctx.lineWidth = 2;
        ctx.beginPath(); ctx.arc(px, py, 4.5, 0, 2 * Math.PI); ctx.fill(); ctx.stroke();
      }
      label.textContent = '↓ ' + formatter(points[hover][0]) + '  ·  ↑ ' + formatter(points[hover][1]);
    } else label.textContent = '最近 ' + points.length + ' 个采样 · 当前 ' + formatter(points.at(-1)[0]) + ' / ' + formatter(points.at(-1)[1]);
    if (t < 1) frame = requestAnimationFrame(draw);
  }
  canvas.addEventListener('pointermove', event => {
    hover = Math.max(0, Math.min(points.length - 1, Math.round((event.offsetX - 63) / (canvas.clientWidth - 74) * (points.length - 1))));
    draw(performance.now());
  });
  canvas.addEventListener('pointerleave', () => { hover = -1; draw(performance.now()); });
  return {
    seedPreview() {
      for (let i = 0; i < points.length; i++) points[i] = [
        440000 + 170000 * Math.sin(i * .51) + 48000 * Math.cos(i * 1.9),
        50000 + 20000 * Math.cos(i * .64) + 9000 * Math.sin(i * 1.7),
      ];
      scale = 760000; draw(performance.now());
    },
    record(down, up) {
      points.shift(); points.push([Math.max(0, Number(down) || 0), Math.max(0, Number(up) || 0)]);
      start = performance.now(); cancelAnimationFrame(frame); frame = requestAnimationFrame(draw);
    },
    refresh() { draw(performance.now()); },
    dispose() { cancelAnimationFrame(frame); resize.disconnect(); },
  };
}
