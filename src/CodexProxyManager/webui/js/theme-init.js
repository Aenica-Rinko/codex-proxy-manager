// Synchronous and same-origin: no inline script or remote font is needed.
(() => {
  const meta = document.querySelector('meta[name="color-scheme"]');
  const media = matchMedia('(prefers-color-scheme: dark)');
  const defaults = { mode: 'system', preset: 'obsidian', density: 'comfortable', nodeView: 'list' };
  const allowed = {
    mode: ['system', 'dark', 'light'], preset: ['obsidian', 'emerald', 'nordic', 'paper'],
    density: ['comfortable', 'compact'], nodeView: ['cards', 'list'],
  };
  let preferences = defaults;
  function apply(next) {
    preferences = Object.fromEntries(Object.entries(defaults).map(([key, fallback]) =>
      [key, allowed[key].includes(next?.[key]) ? next[key] : fallback]));
    const light = preferences.mode === 'system' ? !media.matches : preferences.mode === 'light';
    meta.content = light ? 'light' : 'dark';
    Object.assign(document.documentElement.dataset, { preset: preferences.preset, density: preferences.density, scheme: meta.content });
    return light;
  }
  function initial() {
    try { return JSON.parse(localStorage.getItem('appearance')); } catch { return null; }
  }
  apply(initial());
  if (media.addEventListener) media.addEventListener('change', () => window.dispatchEvent(new CustomEvent('appearance:system', { detail: apply(preferences) })));
  else media.addListener(() => window.dispatchEvent(new CustomEvent('appearance:system', { detail: apply(preferences) })));
  window.appearance = {
    apply(next) {
      const light = apply(next);
      try { localStorage.setItem('appearance', JSON.stringify(preferences)); } catch { /* policy can disable storage */ }
      return light;
    },
  };
})();
