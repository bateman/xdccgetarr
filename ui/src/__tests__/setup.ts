// What index.html and a browser give the app and jsdom does not: the portal the
// modals render into (Components/Modal/Modal.tsx looks it up once, at import),
// and a ResizeObserver for the toolbar's overflow manager (sizes are 0 here, it
// never reports a change)
const portal = document.createElement('div');
portal.id = 'portal-root';
document.body.appendChild(portal);

window.ResizeObserver ??= class {
  observe() {}
  unobserve() {}
  disconnect() {}
};
