// ============================================================
// GOMIES — pwa.js : icônes + manifest à l'épreuve du stockage
// base64. Les .png du dépôt sont du TEXTE base64 (le navigateur
// ne sait pas les afficher). On décode, on en fait des blob: URLs
// et on réécrit le manifest → la PWA reste installable dans les
// deux conventions (binaire ou base64). 100 % local.
// ============================================================

const ICONS = [
  { src: './assets/icon-192.png', sizes: '192x192' },
  { src: './assets/icon-512.png', sizes: '512x512' },
];

function isPng(u8) {
  return u8.length > 8 && u8[0] === 0x89 && u8[1] === 0x50 && u8[2] === 0x4E && u8[3] === 0x47;
}

function base64ToBytes(text) {
  const clean = text.replace(/[^A-Za-z0-9+/=]/g, '');
  const bin = atob(clean);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

async function toBlobUrl(src) {
  const res = await fetch(src, { cache: 'force-cache' });
  if (!res.ok) return null;
  const u8 = new Uint8Array(await res.arrayBuffer());
  const bytes = isPng(u8) ? u8 : base64ToBytes(new TextDecoder().decode(u8));
  if (!isPng(bytes)) return null;
  return URL.createObjectURL(new Blob([bytes], { type: 'image/png' }));
}

export async function fixPwaIcons() {
  const icons = [];
  for (const icon of ICONS) {
    let url = null;
    try { url = await toBlobUrl(icon.src); } catch (err) { url = null; }
    icons.push({ sizes: icon.sizes, url });
  }

  const big = icons.find((i) => i.sizes === '512x512' && i.url) || icons.find((i) => i.url);
  const touch = document.querySelector('link[rel="apple-touch-icon"]');
  if (touch && big) touch.href = big.url;

  const manifest = {
    name: 'GOMIES — Prototype',
    short_name: 'GOMIES',
    description: 'Duel de gelées dans le tube — prototype',
    lang: 'fr',
    dir: 'ltr',
    start_url: './',
    scope: './',
    display: 'standalone',
    orientation: 'portrait',
    background_color: '#2B2140',
    theme_color: '#2B2140',
    icons: icons.filter((i) => i.url).map((i) => ({
      src: i.url,
      sizes: i.sizes,
      type: 'image/png',
      purpose: i.sizes === '512x512' ? 'any maskable' : 'any',
    })),
  };
  if (!manifest.icons.length) return;
  const href = URL.createObjectURL(new Blob([JSON.stringify(manifest)], { type: 'application/manifest+json' }));
  const link = document.querySelector('link[rel="manifest"]');
  if (link) link.href = href;
}

fixPwaIcons();
