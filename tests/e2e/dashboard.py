"""Visual landing/navigation smoke test using the real app.
Run: python tests/e2e/dashboard.py http://localhost:8123/
"""
import sys
from playwright.sync_api import sync_playwright

url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'

with sync_playwright() as p:
    browser = p.chromium.launch()
    for width, height in [(1440, 900), (390, 844), (320, 640)]:
        mobile = width < 821
        page = browser.new_page(viewport={'width': width, 'height': height}, locale='sv-SE',
                                is_mobile=mobile, has_touch=mobile)
        errors = []
        page.on('pageerror', lambda e: errors.append(str(e)))
        page.on('console', lambda m: errors.append(m.text) if m.type == 'error' else None)
        nav = '#mobileNav' if mobile else '#desktopNav'
        def go(view): page.click(f'{nav} [data-dashboard={view}]')
        page.goto(url)
        page.wait_for_selector('.ck-page--home')
        assert page.locator('html').get_attribute('data-theme') == 'dark'
        assert 'Öva på teorin.' in page.locator('#dash-headline').inner_text()
        # The cockpit is on the first screen, clear of the floating menu, and the map begins under it.
        floor = page.locator('#mobileNav').bounding_box()['y'] if mobile else height
        for box in [b.bounding_box() for b in page.locator('[data-cockpit] button').all()]:
            assert box['y'] + box['height'] <= floor and min(box['width'], box['height']) >= 48, box
        assert page.locator('[data-rmhome]').bounding_box()['y'] + 50 < floor
        assert page.locator('#mobileNav').is_visible() == mobile
        assert page.locator('#desktopNav').is_visible() != mobile
        # few words: what a page says beyond its buttons opens in a sheet
        for view in ('home', 'theory', 'simulator', 'stats'):   # a new learner's pages
            go(view)
            assert page.evaluate('document.documentElement.scrollWidth <= innerWidth'), view
            words = page.evaluate("[...document.querySelectorAll('.ck-page *')].filter(e => !e.closest('.visually-hidden, .keyshint')).flatMap(e => [...e.childNodes]).filter(n => n.nodeType === 3).map(n => n.data).join(' ').match(/[\\p{L}]{2,}/gu).length")
            assert words <= 36, (view, words)
        if mobile:
            # the marker of the menu sits on the current page, glides to a new one, and can be dragged there
            at = lambda: page.evaluate("(() => { const p = document.querySelector('.nav-pill').getBoundingClientRect(), b = document.querySelector('#mobileNav [aria-current=page]').getBoundingClientRect(); return Math.abs(p.left - b.left); })()")
            page.wait_for_timeout(650)
            assert at() < 2, at()
            go('home')
            assert at() > 20, 'the marker should glide, not jump'
            page.wait_for_timeout(650)
            assert at() < 2, at()
            a, b = (page.locator(f'#mobileNav [data-dashboard={v}]').bounding_box() for v in ('home', 'simulator'))
            page.mouse.move(a['x'] + a['width'] / 2, a['y'] + 20); page.mouse.down()
            page.mouse.move(b['x'] + b['width'] / 2, b['y'] + 20, steps=6); page.mouse.up()
            assert page.locator('.ck-page--simulator').count() == 1
            page.wait_for_timeout(650)
            assert at() < 2, at()
        go('theory')
        page.click('.modes [data-mode=weak]')
        page.wait_for_selector('[data-pr=start]')
        assert page.locator(nav).is_hidden()
        page.click('[data-pr=menu]')
        page.wait_for_selector('.modes [data-mode=exam]')
        go('simulator')
        assert 'under utveckling' in page.locator('.ck-page').inner_text()
        page.click('[data-sheet=sim-fog]')
        assert 'inte är klart än' in page.locator('dialog').inner_text()
        page.click('dialog [data-mode=cross]')
        page.wait_for_selector('#board svg')
        assert page.locator('dialog').count() == 0
        # Profile in the middle of a round: no menu, and "back" resumes the round
        page.click('#settingsBtn')
        assert page.locator(nav).is_hidden()
        page.click('[data-act=back-settings]')
        page.wait_for_selector('#board svg')
        page.click('[data-act=home]')
        page.wait_for_selector('.ck-page--simulator')
        if mobile: go('profile')
        else: page.click('#settingsBtn')
        page.wait_for_selector('.setmenu')
        assert page.locator(nav).is_visible()
        page.click('[data-setpage=app]')
        page.click('[data-lang=en]')
        page.click('[data-act=back-menu]')
        page.click('[data-act=back-settings]')
        go('home')
        assert 'Practise the theory.' in page.locator('#dash-headline').inner_text()
        assert page.locator(f'{nav} [data-dashboard=theory]').inner_text().strip() == 'Theory'
        assert not errors, errors
        print(f'PASS landing, navigation, responsive width and existing exercises: {width}x{height}')
        page.close()
    browser.close()
