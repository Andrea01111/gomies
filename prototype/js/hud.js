// ============================================================
// GOMIES — hud.js : bindings DOM, timer, scores, échelles
// d'évolution, HP, énergie, sorts, annonces, popups de points,
// joystick flottant, overlays, diag.
// Toute l'UI est en FRANÇAIS.
// ============================================================
import { CFG, TIERS } from './config.js';
import { clamp, fmtTime } from './utils.js';

const $ = (id) => document.getElementById(id);

export class Hud {
  constructor(cbs = {}) {
    this.cbs = cbs;
    this.el = {
      frame: $('frame'), timerPill: $('timerPill'), timer: $('timer'), timerSub: $('timerSub'),
      scoreYou: $('scoreYou'), scoreAI: $('scoreAI'),
      ladderYou: $('ladderYou'), ladderAI: $('ladderAI'),
      pipsYou: $('pipsYou'), pipsAI: $('pipsAI'),
      hpWrap: $('hpWrap'), hpFill: $('hpFill'),
      energyFill: $('energyFill'), energyTxt: $('energyTxt'),
      pip: $('pip'), annWrap: $('annWrap'), ui: $('ui'),
      joy: $('joy'), joyKnob: $('joyKnob'),
      menu: $('menu'), end: $('end'), endTitle: $('endTitle'), endStats: $('endStats'),
      pauseOv: $('pauseOv'), fadeVeil: $('fadeVeil'), diag: $('diag'),
      spells: [$('sp1'), $('sp2'), $('sp3'), $('sp4')],
      pauseBtn: $('pauseBtn'), muteBtn: $('muteBtn'), fsBtn: $('fsBtn'),
    };
    this.ownerColors = { you: '#35E0FF', ai: '#FF6FB5' };
    this._ladders = { you: this._buildLadder(this.el.ladderYou), ai: this._buildLadder(this.el.ladderAI) };
    this._pips = { you: this._buildPips(this.el.pipsYou), ai: this._buildPips(this.el.pipsAI) };
    this._lastDrops = { you: -1, ai: -1 };
    this._lastScore = { you: -1, ai: -1 };
    this._lastTimer = '';
    this._lastEnergy = -1;
    this._annCount = 0;
    this._lastHpFlash = 0;

    this._bindButtons();
    this.el.pip.classList.remove('show');
    this.el.hpWrap.classList.remove('show');
  }

  _buildLadder(root) {
    root.innerHTML = '';
    const dots = [];
    // tailles croissantes pour les TIERS.length paliers (7 en v0.2)
    const n = TIERS.length;
    const sizes = [];
    for (let i = 0; i < n; i++) sizes.push(Math.round(8 + (i / Math.max(1, n - 1)) * 13));
    for (let i = 0; i < n; i++) {
      const lad = document.createElement('div');
      lad.className = 'lad';
      const dot = document.createElement('div');
      dot.className = 'ladDot';
      dot.style.width = sizes[i] + 'px';
      dot.style.height = sizes[i] + 'px';
      const count = document.createElement('div');
      count.className = 'ladCount';
      lad.appendChild(dot); lad.appendChild(count);
      root.appendChild(lad);
      dots.push({ dot, count });
    }
    return dots;
  }

  // pips de lâchers restants (max = CFG.match.fallsPerPlayer)
  _buildPips(root) {
    if (!root) return [];
    root.innerHTML = '';
    const pips = [];
    for (let i = 0; i < CFG.match.fallsPerPlayer; i++) {
      const d = document.createElement('div');
      d.className = 'pip';
      root.appendChild(d);
      pips.push(d);
    }
    return pips;
  }

  _updatePips(owner, left) {
    if (this._lastDrops[owner] === left) return;
    this._lastDrops[owner] = left;
    const pips = this._pips[owner] || [];
    for (let i = 0; i < pips.length; i++) pips[i].classList.toggle('used', i >= left);
  }

