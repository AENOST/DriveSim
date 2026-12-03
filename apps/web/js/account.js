/* DriveSim – "Account and sync" panel in Settings. UI only: all network/auth logic lives in js/sync.js.
 * State machine: signed out (email) → link sent (code) → [confirm, if the link was not requested here] → signed in
 * (sync / sign out / delete synced copy). The default mail holds a sign-in link; a code field stays for projects whose
 * template carries {{ .Token }}. */
(function (root) {
  'use strict';
  const D = root.DS;
  let ctx = null;
  const st = { step: 'email', email: '', busy: '', msg: '', msgKind: '', confirmDelete: false, link: null };

  const ac = k => ctx.t(D.UI.acct[k]);
  const errText = code => ctx.t(D.UI.acct.err[code] || D.UI.acct.err.server);
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const say = (msg, kind) => { st.msg = msg; st.msgKind = kind || ''; };

  function html() {
    const S = ctx.sync;
    let body;
    if (!S.configured()) {
      body = `<p class="hint">${ac('off')}</p>`;
    } else if (S.signedIn()) {
      const s = S.session(), last = S.lastSync();
      body = `<p>${ac('signedInAs')} <b>${esc(s.user.email || '')}</b></p>
        <p class="hint">${last ? ac('lastSync') + ' ' + new Date(last).toLocaleString(ctx.lang()) : ac('never')}</p>
        <div class="acctrow">
          <button class="primary small" data-acct="sync"${st.busy ? ' disabled' : ''}>${st.busy === 'sync' ? ac('syncing') : ac('syncNow')}</button>
          <button class="ghost" data-acct="signout"${st.busy ? ' disabled' : ''}>${ac('signOut')}</button>
        </div>
        <p class="hint">${ac('signOutNote')}</p>
        ${st.confirmDelete
          ? `<div class="confirm" role="alertdialog" aria-labelledby="delt"><h3 id="delt">${ac('deleteRemote')}</h3><p>${ac('deleteConfirm')}</p>
               <button class="primary" data-acct="delete-yes">${ac('deleteYes')}</button><button class="ghost" data-acct="delete-no">${ac('deleteNo')}</button></div>`
          : `<button class="ghost" data-acct="delete">${ac('deleteRemote')}</button>`}`;
    } else if (st.step === 'confirm' && st.link) {
      body = `<div class="confirm" role="alertdialog" aria-labelledby="lnkt"><h3 id="lnkt">${ac('confirmTitle')}</h3>
          <p>${ac('confirmText')} <b>${esc(st.link.email)}</b>?</p><p class="hint">${ac('confirmNote')}</p>
          <button class="primary" data-acct="link-yes">${ac('confirmYes')}</button><button class="ghost" data-acct="link-no">${ac('confirmNo')}</button></div>`;
    } else if (st.step === 'code') {
      body = `<p>${ac('codeSent')} <b>${esc(st.email)}</b></p>
        <p class="hint">${ac('openLink')}</p>
        <details><summary>${ac('codeInstead')}</summary>
        <form data-acct-form="verify" class="acctform">
          <label for="acctCode">${ac('code')}</label>
          <input id="acctCode" name="code" inputmode="numeric" autocomplete="one-time-code" pattern="[0-9]*" maxlength="10" required>
          <button class="primary small" type="submit"${st.busy ? ' disabled' : ''}>${ac('signIn')}</button>
        </form></details>
        <button class="ghost" data-acct="other">${ac('useOther')}</button>`;
    } else {
      body = `<p class="hint">${ac('intro')}</p>
        <form data-acct-form="start" class="acctform">
          <label for="acctEmail">${ac('email')}</label>
          <input id="acctEmail" name="email" type="email" autocomplete="email" maxlength="320" required value="${esc(st.email)}">
          <button class="primary small" type="submit"${st.busy ? ' disabled' : ''}>${st.busy === 'start' ? ac('sending') : ac('sendCode')}</button>
        </form>
        <p class="hint">${ac('privacy')}</p>`;
    }
    return `<section class="account" aria-labelledby="accthead"><h3 id="accthead">${ac('title')}</h3>${body}
      <p class="acctmsg ${st.msgKind}" role="status">${st.msg}</p></section>`;
  }

  async function run(kind, fn) {
    st.busy = kind; say(ac(kind === 'sync' ? 'syncing' : 'sending')); ctx.redraw();
    const r = await fn();
    st.busy = '';
    return r;
  }

  async function onAction(act) {
    const S = ctx.sync;
    if (act === 'other') { st.step = 'email'; say(''); ctx.redraw(); return; }
    if (act === 'link-no') { st.link = null; st.step = 'email'; say(''); ctx.redraw(); return; }
    if (act === 'link-yes') { const l = st.link; st.link = null; st.step = 'email'; if (l) await finishLink(l); return; }
    if (act === 'signout') { await S.signOut(); st.step = 'email'; st.confirmDelete = false; say(''); ctx.redraw(); return; }
    if (act === 'delete') { st.confirmDelete = true; say(''); ctx.redraw(); return; }
    if (act === 'delete-no') { st.confirmDelete = false; ctx.redraw(); return; }
    if (act === 'delete-yes') {
      st.confirmDelete = false;
      const r = await run('sync', () => S.deleteRemote());
      if (r.ok) say(ac('deleted'), 'ok'); else { say(errText(r.error), 'bad'); if (r.error === 'signed_out') st.step = 'email'; }
      ctx.redraw(); return;
    }
    if (act === 'sync') { const r = await ctx.syncNow(true); if (r.ok) say(ac('synced'), 'ok'); else say(errText(r.error), 'bad'); ctx.redraw(); }
  }

  /** Store the session from a sign-in link, then do the first sync (guest → account: a merge, nothing is replaced). */
  async function finishLink(l) {
    l.accept(); say('');
    const s = await ctx.syncNow(true);
    if (s.ok) say(ac('synced'), 'ok'); else say(errText(s.error), 'bad');
    ctx.openSettings();
  }

  /** Called once at start-up with location.hash (already removed from the address bar by the caller). */
  async function handleLink(hash) {
    const r = await ctx.sync.link(hash);
    if (r.status === 'none') return;
    if (r.status === 'error') { say(errText(r.error), 'bad'); ctx.openSettings(); return; }
    if (r.trusted) { await finishLink(r); return; }
    st.link = r; st.step = 'confirm'; say(''); ctx.openSettings();
  }

  async function onSubmit(form) {
    const S = ctx.sync, data = new FormData(form);
    if (form.dataset.acctForm === 'start') {
      st.email = String(data.get('email') || '').trim();
      const r = await run('start', () => S.start(st.email, { redirectTo: location.origin + location.pathname }));
      if (r.ok) { st.step = 'code'; say(''); } else say(errText(r.error), 'bad');
      ctx.redraw();
      const f = document.getElementById(r.ok ? 'acctCode' : 'acctEmail'); if (f) f.focus();
    } else if (form.dataset.acctForm === 'verify') {
      const r = await run('verify', () => S.verify(st.email, String(data.get('code') || '')));
      if (!r.ok) { say(errText(r.error), 'bad'); ctx.redraw(); const f = document.getElementById('acctCode'); if (f) f.focus(); return; }
      st.step = 'email'; say('');
      const s = await ctx.syncNow(true);                         // first sync = guest → account migration (a merge, nothing is replaced)
      if (s.ok) say(ac('synced'), 'ok'); else say(errText(s.error), 'bad');
      ctx.redraw();
    }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', e => { const a = e.target.closest('[data-acct]'); if (a && ctx.inSettings()) { e.preventDefault(); onAction(a.dataset.acct); } });
    ctx.app.addEventListener('submit', e => { const f = e.target.closest('[data-acct-form]'); if (f) { e.preventDefault(); onSubmit(f); } });
  }

  root.DSAccount = { init, html, handleLink };
})(typeof window !== 'undefined' ? window : globalThis);
