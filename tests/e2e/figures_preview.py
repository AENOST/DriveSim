"""Picture sheet of every figure in figures.js, for whoever is drawing them (Visual lane) to look at.
Not a test - it never fails on looks; tests/e2e/figures.py checks the contract.

Usage:
  python3 -m http.server 8123 --directory apps/web &
  python3 tests/e2e/figures_preview.py [url] [out-folder]        (default out-folder: figure-preview/)

Writes:
  figures.png    every road user, big, in each actor colour - and the bus blinking left/right, the police pose
  junctions.png  every junction scenario as the learner sees it
A figure that is not drawn yet shows as "not drawn yet"."""
import sys, os
from playwright.sync_api import sync_playwright
url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
out = sys.argv[2] if len(sys.argv) > 2 else 'figure-preview'
os.makedirs(out, exist_ok=True)

with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(viewport={'width': 1200, 'height': 900}, device_scale_factor=2)
    errs = []
    pg.on('pageerror', lambda e: errs.append(str(e)))
    pg.goto(url); pg.wait_for_timeout(300)
    pg.evaluate("""() => {
      const NS = 'http://www.w3.org/2000/svg', F = DSFigures, A = F.PALETTE.actor;
      document.body.innerHTML = '<h2 style="font-family:sans-serif;margin:10px">figures.js - every road user, 4x, nose up</h2><div id=sheet style="display:flex;flex-wrap:wrap;gap:8px;padding:10px;background:#3b4047"></div>';
      const sheet = document.getElementById('sheet');
      const cell = (title, draw) => {
        const d = document.createElement('div'); d.style.cssText = 'background:#2c3036;color:#eee;font:12px sans-serif;padding:6px;text-align:center;width:150px';
        const svg = document.createElementNS(NS, 'svg'); svg.setAttribute('viewBox', '-40 -40 80 80'); svg.setAttribute('width', 140); svg.setAttribute('height', 140);
        const g = document.createElementNS(NS, 'g'); svg.appendChild(g); d.appendChild(svg);
        const cap = document.createElement('div'); cap.textContent = title; d.appendChild(cap); sheet.appendChild(d);
        try { if (!draw(g)) cap.textContent = title + ' - not drawn yet'; } catch (e) { cap.textContent = title + ' - ERROR ' + e.message; }
      };
      ['YOU', 'A', 'B', 'C'].forEach(id => cell('car ' + id, g => (F.car(g, A[id]), true)));
      cell('ped P', g => (F.ped(g, A.P), true));
      ['A', 'B', 'C'].forEach(id => cell('bike ' + id, g => F.bike ? (F.bike(g, A[id], {}), true) : false));
      cell('bus A', g => F.bus ? (F.bus(g, A.A, {}), true) : false);
      cell('bus A blink left', g => F.bus ? (F.bus(g, A.A, { blink: 'left' }), true) : false);
      cell('bus A blink right', g => F.bus ? (F.bus(g, A.A, { blink: 'right' }), true) : false);
      ['A', 'B'].forEach(id => cell('emergency ' + id, g => F.emergency ? (F.emergency(g, A[id], {}), true) : false));
      cell('police beckon', g => F.police ? (F.police(g, 'beckon'), true) : false);
    }""")
    pg.wait_for_timeout(200)
    pg.screenshot(path=os.path.join(out, 'figures.png'), full_page=True)

    pg.goto(url); pg.wait_for_timeout(300)
    pg.evaluate("""() => {
      document.body.innerHTML = '<h2 style="font-family:sans-serif;margin:10px">every junction scenario</h2><div id=all style="display:flex;flex-wrap:wrap;gap:8px;padding:10px"></div>';
      const all = document.getElementById('all');
      DS.SCENARIOS.forEach(s => { const d = document.createElement('div'); d.style.cssText = 'width:260px;font:12px sans-serif';
        const t = document.createElement('div'); t.textContent = s.id; d.appendChild(t); const box = document.createElement('div'); d.appendChild(box); all.appendChild(d);
        Board.render(box, s, { youLabel: 'DU', alt: s.id }); });
    }""")
    pg.wait_for_timeout(300)
    pg.screenshot(path=os.path.join(out, 'junctions.png'), full_page=True)
    b.close()

print('wrote %s/figures.png and %s/junctions.png' % (out, out))
if errs: print('page errors:', errs[:3])
