"""Guided driving scenarios on the Home strip (ADR-0016): every chapter shows the real state of its area's driving
exercise, derived from the recorded chapter test, and nothing claims an exercise is playable in the browser.
Run: python tests/e2e/drives.py http://localhost:8123/
"""
import json
import sys
from playwright.sync_api import sync_playwright

url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
fails = 0


def check(name, cond):
    global fails
    print(('PASS ' if cond else 'FAIL ') + name)
    if not cond:
        fails += 1


def learner(levels):
    return {'v': 4, 'thetas': {}, 'attempts': {}, 'srs': {}, 'last': {}, 'seen': [], 'answered': 0, 'days': {}, 'levels': levels}


def drives(pg):
    pg.wait_for_selector('[data-rmhome] [data-rmdrive]')
    return dict(pg.eval_on_selector_all('[data-rmhome] [data-rmchapter]',
        'els => els.map(e => { const d = e.querySelector("[data-rmdrive]"); return [e.dataset.rmchapter, d ? d.dataset.rmdrive : null]; })'))


def seed(pg, levels):
    pg.evaluate("doc => localStorage.setItem('drivesim.learner.v1', JSON.stringify(doc))", learner(levels))
    pg.reload()
    return drives(pg)


with sync_playwright() as p:
    browser = p.chromium.launch()
    pg = browser.new_page(viewport={'width': 1440, 'height': 900}, locale='sv-SE')
    errors = []
    pg.on('pageerror', lambda e: errors.append(str(e)))
    pg.on('console', lambda m: errors.append(m.text) if m.type == 'error' else None)
    pg.goto(url)

    d = drives(pg)
    check('every chapter on Home has a driving-exercise state', len(d) == 5 and all(v is not None for v in d.values()))
    check('fordon and personliga have no driving exercise', d['fordon'] == 'none' and d['personliga'] == 'none')
    check('trafiksakerhet and miljo are planned', d['trafiksakerhet'] == 'planned' and d['miljo'] == 'planned')
    check('a new learner has trafikregler locked', d['trafikregler'] == 'locked')

    d = seed(pg, {'rm.trafikregler.exam': {'best': 60, 'passed': False, 'attempts': 1}})
    check('a failed chapter test keeps it locked', d['trafikregler'] == 'locked')

    d = seed(pg, {'rm.trafikregler.l01': {'best': 100, 'passed': True, 'attempts': 1}})
    check('passing an ordinary level does not unlock it', d['trafikregler'] == 'locked')

    d = seed(pg, {'rm.trafikregler.exam': {'best': 87, 'passed': True, 'attempts': 2}})
    check('a passed chapter test unlocks it', d['trafikregler'] == 'available')
    tr = pg.locator('[data-rmhome] [data-rmchapter=trafikregler] [data-rmdrive]')
    check('the unlocked exercise names its scenario', tr.get_attribute('data-rmdrive-id') == 'sc.trafikregler.korsningar')
    check('the label says it is played in the 3D app', '3D-appen' in (tr.get_attribute('aria-label') or ''))
    check('nothing offers to start it in the browser', tr.locator('button, a').count() == 0 and pg.locator('[data-rmhome] [data-rmdrive] button, [data-rmhome] [data-rmdrive] a').count() == 0)
    check('no exercise reads as completed without driving data', pg.locator('[data-rmhome] [data-rmdrive=completed]').count() == 0)

    d = seed(pg, {'rm.miljo.exam': {'best': 90, 'passed': True, 'attempts': 1}})
    check('a planned exercise stays planned when its chapter test is passed', d['miljo'] == 'planned' and d['trafikregler'] == 'locked')

    en = browser.new_page(viewport={'width': 390, 'height': 844}, locale='en-GB', is_mobile=True, has_touch=True)
    en.on('pageerror', lambda e: errors.append(str(e)))
    en.goto(url)
    drives(en)
    en.evaluate("doc => localStorage.setItem('drivesim.learner.v1', JSON.stringify(doc))", learner({'rm.trafikregler.exam': {'best': 87, 'passed': True, 'attempts': 1}}))
    en.reload(); drives(en)
    lab = en.locator('[data-rmhome] [data-rmchapter=trafikregler] [data-rmdrive]').get_attribute('aria-label') or ''
    check('the English label is English, on a phone too', lab.startswith('Driving exercise unlocked'))

    check('no console errors', not errors)
    if errors:
        print('\n'.join(errors[:5]))
    browser.close()

if fails:
    print(f'{fails} drive check(s) failed')
    sys.exit(1)
print('All driving-exercise state tests passed.')
