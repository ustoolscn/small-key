"""Only the synthetic input events from Check.exe are consumed, via a private stdin pipe."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import json
import os
import sys
import tempfile
base = Path(__file__).resolve().parent.parent.parent
os.environ['PLAYWRIGHT_BROWSERS_PATH'] = str(base / '.checks' / 'browser')
os.environ['TEMP'] = os.environ['TMP'] = str(base / '.checks' / 'temp')
events = json.load(sys.stdin.buffer)
assert len(events) == 3 and events[1] == '\t'
with sync_playwright() as api:
    engine = api.chromium.launch(executable_path=api.chromium.executable_path,
                                 headless=True,args=['--disable-background-networking','--no-first-run'])
    try:
        context = engine.new_context(offline=True)
        page = context.new_page()
        page.set_content('''<!doctype html><meta charset="UTF-8"><form onsubmit="event.preventDefault();window.sent=true">
            <input id="a"><input id="b" type="password"><button>go</button></form>
            <script>window.sent=false</script>''')
        for title, steps, focus, expected in [
            ('pair',events, '#a', [events[0],events[2]]),
            ('user',events[:1], '#a',[events[0],'']),
            ('password',events[-1:], '#b',['',events[2]])]:
            page.locator('form').evaluate('(f)=>f.reset()')
            page.locator(focus).click()
            for s in steps:
                if s=='\t':
                    page.keyboard.press('Tab')
                else:
                    page.keyboard.insert_text(s)
            ok = page.evaluate('(p)=>document.querySelector("#a").value===p[0] && document.querySelector("#b").value===p[1] && !window.sent', expected)
            assert ok, title
            print('PASS isolated Chrome for Testing / '+title+' / no submit')
        context.close()
    finally:
        engine.close()