  _bindButtons() {
    const c = this.cbs;
    $('playBtn')?.addEventListener('click', () => c.onPlay?.());
    $('againBtn')?.addEventListener('click', () => c.onAgain?.());
    $('menuBtn')?.addEventListener('click', () => c.onMenu?.());
    $('resumeBtn')?.addEventListener('click', () => c.onResume?.());
    $('quitBtn')?.addEventListener('click', () => c.onQuit?.());
    this.el.pauseBtn?.addEventListener('click', () => c.onPauseToggle?.());
    this.el.muteBtn?.addEventListener('click', () => c.onMuteToggle?.());
    // plein écran (bouton ⛶ — utile mobile/itch)
    this.el.fsBtn?.addEventListener('click', () => {
      const el = document.documentElement;
      if (document.fullscreenElement) document.exitFullscreen?.();
      else (el.requestFullscreen || el.webkitRequestFullscreen)?.call(el);
    });
    this.el.spells.forEach((btn, i) => {
      btn.addEventListener('click', (e) => { e.preventDefault(); c.onSpell?.(i); });
      btn.addEventListener('pointerdown', (e) => e.stopPropagation());
    });
  }

  // ---------- update par frame ----------
  // st = { phase, timeLeft, overtime, scores:{you,ai}, energy,
  //        hp:{on,frac}, falling, ladders:{you:[..],ai:[..]},
  //        best:{you,ai}, spellsOk:[bool x4], spellAffordable:[bool x4] }
  update(dt, st) {
    // timer
    let tText;
    if (st.phase === 'COUNTDOWN') tText = fmtTime(CFG.match.duration);
    else if (st.overtime) tText = 'OT';
    else tText = fmtTime(st.timeLeft);
    if (tText !== this._lastTimer) {
      this._lastTimer = tText;
      this.el.timer.textContent = tText;
      this.el.timerPill.classList.toggle('urgent', !st.overtime && st.timeLeft < 30 && st.phase === 'PLAYING');
      this.el.timerPill.classList.toggle('ot', !!st.overtime);
      this.el.timerSub.textContent = st.overtime ? 'PROLONGATION' : 'DUEL IA';
    }

    // scores
    if (st.scores.you !== this._lastScore.you) {
      this._lastScore.you = st.scores.you;
      this.el.scoreYou.textContent = st.scores.you;
    }
    if (st.scores.ai !== this._lastScore.ai) {
      this._lastScore.ai = st.scores.ai;
      this.el.scoreAI.textContent = st.scores.ai;
    }

    // échelles d'évolution
    this._updateLadder('you', st.ladders.you, st.best.you);
    this._updateLadder('ai', st.ladders.ai, st.best.ai);

    // pips de chutes restantes
    if (st.drops) {
      this._updatePips('you', st.drops.you);
      this._updatePips('ai', st.drops.ai);
      const outY = st.drops.youOut, outA = st.drops.aiOut;
      this.el.pipsYou?.classList.toggle('out', outY);
      this.el.pipsAI?.classList.toggle('out', outA);
    }

    // HP en chute
    const showHp = !!st.hp.on;
    this.el.hpWrap.classList.toggle('show', showHp);
    if (showHp) {
      this.el.hpFill.style.width = (clamp(st.hp.frac, 0, 1) * 100).toFixed(1) + '%';
      this.el.hpFill.classList.toggle('low', st.hp.frac < 0.36);
    }

    // énergie
    const e = Math.round(st.energy);
    if (e !== this._lastEnergy) {
      this._lastEnergy = e;
      this.el.energyFill.style.width = (clamp(st.energy / CFG.energy.max, 0, 1) * 100) + '%';
      this.el.energyTxt.textContent = e;
    }

    // boutons de sorts
    for (let i = 0; i < 4; i++) {
      const ok = st.spellsOk[i] && st.spellAffordable[i];
      this.el.spells[i].classList.toggle('off', !ok);
    }
  }

  _updateLadder(owner, counts, best) {
    const dots = this._ladders[owner];
    for (let i = 0; i < dots.length; i++) {
      const n = counts[i] || 0;
      const d = dots[i];
      d.dot.classList.toggle('on', n > 0);
      d.dot.classList.toggle('best', i === best && n > 0);
      d.dot.style.background = n > 0 ? this.ownerColors[owner] : '';
      const txt = n > 1 ? '×' + n : '';
      if (d.count.textContent !== txt) d.count.textContent = txt;
    }
  }

