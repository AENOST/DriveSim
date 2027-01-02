"""Visual landing/navigation smoke test using the real app.
Run: python tests/e2e/dashboard.py http://localhost:8123/
"""
import sys
from playwright.sync_api import sync_playwright

url = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8123/'
def start_practice(page, width):
    """Home's own button, or on a phone (where the map takes its place) the Theory page's."""
    if width > 560: page.locator('.dash-primary').click(); return
    page.locator('#mobileNav [data-dashboard=theory]').click(); page.locator('.modes [data-mode=weak]').click()

with sync_playwright() as p:
    browser = p.chromium.launch()
    for width, height in [(1440, 900), (390, 844), (320, 700)]:
        mobile = width < 821
        page = browser.new_page(viewport={'width': width, 'height': height}, locale='sv-SE',
                                is_mobile=mobile, has_touch=mobile)
        errors = []
        page.on('pageerror', lambda e: errors.append(str(e)))
        page.on('console', lambda m: errors.append(m.text) if m.type == 'error' else None)
        page.goto(url)
        page.wait_for_selector('.dash-hero')
        assert page.locator('html').get_attribute('data-theme') == 'dark'
        assert 'Öva på teorin.' in page.locator('#dash-headline').inner_text()
        # On a phone the map takes the place of the hero's own button.
        assert page.locator('[data-rmhome] [data-rmgo]' if width <= 560 else '.dash-primary').is_visible()
        assert page.locator('.dash-tile--theory').is_visible()
        # The start button is on the first screen, clear of the floating menu.
        start = page.locator('.ck-start').bounding_box()
        assert start['y'] + start['height'] < (page.locator('#mobileNav').bounding_box()['y'] if mobile else height), start
        assert page.locator('.dash-tile--simulator').is_visible()
        assert page.locator('#mobileNav').is_visible() == mobile
        assert page.locator('#desktopNav').is_visible() != mobile
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        assert 'Börja idag' in page.locator('.dash-streak').inner_text()
        assert '0 / 150 XP' in page.locator('.dash-level').inner_text()
        start_practice(page, width)
        page.wait_for_selector('[data-pr=start]')
        if width == 1440:
            # Theory practice now earns XP too (10 per answer), derived from the synced learner document.
            page.click('[data-pr=start]'); page.wait_for_selector('.choice')
            page.keyboard.press('1'); page.wait_for_selector('.fb')
            page.locator('[data-pr=menu]').click()
            page.locator('#desktopNav [data-dashboard=home]').click()
            page.wait_for_selector('.dash-hero')
            assert page.locator('.dash-xp-text').get_attribute('data-xp') == '10', page.locator('.dash-level').inner_text()
            assert '10 / 150 XP' in page.locator('.dash-level').inner_text()
            page.evaluate("localStorage.clear()"); page.reload(); page.wait_for_selector('.dash-hero')
            assert '0 / 150 XP' in page.locator('.dash-level').inner_text()
            start_practice(page, width)
            page.wait_for_selector('[data-pr=start]')
        assert page.locator('#mobileNav').is_hidden()
        page.locator('[data-pr=menu]').click()
        if width <= 560: page.locator('#mobileNav [data-dashboard=home]').click()  # back to where practice was opened: Theory
        page.wait_for_selector('.dash-hero')
        page.locator('.dash-tile--theory').click()
        page.wait_for_selector('.modes [data-mode=exam]')
        assert page.locator('.modes [data-mode=weak]').is_visible()
        nav = '#mobileNav' if mobile else '#desktopNav'
        page.locator(f'{nav} [data-dashboard=home]').click()
        page.locator('.dash-tile--simulator').click()
        page.wait_for_selector('.dash-sim-page')
        assert 'under utveckling' in page.locator('.dash-sim-page').inner_text()
        page.locator('[data-mode=cross]').click()
        page.wait_for_selector('#board svg')
        page.locator('[data-act=home]').click()
        page.wait_for_selector('.dash-sim-page')
        page.locator(f'{nav} [data-dashboard=stats]').click()
        page.wait_for_selector('.acctstrip')
        if mobile:
            page.locator('#mobileNav [data-dashboard=profile]').click()
        else:
            page.locator('#settingsBtn').click()
        page.wait_for_selector('.setmenu')
        page.locator('[data-setpage=app]').click()
        page.locator('[data-lang=en]').click()
        page.locator('[data-act=back-menu]').click()
        page.locator('[data-act=back-settings]').click()
        page.locator(f'{nav} [data-dashboard=home]').click()
        assert 'Practise the theory.' in page.locator('#dash-headline').inner_text()
        assert not errors, errors
        print(f'PASS landing, navigation, responsive width and existing exercises: {width}x{height}')
        page.close()
    browser.close()
