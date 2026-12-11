// ============================================================
// GOMIES — meta/index.js : point d'entrée de la méta-progression.
// Branché au jeu par deux points de contact minimes dans main.js :
//   - window.__gomiesMeta.withSpell(owner, slot, fn) : applique le
//     niveau de la carte de sort (joueur) ou de la ligue (IA)
//   - événement 'gomies:matchEnd' émis par _finishEnd()
// Le hub recouvre le menu d'origine (#menu) tant qu'il est affiché.
// ============================================================
import { CFG } from '../config.js';
import { CARDS } from './catalog.js';
import { spellMultiplier } from './rules.js';
import { MetaStore, LocalAdapter } from './store.js';
import { GomiePreview } from './preview.js';
import { MetaUI } from './ui.js';

const store = new MetaStore(new LocalAdapter());

// Multiplie les paramètres CFG.spells du sort le temps du lancement
// (tous sont lus de façon synchrone au cast), puis restaure.
function withSpell(owner, slot, fn) {
  const card = CARDS.find(c => c.slot === slot);
  if (!card || !store.profile) return fn();
  const lv = owner === 'you' ? store.cardLevel(card.id) : store.league().aiLevel;
  const k = spellMultiplier(lv);
  const saved = card.boost.map(key => CFG.spells[key]);
  card.boost.forEach(key => { CFG.spells[key] *= k; });
  try { return fn(); } finally { card.boost.forEach((key, i) => { CFG.spells[key] = saved[i]; }); }
}

window.__gomiesMeta = { store, withSpell };

async function boot() {
  // attend le jeu (assets GLB chargés) pour le Gomie 3D de vitrine
  while (!window.__gomiesApp) await new Promise(r => setTimeout(r, 100));
  await store.init();
  const menu = document.getElementById('menu');
  const end = document.getElementById('end');
  // vitrine 3D facultative : sans WebGL, les écrans restent utilisables
  let preview;
  try { preview = new GomiePreview(window.__gomiesAssets); }
  catch (err) {
    console.warn('[meta] vitrine 3D indisponible : ' + (err?.message || err));
    preview = { setLook() {}, mount() {}, stop() {} };
  }
  let helpOpen = false;
  const ui = new MetaUI(store, preview, {
    onPlay: () => document.getElementById('playBtn').click(),
    onHelp: () => { helpOpen = true; ui.setVisible(false); },
  });
  window.__gomiesMeta.ui = ui;

  // bouton retour vers le hub depuis l'écran des règles
  const back = document.createElement('button');
  back.className = 'btn ghost'; back.textContent = '← RETOUR';
  back.addEventListener('click', () => { helpOpen = false; sync(); });
  menu.appendChild(back);

  // Le hub suit la visibilité du menu d'origine (MENU, QUITTER, fin → MENU)
  const sync = () => {
    const menuOn = !menu.classList.contains('hidden');
    if (!menuOn) helpOpen = false;
    ui.setVisible(menuOn && !helpOpen);
    if (end.classList.contains('hidden')) end.querySelector('#metaRewards')?.remove();
  };
  new MutationObserver(sync).observe(menu, { attributes: true, attributeFilter: ['class'] });
  new MutationObserver(sync).observe(end, { attributes: true, attributeFilter: ['class'] });
  sync();

  window.addEventListener('gomies:matchEnd', async (e) => {
    try {
      const res = await store.act('reportMatch', { result: e.detail });
      if (!res.error) ui.showRewards(end, res);
      if (res.warning || res.error) ui.toast(res.warning || res.error, true);
    } catch (err) {
      console.warn('[meta] récompenses non enregistrées : ' + (err?.message || err));
    }
  });
}

boot().catch(err => console.error('[meta] ' + (err?.stack || err)));