  // ---------- annonces ----------
  announce(text, cls = 'big', sub = '') {
    const wrap = this.el.annWrap;
    while (wrap.children.length >= 4) wrap.removeChild(wrap.firstChild);
    const div = document.createElement('div');
    div.className = 'ann ' + cls;
    div.textContent = text;
    if (sub) {
      const s = document.createElement('span');
      s.className = 'sub';
      s.textContent = sub;
      div.appendChild(s);
    }
    wrap.appendChild(div);
    setTimeout(() => { div.remove(); }, 1200);
  }

  // ---------- popups de points ----------
  popupAt(worldPos, cam, text, color = '#FFC93C') {
    const v = worldPos.clone();
    v.project(cam);
    if (v.z > 1 || v.z < -1) return;
    const w = this.el.ui.clientWidth, h = this.el.ui.clientHeight;
    const x = (v.x * 0.5 + 0.5) * w;
    const y = (-v.y * 0.5 + 0.5) * h;
    if (x < -30 || x > w + 30 || y < -30 || y > h + 30) return;
    this.popupXY(x, y, text, color);
  }

  popupXY(x, y, text, color = '#FFC93C') {
    const ui = this.el.ui;
    const div = document.createElement('div');
    div.className = 'pop';
    div.textContent = text;
    div.style.left = x + 'px';
    div.style.top = y + 'px';
    div.style.color = color;
    ui.appendChild(div);
    while (ui.querySelectorAll('.pop').length > 14) {
      ui.querySelector('.pop').remove();
    }
    setTimeout(() => div.remove(), 1050);
  }

  // ---------- flash ----------
  setSpellFlash(i) {
    const b = this.el.spells[i];
    b.classList.remove('flash');
    void b.offsetWidth; // reflow pour relancer l'animation
    b.classList.add('flash');
  }

  hitFlash() {
    const now = performance.now();
    if (now - this._lastHpFlash < 250) return;
    this._lastHpFlash = now;
    const w = this.el.hpWrap;
    w.style.transition = 'none';
    w.style.transform = 'translateX(-50%) scale(1.18)';
    setTimeout(() => {
      w.style.transition = 'transform .18s';
      w.style.transform = 'translateX(-50%) scale(1)';
    }, 70);
  }

  // ---------- joystick ----------
  setJoy(show, x = 0, y = 0, dx = 0, dy = 0) {
    const j = this.el.joy;
    if (!show) { j.style.display = 'none'; return; }
    j.style.display = 'block';
    j.style.left = (x - 60) + 'px';
    j.style.top = (y - 60) + 'px';
    this.el.joyKnob.style.transform = `translate(calc(-50% + ${dx}px), calc(-50% + ${dy}px))`;
  }

  // ---------- overlays ----------
  showMenu() { this.el.menu.classList.remove('hidden'); this.el.end.classList.add('hidden'); this.el.pauseOv.classList.add('hidden'); this.el.pip.classList.remove('show'); }
  hideMenu() { this.el.menu.classList.add('hidden'); }
  showPause() { this.el.pauseOv.classList.remove('hidden'); }
  hidePause() { this.el.pauseOv.classList.add('hidden'); }
  showPip() { this.el.pip.classList.add('show'); }
  hidePip() { this.el.pip.classList.remove('show'); }

  showEnd(win, reason, statsHtml) {
    this.el.endTitle.textContent = win ? 'VICTOIRE !' : 'DÉFAITE';
    this.el.endTitle.className = win ? 'win' : 'lose';
    this.el.endStats.innerHTML = statsHtml;
    this.el.end.classList.remove('hidden');
    this.el.pip.classList.remove('show');
  }
  hideEnd() { this.el.end.classList.add('hidden'); }

  veilFlash() {
    const v = this.el.fadeVeil;
    v.style.opacity = '1';
    setTimeout(() => { v.style.opacity = '0'; }, 90);
  }

  clearTransient() {
    this.el.annWrap.innerHTML = '';
    this.el.ui.querySelectorAll('.pop').forEach(p => p.remove());
  }

  setMuteIcon(muted) {
    this.el.muteBtn.textContent = muted ? '🔇' : '🔊';
  }

  // ---------- diag ----------
  diag(msg) {
    const d = this.el.diag;
    d.style.display = 'block';
    d.textContent = (d.textContent ? d.textContent + '\n' : '') + msg;
  }
  toggleDiag() {
    const d = this.el.diag;
    if (d.style.display === 'block') d.style.display = 'none';
    else d.style.display = 'block';
  }
}
