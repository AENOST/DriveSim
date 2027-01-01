/* DriveSim – "Account and sync" panel in Settings. UI only: all network/auth logic lives in js/sync.js.
 * State machine: signed out (email) → link sent (code) → [confirm, if the link was not requested here] → signed in
 * (sync / sign out / delete synced copy). The default mail holds a sign-in link; a code field stays for projects whose
 * template carries {{ .Token }}. */
(function (root) {
  'use strict';
  const D = root.DS;
  const NAME_KEY = 'drivesim.profile.v1';
  let ctx = null;
  const st = { step: 'email', email: '', busy: '', msg: '', msgKind: '', confirmDelete: false, link: null, editName: false, nameMsg: '',
    confirmDeleteAccount: false, deleteAccountInput: '', deleteAccountMsg: '', cooldown: 0 };

  /* The display name lives in this browser so a guest can be greeted too, and on the account once signed in.
   * The account copy wins on sign-in: it is the one that follows you between devices. */
  function localName() {
    try { const v = JSON.parse(localStorage.getItem(NAME_KEY)); return v && typeof v.name === 'string' ? v.name : null; } catch (e) { return null; }
  }
  function storeName(name) {
    try { if (name === null) localStorage.removeItem(NAME_KEY); else localStorage.setItem(NAME_KEY, JSON.stringify({ name })); } catch (e) { /* private mode */ }
    if (ctx && ctx.onProfileChange) ctx.onProfileChange();
  }

  const ac = k => ctx.t(D.UI.acct[k]);
  const errText = code => ctx.t(D.UI.acct.err[code] || D.UI.acct.err.server);
  const nameErrText = code => ctx.t(D.UI.acct.nameErr[code] || D.UI.acct.nameErr.invalid_name);
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const say = (msg, kind) => { st.msg = msg; st.msgKind = kind || ''; };

  /* Supabase allows one sign-in mail per address every 60s and answers a 429 if you ask sooner. Counting
   * down in the button is kinder than letting someone press it and collect an error.
   * Started only from the submit handler - never from a render function, or redraw() would restart it
   * on every pass and the two would feed each other (see the settings-menu loop in CLAUDE.md's scars). */
  const RESEND_WAIT_S = 60;
  let cooldownTimer = null;
  function startCooldown(seconds) {
    st.cooldown = seconds;
    if (cooldownTimer) clearInterval(cooldownTimer);
    cooldownTimer = setInterval(() => {
      st.cooldown -= 1;
      if (st.cooldown <= 0) { st.cooldown = 0; clearInterval(cooldownTimer); cooldownTimer = null; }
      paintCooldown();
    }, 1000);
  }
  /* The tick changes one button, so it updates that button and nothing else. It used to call ctx.redraw(),
   * which rebuilds the whole settings panel every second for a minute after a sign-in mail was requested:
   * the code field was emptied, the "use a code instead" section collapsed and focus jumped to the heading
   * while someone was typing the code, and any later field (the delete-account word) was wiped the same way.
   * The next full render reads st.cooldown anyway, so a page that isn't showing the button needs nothing. */
  function paintCooldown() {
    const btn = ctx && ctx.app.querySelector('[data-acct-form="start"] button[type="submit"]');
    if (!btn || st.busy) return;
    btn.disabled = st.cooldown > 0;
    btn.textContent = st.cooldown ? ac('sendWait').replace('{s}', st.cooldown) : ac('sendCode');
  }

  /** Always offered: a guest can have a name too. After signing in we ask for one if the account has none. */
  function nameBlock() {
    const name = localName();
    const asking = st.editName || !name;
    const msg = st.nameMsg ? `<p class="acctmsg bad" role="status">${esc(st.nameMsg)}</p>` : '';
    if (!asking) {
      return `<div class="namebox"><p>${ac('nameLabel')}: <b>${esc(name)}</b></p>
        <div class="acctrow"><button class="ghost small" data-acct="name-edit">${ac('nameChange')}</button>
        <button class="ghost small" data-acct="name-clear">${ac('nameRemove')}</button></div>${msg}</div>`;
    }
    return `<div class="namebox">
      <form data-acct-form="name" class="acctform">
        <label for="acctName">${ac('nameAsk')}</label>
        <input id="acctName" aria-describedby="nameHint" name="name" type="text" autocomplete="nickname" maxlength="60" value="${esc(name || '')}">
        <button class="primary small" type="submit"${st.busy ? ' disabled' : ''}>${ac('nameSave')}</button>
        ${st.editName ? `<button class="ghost small" type="button" data-acct="name-cancel">${ac('nameSkip')}</button>` : ''}
      </form>
      <p class="hint" id="nameHint">${ac('nameHint')}</p>${msg}</div>`;
  }

  function html() {
    const S = ctx.sync;
    let body;
    if (!S.configured()) {
      body = `<p class="hint">${ac('off')}</p>`;
    } else if (S.signedIn() && S.foreign()) {
      body = `<p>${ac('signedInAs')} <b>${esc(S.session().user.email || '')}</b></p>
        <div class="confirm" role="alertdialog" aria-labelledby="ownt" data-acct-foreign><h3 id="ownt">${ac('foreignTitle')}</h3>
          <p>${ac('foreignText')}</p>
          <button class="primary" data-acct="foreign-clear">${ac('foreignClear')}</button>
          <button class="ghost" data-acct="foreign-merge">${ac('foreignMerge')}</button>
          <button class="ghost" data-acct="signout">${ac('signOut')}</button></div>`;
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
          : `<button class="ghost" data-acct="delete">${ac('deleteRemote')}</button>`}
        <div class="acctrow"><button class="ghost small" data-acct="export"${st.busy ? ' disabled' : ''}>${st.busy === 'export' ? ac('exporting') : ac('exportBtn')}</button></div>
        <p class="hint">${ac('exportHint')}</p>
        ${st.confirmDeleteAccount
          ? `<div class="confirm danger" role="alertdialog" aria-labelledby="delacct">
               <h3 id="delacct">${ac('deleteAccountTitle')}</h3>
               <p>${ac('deleteAccountWarn')}</p>
               <form data-acct-form="delete-account" class="acctform">
                 <label for="acctDelWord">${ac('deleteAccountPrompt')} <b>${esc(ac('deleteAccountWord'))}</b></label>
                 <input id="acctDelWord" name="word" type="text" autocomplete="off" spellcheck="false" required value="${esc(st.deleteAccountInput)}">
                 <button class="primary danger" type="submit"${st.busy ? ' disabled' : ''}>${st.busy === 'deleteAccount' ? ac('deleting') : ac('deleteAccountYes')}</button>
                 <button class="ghost" type="button" data-acct="delete-account-no">${ac('deleteAccountNo')}</button>
               </form>
               ${st.deleteAccountMsg ? `<p class="acctmsg bad" role="status">${esc(st.deleteAccountMsg)}</p>` : ''}
             </div>`
          : `<button class="ghost danger" data-acct="delete-account">${ac('deleteAccountBtn')}</button>`}`;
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
          <button class="primary small" type="submit"${st.busy || st.cooldown ? ' disabled' : ''}>${
            st.busy === 'start' ? ac('sending')
            : st.cooldown ? ac('sendWait').replace('{s}', st.cooldown)
            : ac('sendCode')}</button>
        </form>
        <p class="hint">${ac('privacy')}</p>`;
    }
    return `<section class="account" aria-labelledby="accthead"><h3 id="accthead">${ac('title')}</h3>${nameBlock()}${body}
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
    if (act === 'name-edit') { st.editName = true; st.nameMsg = ''; ctx.redraw(); const f = document.getElementById('acctName'); if (f) f.focus(); return; }
    if (act === 'name-cancel') { st.editName = false; st.nameMsg = ''; ctx.redraw(); return; }
    if (act === 'name-clear') { await saveName(null); return; }
    if (act === 'link-no') { st.link = null; st.step = 'email'; say(''); ctx.redraw(); return; }
    if (act === 'link-yes') { const l = st.link; st.link = null; st.step = 'email'; if (l) await finishLink(l); return; }
    if (act === 'foreign-merge') {
      S.adopt();
      const s = await ctx.syncNow(true);
      if (s.ok) say(ac('synced'), 'ok'); else say(errText(s.error), 'bad');
      ctx.redraw(); return;
    }
    if (act === 'foreign-clear') { S.adopt(); ctx.clearProgress(); return; }
    if (act === 'signout') { await S.signOut(); storeName(null); ctx.forget(); st.email = ''; st.step = 'email'; st.confirmDelete = false; st.editName = false; st.nameMsg = ''; say(''); ctx.redraw(); return; }
    if (act === 'delete') { st.confirmDelete = true; say(''); ctx.redraw(); return; }
    if (act === 'delete-no') { st.confirmDelete = false; ctx.redraw(); return; }
    if (act === 'delete-yes') {
      st.confirmDelete = false;
      const r = await run('sync', () => S.deleteRemote());
      if (r.ok) say(ac('deleted'), 'ok'); else { say(errText(r.error), 'bad'); if (r.error === 'signed_out') st.step = 'email'; }
      ctx.redraw(); return;
    }
    if (act === 'sync') { const r = await ctx.syncNow(true); if (r.ok) say(ac('synced'), 'ok'); else say(errText(r.error), 'bad'); ctx.redraw(); }
    if (act === 'export') { await exportAccount(); return; }
    if (act === 'delete-account') { st.confirmDeleteAccount = true; st.deleteAccountInput = ''; st.deleteAccountMsg = ''; ctx.redraw(); return; }
    if (act === 'delete-account-no') { st.confirmDeleteAccount = false; st.deleteAccountInput = ''; st.deleteAccountMsg = ''; ctx.redraw(); return; }
  }

  /** Downloads everything account_export() returns as one JSON file. Client-side only: nothing is sent anywhere. */
  async function exportAccount() {
    const S = ctx.sync;
    st.busy = 'export'; ctx.redraw();
    const r = await S.exportAccount();
    st.busy = '';
    if (!r.ok) { say(errText(r.error), 'bad'); ctx.redraw(); return; }
    try {
      const blob = new Blob([JSON.stringify(r.data, null, 2)], { type: 'application/json' });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url; a.download = 'drivesim-data.json'; document.body.appendChild(a); a.click();
      a.remove(); URL.revokeObjectURL(url);
      say(ac('exported'), 'ok');
    } catch (e) { say(errText('server'), 'bad'); }
    ctx.redraw();
  }

  /** Permanently deletes the account. The caller must type the exact confirmation word first — a single
   * click is not enough for something this irreversible. */
  async function deleteAccount(word) {
    const S = ctx.sync;
    // Every path below redraws the form from st.deleteAccountInput, so a failed attempt — wrong word or a
    // server refusal — must not wipe what was typed. Making someone retype "RADERA" after a typo, or after
    // a refusal that has nothing to do with the word being right, is friction with no purpose.
    st.deleteAccountInput = String(word || '');
    if (st.deleteAccountInput.trim().toLowerCase() !== ac('deleteAccountWord').toLowerCase()) {
      st.deleteAccountMsg = ac('deleteAccountMismatch'); ctx.redraw();
      const f = document.getElementById('acctDelWord'); if (f) f.focus();
      return;
    }
    st.busy = 'deleteAccount'; st.deleteAccountMsg = ''; ctx.redraw();
    const r = await S.deleteAccount();
    st.busy = '';
    if (!r.ok) {
      st.deleteAccountMsg = errText(r.error);
      ctx.redraw();
      return;
    }
    st.confirmDeleteAccount = false; st.deleteAccountInput = ''; st.deleteAccountMsg = '';
    st.step = 'email'; st.confirmDelete = false; st.editName = false; st.nameMsg = '';
    say(ac('deleteAccountDone'), 'ok');
    ctx.redraw();
  }

  /** Store the session from a sign-in link, then do the first sync (guest → account: a merge, nothing is replaced). */
  async function finishLink(l) {
    l.accept(); say('');
    await arrive();
    if (ctx.sync.foreign()) { ctx.openSettings(); return; }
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

  /**
   * Validate here for an immediate, specific message, then store. When signed in the database validates again
   * and can still refuse - in that case the local copy is rolled back, so the two never drift apart.
   */
  async function saveName(raw) {
    const S = ctx.sync;
    let value = null;
    if (raw !== null) {
      const v = root.DSCore.profile.validateDisplayName(raw);
      if (!v.ok) { st.nameMsg = nameErrText(v.error); ctx.redraw(); const f = document.getElementById('acctName'); if (f) f.focus(); return false; }
      value = v.value;
    }
    const previous = localName();
    storeName(value);
    st.editName = false; st.nameMsg = '';
    if (S.configured() && S.signedIn()) {
      const r = await S.setDisplayName(value);
      if (!r.ok) {
        storeName(previous);                                  // the server is the authority on what may be stored
        st.nameMsg = r.error === 'invalid_name' ? nameErrText('invalid_name') : errText(r.error);
        st.editName = true;
        ctx.redraw();
        return false;
      }
    }
    say(ctx.t(D.UI.acct[value === null ? 'nameRemoved' : 'nameSaved']), 'ok');
    ctx.redraw();
    return true;
  }

  /** Just signed in. If someone else used this browser last, their name and school data must not follow along. */
  async function arrive() {
    ctx.forget();
    if (ctx.sync.foreign()) storeName(null);
    await pullProfile();
  }

  /** After signing in: the account's name wins; if it has none, offer this browser's name to it. */
  async function pullProfile() {
    const S = ctx.sync;
    const r = await S.profile();
    if (!r.ok) return;
    if (r.displayName) { storeName(r.displayName); st.editName = false; return; }
    const local = localName();
    if (local) { const w = await S.setDisplayName(local); if (!w.ok) storeName(null); }
  }

  async function onSubmit(form) {
    const S = ctx.sync, data = new FormData(form);
    if (form.dataset.acctForm === 'name') { await saveName(String(data.get('name') || '')); return; }
    if (form.dataset.acctForm === 'delete-account') { await deleteAccount(String(data.get('word') || '')); return; }
    if (form.dataset.acctForm === 'start') {
      st.email = String(data.get('email') || '').trim();
      const r = await run('start', () => S.start(st.email, { redirectTo: location.origin + location.pathname }));
      if (r.ok) { st.step = 'code'; say(''); startCooldown(RESEND_WAIT_S); }
      else {
        say(errText(r.error), 'bad');
        // A per-request 429 clears in a minute, so count it down. The hourly mail quota does not, so the
        // message stands on its own there rather than promising a wait that will not be enough.
        if (r.error === 'rate_limit') startCooldown(RESEND_WAIT_S);
      }
      ctx.redraw();
      const f = document.getElementById(r.ok ? 'acctCode' : 'acctEmail'); if (f) f.focus();
    } else if (form.dataset.acctForm === 'verify') {
      const r = await run('verify', () => S.verify(st.email, String(data.get('code') || '')));
      if (!r.ok) { say(errText(r.error), 'bad'); ctx.redraw(); const f = document.getElementById('acctCode'); if (f) f.focus(); return; }
      st.step = 'email'; say('');
      await arrive();
      if (S.foreign()) { ctx.redraw(); return; }
      const s = await ctx.syncNow(true);                         // first sync = guest → account migration (a merge, nothing is replaced)
      if (s.ok) say(ac('synced'), 'ok'); else say(errText(s.error), 'bad');
      ctx.redraw();
    }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', e => { const a = e.target.closest('[data-acct]'); if (a && ctx.inSettings()) { e.preventDefault(); onAction(a.dataset.acct); } });
    ctx.app.addEventListener('submit', e => { const f = e.target.closest('[data-acct-form]'); if (f) { e.preventDefault(); onSubmit(f); } });
    // The delete form renders its field from st.deleteAccountInput, so keep that current as it is typed:
    // a redraw from elsewhere (a sync finishing, say) then puts the word back instead of erasing it.
    ctx.app.addEventListener('input', e => { if (e.target.id === 'acctDelWord') st.deleteAccountInput = e.target.value; });
  }

  root.DSAccount = { init, html, handleLink, displayName: localName };
})(typeof window !== 'undefined' ? window : globalThis);
