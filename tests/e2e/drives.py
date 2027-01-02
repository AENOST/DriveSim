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
    pg.wait_for_selector('[data-rmhome] [data-rmdrive]', state='attached')  # read out to screen readers; the map draws them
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
    check('fordon has no driving exercise', d['fordon'] == 'none')
    check('miljo is planned, trafiksakerhet and personliga locked', d['miljo'] == 'planned' and d['trafiksakerhet'] == d['personliga'] == 'locked')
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

    # ---- the map: every drive is a stop right after the level it belongs to, readable but never startable
    def stops():
        pg.click('[data-mode=roadmap]')
        pg.wait_for_selector('[data-rmmap]')
        return pg.eval_on_selector_all('[data-rmmap] li[data-rmdrive]',
            'els => els.map(e => { let p = e.previousElementSibling; return [e.dataset.rmdriveId, p.querySelector("[data-rmlevel]").dataset.rmlevel, e.dataset.rmdrive]; })')

    seed(pg, {})
    want = {'sc.miljo.sparsam-korning': 'rm.miljo.exam', 'sc.trafiksakerhet.anpassa-farten': 'rm.trafiksakerhet.l04',
            'sc.trafiksakerhet.halka': 'rm.trafiksakerhet.l05', 'sc.trafiksakerhet.morker': 'rm.trafiksakerhet.l07',
            'sc.trafikregler.dimma': 'rm.trafikregler.l07', 'sc.trafikregler.korsningar': 'rm.trafikregler.exam',
            'sc.personliga.paverkad': 'rm.personliga.l06'}
    s = stops()
    check('the map has every drive right after its level', {i: l for i, l, _ in s} == want)
    check('a new learner: four locked, the rest planned', sorted(x[2] for x in s) == ['locked'] * 4 + ['planned'] * 3)
    check('drives are not counted as levels', pg.locator('[data-rmmap] [data-rmstep][data-rmdrive]').count() == 0)
    pg.click('[data-rmdriveopen="sc.trafikregler.dimma"]')
    body = pg.inner_text('[data-rmdriveintro]')
    check('a stop says what the drive is and where it belongs', 'Köra i dimma' in body and 'Trafikregler Nivå 8' in body and 'låses upp' in body)
    check('and that it cannot be started yet', 'går inte att starta än' in body and pg.locator('[data-rmdriveintro] button').count() == 1)
    pg.click('[data-rm=map]')
    check('back to the map', pg.locator('[data-rmmap]').count() == 1)

    seed(pg, {'rm.trafikregler.exam': {'best': 87, 'passed': True, 'attempts': 1}})
    check('the map shows the unlocked drive', dict((i, st) for i, _, st in stops())['sc.trafikregler.korsningar'] == 'available')

    check('no console errors', not errors)
    if errors:
        print('\n'.join(errors[:5]))
    browser.close()

if fails:
    print(f'{fails} drive check(s) failed')
    sys.exit(1)
print('All driving-exercise state tests passed.')
