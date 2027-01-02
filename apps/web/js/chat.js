/* Messages between a learner and their driving school (ADR-0012, WORKPLAN S1).
 *
 * This file holds no authorisation of its own — every call goes to a database function that checks whether
 * the caller may do the thing. It is also the first place a stranger's free text reaches another person's
 * browser, so message bodies are NEVER interpolated into an innerHTML template: they are written with
 * textContent in a second pass, after the surrounding markup (which contains no untrusted text) is drawn.
 * A single forgotten escape here is an account takeover in an app used by minors — see CLAUDE.md's scars. */
(function (root) {
  'use strict';
  const D = root.DS;
  let ctx = null;

  // learner side
  const st = { orgs: null, org: null, thread: null, since: 0, busy: false, msg: '', msgKind: '',
    unread: null, report: null, reportBusy: false, reportMsg: '',
    // What the learner has typed but not sent. Every redraw rebuilds the panel from a template, so without
    // this a background refresh (the unread poll, a sync finishing) wiped a half-written message or report.
    draft: '', reportNote: '', reportReason: '' };

  const cc = k => ctx.t(D.UI.chat[k]);
  const errText = code => ctx.t(D.UI.chat.err[code] || D.UI.chat.err.server);
  const esc = s => String(s === null || s === undefined ? '' : s)
    .replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const REASONS = ['harassment', 'inappropriate', 'spam', 'other'];

  function dayKey(iso) { return new Date(iso).toLocaleDateString(ctx.lang()); }
  function timeOf(iso) { return new Date(iso).toLocaleTimeString(ctx.lang(), { hour: '2-digit', minute: '2-digit' }); }

  /* ---------------------------------------------------------------- data */

  async function loadOrgs() {
    const r = await ctx.sync.rpc('learner_links');
    const live = r.ok && Array.isArray(r.data) ? r.data.filter(l => !l.revoked_at) : [];
    st.orgs = live;
    if (live.length === 1) st.org = live[0].org_id;
    return live;
  }

  /** @param learnerId whose thread — the signed-in learner's own id, or (teacher side) the picked learner's.
   *  Guarded against overlap: loadThread's own first ctx.redraw() (st.busy=true, before the await) re-enters
   *  teacherThreadHtml synchronously, which would otherwise see st.thread still null and call loadThread
   *  again on the same render frame -- an infinite loop before the fetch ever resolves. */
  let loadingThread = false;
  async function loadThread(org, learnerId, markRead) {
    if (loadingThread) return;
    loadingThread = true;
    st.busy = true; ctx.redraw();
    const r = await ctx.sync.rpc('message_thread', { p_org: org, p_learner: learnerId, p_since: 0 });
    st.busy = false;
    st.thread = r.ok && Array.isArray(r.data) ? r.data : [];
    st.msg = r.ok ? '' : errText(r.error);
    if (r.ok && markRead) {
      // Marks what we received, not what we sent — message_mark_read does that distinction server-side.
      // Called only when the thread is actually being shown, never from the background unread poll.
      await ctx.sync.rpc('message_mark_read', { p_org: org, p_learner: learnerId });
      await refreshUnread();
    }
    loadingThread = false;
    ctx.redraw();
  }

  let held = false;   // the database has no chat (it is held back from the live project): asked once, not every 30 s
  async function refreshUnread() {
    if (!ctx.sync.configured() || !ctx.sync.signedIn()) {
      if (st.unread !== null) { st.unread = null; ctx.redraw(); }
      return;
    }
    if (held) return;
    const r = await ctx.sync.rpc('message_unread');
    if (r.error === 'missing') held = true;
    const next = r.ok && Array.isArray(r.data)
      ? r.data.reduce((sum, row) => sum + Number(row.unread || 0), 0)
      : (st.unread || 0);
    // redraw() re-enters settings(), which calls back into refreshMenu() -- only redraw when the number
    // actually changed, or this becomes an infinite render loop the moment the count stabilises.
    const changed = next !== st.unread;
    st.unread = next;
    if (changed) ctx.redraw();
  }

  async function send(org, learnerId, body) {
    const text = String(body || '').trim();
    if (!text) return;
    st.busy = true; st.msg = ''; ctx.redraw();
    const r = await ctx.sync.rpc('message_send', { p_org: org, p_learner: learnerId, p_body: text });
    st.busy = false;
    const row = r.ok && Array.isArray(r.data) ? r.data[0] : null;
    if (!r.ok) { st.msg = errText(r.error); st.msgKind = 'bad'; ctx.redraw(); return; }
    if (!row || !row.ok) { st.msg = errText(row ? row.reason : 'server'); st.msgKind = 'bad'; ctx.redraw(); return; }
    const composer = ctx.app.querySelector('[data-chat-compose]');
    if (composer) composer.value = '';
    st.draft = '';
    await loadThread(org, learnerId, false);
  }

  /* ---------------------------------------------------------------- markup (no message body here — see paintBodies) */

  function banner() {
    return `<div class="chatbanner" role="note">
      <p class="hint tiny">${cc('bannerStored')}</p>
      <p class="hint tiny">${cc('bannerReport')}</p>
    </div>`;
  }

  function reportForm(messageId) {
    // dataset values are always strings; message ids arrive from JSON as numbers -- compare as strings or
    // this never matches and the report form silently never renders.
    if (!st.report || String(st.report.messageId) !== String(messageId)) return '';
    // A successful submit keeps st.report around (with done:true) just long enough to show the
    // confirmation; clearing it immediately would hide the message in the same redraw that produces it.
    if (st.report.done) {
      return `<p class="acctmsg ok" role="status">${esc(cc('reportSent'))}</p>`;
    }
    return `<form data-chat-form="report" data-mid="${esc(messageId)}" class="acctform reportform">
      <label for="reportReason${esc(messageId)}">${cc('reportReason')}</label>
      <select id="reportReason${esc(messageId)}" name="reason">
        ${REASONS.map(r => `<option value="${r}">${esc(cc('reason_' + r))}</option>`).join('')}
      </select>
      <label for="reportNote${esc(messageId)}">${cc('reportNoteLabel')}</label>
      <textarea id="reportNote${esc(messageId)}" name="note" rows="2" maxlength="1000" required
        placeholder="${esc(cc('reportNotePlaceholder'))}"></textarea>
      <div class="acctrow">
        <button class="primary small" type="submit"${st.reportBusy ? ' disabled' : ''}>${cc('reportSend')}</button>
        <button class="ghost small" type="button" data-chat="report-cancel">${cc('reportCancel')}</button>
      </div>
      ${st.reportMsg ? `<p class="acctmsg bad" role="status">${esc(st.reportMsg)}</p>` : ''}
    </form>`;
  }

  /** One message row. The body itself is an empty slot — paintBodies() fills it with textContent. */
  function messageRow(m) {
    return `<li class="msgrow ${m.mine ? 'mine' : 'theirs'}" data-mid="${esc(m.id)}">
      <div class="bubble" id="message-${esc(m.id)}">
        <span class="mbody" data-mbody></span>
        <span class="mtime">${esc(timeOf(m.created_at))}${m.mine && m.read_at ? ` · ${esc(cc('seen'))}` : ''}</span>
      </div>
      <button class="ghost tiny" data-chat="report" aria-describedby="message-${esc(m.id)}" data-mid="${esc(m.id)}">${cc('report')}</button>
      ${reportForm(m.id)}
    </li>`;
  }

  function threadBody(org, learnerId) {
    if (st.thread === null) return `<p class="hint">…</p>`;
    const msg = st.msg ? `<p class="acctmsg ${st.msgKind}" role="status">${esc(st.msg)}</p>` : '';
    if (!st.thread.length) {
      return `${banner()}<p class="hint">${cc('empty')}</p>${composer(org, learnerId)}${msg}`;
    }
    let lastDay = null, rows = '';
    st.thread.forEach(m => {
      const dk = dayKey(m.created_at);
      if (dk !== lastDay) { rows += `<li class="daysep"><span>${esc(dk)}</span></li>`; lastDay = dk; }
      rows += messageRow(m);
    });
    return `${banner()}<ul class="chatlist" data-chat-thread data-org="${esc(org)}" data-learner="${esc(learnerId)}">${rows}</ul>
      ${composer(org, learnerId)}${msg}`;
  }

  function composer(org, learnerId) {
    return `<form data-chat-form="send" data-org="${esc(org)}" data-learner="${esc(learnerId)}" class="acctform chatcompose">
      <label for="chatBody" class="visually-hidden">${cc('composePlaceholder')}</label>
      <textarea id="chatBody" data-chat-compose name="body" rows="2" maxlength="2000"
        placeholder="${esc(cc('composePlaceholder'))}"></textarea>
      <button class="primary small" type="submit"${st.busy ? ' disabled' : ''}>${cc('send')}</button>
    </form>`;
  }

  /** After every innerHTML assignment that includes thread markup, fill the body slots with textContent. */
  function paintBodies() {
    restoreDrafts();
    if (!st.thread) return;
    const byId = {};
    st.thread.forEach(m => { byId[String(m.id)] = m.body; });
    ctx.app.querySelectorAll('[data-mid]').forEach(li => {
      const slot = li.querySelector('[data-mbody]');
      const id = li.getAttribute('data-mid');
      if (slot && Object.prototype.hasOwnProperty.call(byId, id)) slot.textContent = byId[id];
    });
  }

  /** Put typed-but-unsent text back after a redraw. Assigned as .value, never through markup. */
  function restoreDrafts() {
    const c = ctx.app.querySelector('[data-chat-compose]');
    if (c && st.draft && c.value !== st.draft) c.value = st.draft;
    const f = ctx.app.querySelector('[data-chat-form=report]');
    if (!f) return;
    if (st.reportNote && f.elements.note && f.elements.note.value !== st.reportNote) f.elements.note.value = st.reportNote;
    if (st.reportReason && f.elements.reason) f.elements.reason.value = st.reportReason;
  }

  function onInput(e) {
    const el = e.target;
    if (el.matches && el.matches('[data-chat-compose]')) st.draft = el.value;
    else if (el.closest && el.closest('[data-chat-form=report]')) {
      if (el.name === 'note') st.reportNote = el.value;
      if (el.name === 'reason') st.reportReason = el.value;
    }
  }

  /* ---------------------------------------------------------------- learner-side settings page */

  function learnerHtml() {
    const S = ctx.sync;
    if (!S.configured() || !S.signedIn()) {
      return `<section class="setcard"><h3>${cc('title')}</h3><p class="hint">${cc('signInFirst')}</p></section>`;
    }
    if (st.orgs === null) return `<section class="setcard"><h3>${cc('title')}</h3><p class="hint">…</p></section>`;
    if (!st.orgs.length) {
      return `<section class="setcard"><h3>${cc('title')}</h3><p class="hint">${cc('noSchool')}</p></section>`;
    }
    if (!st.org) {
      return `<section class="setcard"><h3>${cc('title')}</h3>
        <p class="hint">${cc('pickSchool')}</p>
        <ul class="linklist">${st.orgs.map(o => `<li>
            <button class="ghost small" data-chat="pick-org" data-org="${esc(o.org_id)}">${esc(o.name)}</button>
          </li>`).join('')}</ul></section>`;
    }
    const org = st.orgs.find(o => o.org_id === st.org);
    const S2 = ctx.sync.session();
    const me = S2 && S2.user ? S2.user.id : null;
    return `<section class="setcard" aria-labelledby="chathead">
      <h3 id="chathead">${esc(org ? org.name : cc('title'))}</h3>
      ${threadBody(st.org, me)}
    </section>`;
  }

  /** Teacher side: embedded in school.js's detail panel for the currently picked learner. */
  function teacherThreadHtml(org, learnerId) {
    if (!org || !learnerId) return '';
    if (!st.thread || st.lastOrg !== org || st.lastLearner !== learnerId) {
      // A different pair than what's loaded: fetch, but don't block the surrounding roster render.
      st.lastOrg = org; st.lastLearner = learnerId; st.thread = null;
      loadThread(org, learnerId, true);
      return `<h4>${cc('title')}</h4><p class="hint">…</p>`;
    }
    return `<h4>${cc('title')}</h4>${threadBody(org, learnerId)}`;
  }

  /* ---------------------------------------------------------------- wiring */

  async function onClick(e) {
    const b = e.target.closest('[data-chat]');
    if (!b) return;
    e.preventDefault();
    const act = b.dataset.chat;
    if (act === 'pick-org') {
      st.org = b.dataset.org; st.thread = null; ctx.redraw();
      const S2 = ctx.sync.session();
      if (S2 && S2.user) await loadThread(st.org, S2.user.id, true);
      return;
    }
    if (act === 'report') {
      st.report = { messageId: b.dataset.mid }; st.reportMsg = ''; st.reportNote = ''; st.reportReason = ''; ctx.redraw();
      const ta = ctx.app.querySelector(`#reportNote${CSS.escape(b.dataset.mid)}`);
      if (ta) ta.focus();
      return;
    }
    if (act === 'report-cancel') { st.report = null; st.reportMsg = ''; st.reportNote = ''; st.reportReason = ''; ctx.redraw(); return; }
  }

  async function onSubmit(form) {
    const data = new FormData(form);
    if (form.dataset.chatForm === 'send') {
      await send(form.dataset.org, form.dataset.learner, String(data.get('body') || ''));
      return;
    }
    if (form.dataset.chatForm === 'report') {
      // form.dataset.mid is a string (DOM datasets always are); message_report_create's p_message is bigint,
      // so send a number -- PostgREST/Postgres should not be relied on to cast a bare JSON string for us.
      const mid = Number(form.dataset.mid);
      const reason = String(data.get('reason') || 'other');
      const note = String(data.get('note') || '').trim();
      if (!note) return; // required explanation — kept low-friction, but never empty
      st.reportBusy = true; ctx.redraw();
      const r = await ctx.sync.rpc('message_report_create', { p_message: mid, p_reason: reason, p_note: note });
      st.reportBusy = false;
      if (r.ok) { st.report.done = true; st.reportMsg = ''; st.reportNote = ''; st.reportReason = ''; }
      else { st.reportMsg = errText(r.error); }
      ctx.redraw();
      return;
    }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', onClick);
    ctx.app.addEventListener('input', onInput);
    ctx.app.addEventListener('change', onInput);
    ctx.app.addEventListener('submit', e => {
      const f = e.target.closest('[data-chat-form]');
      if (f) { e.preventDefault(); onSubmit(f); }
    });
    // No faster than every 30s (WORKPLAN S1 item 4). A small count query, safe to run for the app's lifetime.
    setInterval(() => { if (ctx.sync.configured() && ctx.sync.signedIn()) refreshUnread(); }, 30000);
  }

  /** Called when the learner opens settings. Mirrors school.js's refreshLearner. */
  async function refreshMenu() {
    if (!ctx.sync.configured() || !ctx.sync.signedIn()) return;
    await refreshUnread();
  }

  /** Called when the learner opens the chat page. `force` is for after a change the learner just made.
   *  Without the loaded-once guard, settings('chat') -> refreshThread() -> loadThread() -> redraw() ->
   *  settings('chat') again is an infinite fetch loop -- the same hazard school.js's refreshLearner guards
   *  against, and the reason the thread detached from the DOM mid-click the first time this was tried. */
  let threadLoading = false;
  async function refreshThread(force) {
    if (!ctx.sync.configured() || !ctx.sync.signedIn()) return;
    if (threadLoading) return;
    threadLoading = true;
    try {
      if (st.orgs === null) await loadOrgs();
      if (st.org) {
        if (st.thread === null || force) {
          const S2 = ctx.sync.session();
          if (S2 && S2.user) await loadThread(st.org, S2.user.id, true);
        }
      } else {
        ctx.redraw();
      }
    } finally { threadLoading = false; }
  }

  /** Signing out must not leave the next person looking at someone else's thread. */
  function forget() {
    st.orgs = null; st.org = null; st.thread = null; st.unread = null; st.report = null; st.msg = '';
    st.draft = ''; st.reportNote = ''; st.reportReason = '';   // the next person must not inherit a half-typed message
  }

  root.DSChat = { init, learnerHtml, teacherThreadHtml, paintBodies, refreshMenu, refreshThread, forget,
    unreadCount: () => st.unread };
})(typeof window !== 'undefined' ? window : globalThis);
