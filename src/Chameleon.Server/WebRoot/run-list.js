// Motion for the server-rendered run list: sliding highlight, edge fades, pop-in and arrow keys.
(() => {
  const root = document.currentScript.parentElement;
  const view = root.querySelector('[data-slot="run-list-viewport"]');
  const indicator = root.querySelector('[data-slot="run-list-indicator"]');
  const items = [...view.querySelectorAll('[data-slot="run-list-item"]')];
  const current = items.find(item => item.getAttribute('aria-current') === 'page') || null;
  const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  // Highlight: a spring towards the target link's box.
  const motion = { y: 0, h: 0, vy: 0, vh: 0 };
  let target = null, raf = 0, last = 0, placed = false;

  const write = () => {
    indicator.style.transform = `translate3d(0, ${motion.y.toFixed(2)}px, 0)`;
    indicator.style.height = `${motion.h.toFixed(2)}px`;
  };
  const snap = () => {
    motion.y = target.offsetTop;
    motion.h = target.offsetHeight;
    motion.vy = motion.vh = 0;
    write();
  };
  const frame = now => {
    raf = 0;
    if (!target) return;
    const dt = Math.min(0.05, (now - last) / 1000 || 0);
    last = now;
    const omega = 30, zeta = 0.78;
    const steps = Math.max(1, Math.ceil(dt * 240));
    const h = dt / steps;
    for (let i = 0; i < steps; i++) {
      motion.vy += (omega * omega * (target.offsetTop - motion.y) - 2 * zeta * omega * motion.vy) * h;
      motion.vh += (omega * omega * (target.offsetHeight - motion.h) - 2 * zeta * omega * motion.vh) * h;
      motion.y += motion.vy * h;
      motion.h += motion.vh * h;
    }
    const moving = Math.abs(target.offsetTop - motion.y) > 0.05 || Math.abs(motion.vy) + Math.abs(motion.vh) > 0.5;
    if (!moving) return snap();
    write();
    raf = requestAnimationFrame(frame);
  };
  const move = item => {
    target = item;
    indicator.style.opacity = item ? '1' : '0';
    if (!item) { placed = false; return; }
    if (reduced || !placed) { placed = true; return snap(); }
    if (!raf) { last = performance.now(); raf = requestAnimationFrame(frame); }
  };
  // With nothing hovered or focused, the highlight rests on the run being viewed.
  const rest = () => move(items.includes(document.activeElement) ? document.activeElement : current);

  items.forEach(item => {
    item.addEventListener('pointerenter', () => move(item));
    item.addEventListener('focus', () => move(item));
    item.addEventListener('blur', () => move(current));
  });
  view.addEventListener('pointerleave', rest);

  view.addEventListener('keydown', e => {
    if (e.altKey || e.ctrlKey || e.metaKey) return;
    const index = items.indexOf(document.activeElement);
    const next = { ArrowDown: index + 1, ArrowUp: index - 1, Home: 0, End: items.length - 1 }[e.key];
    if (next === undefined) return;
    e.preventDefault();
    items[Math.min(items.length - 1, Math.max(0, next))].focus();
  });

  // Edge fades: each side fades only when there is more to scroll that way.
  const fade = () => {
    const top = Math.min(56, Math.max(0, view.scrollTop));
    const bottom = Math.min(56, Math.max(0, view.scrollHeight - view.clientHeight - view.scrollTop));
    view.style.maskImage =
      `linear-gradient(to bottom, transparent, black ${top}px, black calc(100% - ${bottom}px), transparent)`;
  };

  // Pop-in: links mostly out of view wait above or below, and spring in as they scroll into it.
  const reveal = entrance => {
    if (reduced) return;
    let order = 0;
    items.forEach(item => {
      const start = item.offsetTop - view.scrollTop;
      const overlap = Math.min(view.clientHeight, start + item.offsetHeight) - Math.max(0, start);
      const state = overlap >= item.offsetHeight * 0.5 ? 'in'
        : start < view.clientHeight / 2 ? 'above' : 'below';
      if (item.dataset.state === state) return;
      item.style.transitionDelay = entrance && state === 'in' ? `${(order++ * 0.05).toFixed(2)}s` : '';
      item.dataset.state = state;
    });
  };

  view.addEventListener('scroll', () => { fade(); reveal(false); }, { passive: true });
  new ResizeObserver(() => { if (target) snap(); fade(); reveal(false); }).observe(view);

  // Items are only hidden from here on, so a script that fails leaves a normal list.
  if (!reduced) {
    items.forEach(item => { item.dataset.state = 'below'; });
    root.setAttribute('data-animated', '');
    void root.offsetHeight;
  }
  requestAnimationFrame(() => { reveal(true); fade(); move(current); });
})();
