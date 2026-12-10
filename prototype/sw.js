// ============================================================
// GOMIES — sw.js : service worker MINIMAL (PWA installable).
// Stratégie network-first : toujours frais quand le serveur
// répond, cache en secours hors-ligne (installable en app).
// Aucun build, aucune dépendance — incrémenter VERSION à chaque
// livraison pour invalider le cache.
// ============================================================
const VERSION = 'gomies-v4';
const CACHE = VERSION + '-cache';

// NB : pas de skipWaiting()/clients.claim() volontairement — le SW
// ne contrôle la page qu'à la NAVIGATION SUIVANTE (comportement PWA
// standard). Contrôler la page en cours (claim) casse la compositing
// du canvas WebGL dans Chrome headless (capture noire).
self.addEventListener('install', (e) => {
  e.waitUntil(caches.open(CACHE));
});

self.addEventListener('activate', (e) => {
  e.waitUntil((async () => {
    const keys = await caches.keys();
    for (const k of keys) if (k !== CACHE) await caches.delete(k);
  })());
});

self.addEventListener('fetch', (e) => {
  const req = e.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  if (url.origin !== location.origin) return;
  // les balises de test auto restent en direct (jamais cachées)
  if (url.search.includes('__beacon')) return;
  e.respondWith((async () => {
    try {
      const fresh = await fetch(req);
      if (fresh && fresh.ok) {
        const cache = await caches.open(CACHE);
        cache.put(req, fresh.clone());
      }
      return fresh;
    } catch (err) {
      const cached = await caches.match(req, { ignoreSearch: true });
      if (cached) return cached;
      throw err;
    }
  })());
});
