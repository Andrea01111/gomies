// ============================================================
// GOMIES — test des commandes de chute + prise « ATTRAPER ».
// Usage : (cd prototype && python3 -m http.server 8123) puis
//   node prototype/tools/test_fall_controls.cjs [url]
// Émule un téléphone (390×844, tactile) et vérifie :
//   tap = saut · slide ↔ = cap du Gomie + caméra · slide ↕ = caméra seule ·
//   le corps s'aligne sur le cap · pas de rotation libre sans contact ·
//   squash borné · prise 5 s max sans fusion · draw calls < 200.
// ============================================================
const { chromium } = require('playwright');
const URL = process.argv[2] || 'http://localhost:8123/';

(async () => {
  const browser = await chromium.launch({ args: ['--use-gl=swiftshader', '--enable-unsafe-swiftshader'] });
  const page = await browser.newPage({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true });
  const errs = [];
  page.on('pageerror', (e) => errs.push(String(e)));
  page.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
  await page.goto(URL);
  await page.waitForFunction(() => window.__gomiesBootOk, null, { timeout: 60000 });
  await page.evaluate(() => window.__gomiesApp.newMatch());
  await page.waitForFunction(() => {
    const a = window.__gomiesApp;
    return a.state === 'PLAYING' && a.drivers.you.falling && a.drivers.you.body;
  }, null, { timeout: 90000 });

  const res = [];
  const ok = (c, name) => { res.push([c ? 'OK' : 'FAIL', name]); };

  // pointeurs tactiles synthétiques sur le canvas
  const touch = (id, type, x, y) => page.evaluate(([id, type, x, y]) => {
    const app = window.__gomiesApp;
    const r = app.frameEl.getBoundingClientRect();
    const ev = new PointerEvent(type, {
      pointerId: id, pointerType: 'touch', clientX: r.left + x, clientY: r.top + y, bubbles: true,
    });
    (type === 'pointerdown' ? app.canvas : window).dispatchEvent(ev);
  }, [id, type, x, y]);
  const slide = async (id, x0, y0, dx, dy, steps = 8) => {
    await touch(id, 'pointerdown', x0, y0);
    for (let i = 1; i <= steps; i++) await touch(id, 'pointermove', x0 + dx * i / steps, y0 + dy * i / steps);
    await touch(id, 'pointerup', x0 + dx, y0 + dy);
  };
  const st = () => page.evaluate(() => {
    const a = window.__gomiesApp, d = a.drivers.you;
    return {
      heading: a.controls.heading, pitch: a.controls.camPitch, falling: d.falling,
      jumpCd: d.jumpCd, vy: d.body ? d.body.vel.y : 0,
    };
  });

  // 1) TAP = saut (on attend une chute en cours : une fusion en vol au
  //    départ peut retarder le prochain lâcher)
  await page.waitForFunction(() => {
    const d = window.__gomiesApp.drivers.you;
    return d.falling && d.body && d.jumpCd <= 0;
  }, null, { timeout: 60000 });
  let s0, s1;
  for (let k = 0; k < 4; k++) {
    // la fusion en vol des deux chuteurs peut couper la chute : on réessaie
    await page.waitForFunction(() => {
      const d = window.__gomiesApp.drivers.you;
      return d.falling && d.body && d.jumpCd <= 0;
    }, null, { timeout: 60000 });
    s0 = await st();
    await touch(1, 'pointerdown', 200, 500);
    await touch(1, 'pointerup', 200, 500);
    s1 = await st();
    if (s1.falling) break;
    await page.waitForTimeout(400);
  }
  ok(s1.jumpCd > 0, `tap = saut (jumpCd ${s1.jumpCd.toFixed(2)}, vy ${s1.vy.toFixed(1)})`);

  // 2) SLIDE HORIZONTAL = cap, la caméra verticale ne bouge pas
  s0 = await st();
  await slide(2, 120, 500, 100, 6);
  s1 = await st();
  const dh = s1.heading - s0.heading;
  ok(dh < -0.8 && dh > -1.4 && Math.abs(s1.pitch - s0.pitch) < 1e-6,
    `slide → : le Gomie tourne à droite (Δcap ${dh.toFixed(2)} rad), pitch inchangé`);

  // 3) SLIDE VERTICAL = caméra seule
  s0 = await st();
  await slide(3, 200, 400, 5, 90);
  s1 = await st();
  ok(Math.abs(s1.heading - s0.heading) < 1e-6 && s1.pitch > s0.pitch + 0.2,
    `slide ↓ : caméra seule (Δpitch ${(s1.pitch - s0.pitch).toFixed(2)}, cap inchangé)`);

  // 4) corps aligné sur le cap + caméra derrière (sans contact)
  const align = await page.evaluate(async () => {
    const a = window.__gomiesApp, d = a.drivers.you;
    const wait = (ms) => new Promise((r) => setTimeout(r, ms));
    const t0 = a.sim.time;
    // attend ~1.2 s de jeu
    for (let i = 0; i < 200 && a.sim.time - t0 < 1.2; i++) await wait(50);
    if (!d.body) return null;
    const q = d.body.quat;
    // +Z local tourné par q
    const x = 2 * (q.x * q.z + q.w * q.y), z = 1 - 2 * (q.x * q.x + q.y * q.y);
    const yaw = Math.atan2(x, z);
    let err = (d.heading + Math.PI - yaw) % (Math.PI * 2);
    if (err > Math.PI) err -= Math.PI * 2;
    if (err < -Math.PI) err += Math.PI * 2;
    const cam = a.cam.position, b = d.body.pos;
    const camDir = Math.atan2(cam.x - b.x, cam.z - b.z);
    let cerr = (d.heading - camDir) % (Math.PI * 2);
    if (cerr > Math.PI) cerr -= Math.PI * 2;
    if (cerr < -Math.PI) cerr += Math.PI * 2;
    return { err, hit: d._hitT, cerr };
  });
  if (align) {
    ok(Math.abs(align.err) < 0.35 || align.hit > 0, `corps aligné sur le cap (écart ${align.err.toFixed(2)} rad)`);
    ok(Math.abs(align.cerr) < 0.5, `caméra derrière le Gomie (écart ${align.cerr.toFixed(2)} rad)`);
  } else res.push(['SKIP', 'alignement (atterri)']);

  // 5) pas de rotation libre sans contact : loin de tout contact (> 1 s),
  //    il reste DEBOUT (inclinaison faible ; le petit |ω| restant est le
  //    redressement après le dernier choc, pas une culbute)
  const spin = await page.evaluate(async () => {
    const a = window.__gomiesApp, d = a.drivers.you;
    const wait = (ms) => new Promise((r) => setTimeout(r, ms));
    let maxTilt = 0, maxW = 0, n = 0;
    for (let i = 0; i < 40; i++) {
      await wait(60);
      if (!d.body || d._sinceContact < 1 || d._plat || d.diveT > 0) continue;
      const w = d.body.angvel, q = d.body.quat;
      const upY = 1 - 2 * (q.x * q.x + q.z * q.z);
      maxTilt = Math.max(maxTilt, Math.acos(Math.min(1, upY)) * 180 / Math.PI);
      maxW = Math.max(maxW, Math.hypot(w.x, w.z));
      n++;
    }
    return { maxTilt, maxW, n };
  });
  ok(spin.n === 0 || (spin.maxTilt < 12 && spin.maxW < 2),
    `aucune culbute sans contact (inclinaison max ${spin.maxTilt.toFixed(1)}°, |ω_xz| ${spin.maxW.toFixed(2)} rad/s, ${spin.n} échantillons)`);

  // 6) squash borné (squishy « ni trop fort ni trop faible »)
  const sq = await page.evaluate(async () => {
    const v = window.__gomiesApp.drivers.you.view;
    if (!v) return null;
    // intégration déterministe à 60 Hz (le rendu headless est trop lent)
    const sq = { y: v.sq.y, v: v.sq.v };
    v.sq.y = 1; v.sq.v = 0;
    v.squashKick(3);
    let mn = 2;
    for (let i = 0; i < 60; i++) { v.tick(1 / 60, { mode: 'fall' }); mn = Math.min(mn, v.squash.scale.y / v.r); }
    v.sq.y = sq.y; v.sq.v = sq.v;
    return mn;
  });
  if (sq !== null) ok(sq >= 0.55 && sq < 0.8, `squash d'un gros choc borné (min ${sq.toFixed(2)})`);

  // 7) ATTRAPER : on rapproche l'IA, bouton ✊, prise ≤ 5 s, pas de fusion
  const grab = await page.evaluate(async () => {
    const a = window.__gomiesApp, G = a.grab;
    const wait = (ms) => new Promise((r) => setTimeout(r, ms));
    for (let i = 0; i < 400; i++) {
      if (a.drivers.you.falling && a.drivers.ai.falling && a.drivers.you.body && a.drivers.ai.body) break;
      await wait(100);
    }
    const Y = a.drivers.you, A = a.drivers.ai;
    if (!Y.body || !A.body) return { skip: true };
    G.cd.you = 0; G.cd.ai = 9;               // l'IA n'attrape pas en premier
    const p = Y.body.pos;
    A.body.setPos(p.x + 2.2, p.y, p.z);
    A.body.setVel(Y.body.vel.x, Y.body.vel.y, Y.body.vel.z);
    await wait(30);
    const status = G.status('you');
    const btn = document.getElementById('grabBtn');
    const ready = btn.classList.contains('ready');
    btn.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, pointerType: 'touch' }));
    const started = !!G.cur && G.cur.by === 'you';
    let maxT = 0, maxD = 0, fused = false;
    const t0 = a.sim.time;
    while (G.cur && a.sim.time - t0 < 9) {
      maxT = Math.max(maxT, G.cur.t);
      maxD = Math.max(maxD, G.distance());
      if (Y._fused || A._fused) fused = true;
      await wait(50);
    }
    return { status, ready, started, maxT, maxD, fused, left: !G.cur, reason: G.lastReason };
  });
  if (grab.skip) res.push(['SKIP', 'prise (pas de double chute)']);
  else {
    ok(grab.status === 'ready' && grab.ready, `bouton ✊ prêt quand l'adversaire est proche (${grab.status})`);
    ok(grab.started, 'appui ✊ = prise');
    ok(grab.left && grab.maxT <= 5.05, `prise relâchée à ≤ 5 s (t max ${grab.maxT.toFixed(2)} s)`);
    ok(!grab.fused, 'pas de fusion pendant la prise');
    // si une éjection anti-blocage les sépare, la prise doit CASSER
    ok(grab.maxD < 4.5 || grab.reason === 'lost',
      `l'adversaire reste agrippé (distance max ${grab.maxD.toFixed(2)}, fin : ${grab.reason})`);
  }

  // 8) perf
  const draws = await page.evaluate(() => window.__gomiesApp._mainDraws || 0);
  ok(draws > 0 && draws < 200, `draw calls < 200 (${draws})`);
  ok(errs.length === 0, 'aucune erreur console' + (errs.length ? ' : ' + errs[0] : ''));

  await page.screenshot({ path: process.env.SHOT || '/tmp/fall_controls.png' });
  for (const [k, n] of res) console.log(k.padEnd(4), n);
  const fails = res.filter((r) => r[0] === 'FAIL').length;
  console.log(fails ? `\n${fails} échec(s)` : '\nTOUT OK');
  await browser.close();
  process.exit(fails ? 1 : 0);
})();
