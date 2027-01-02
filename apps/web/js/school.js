/* Driving-school links: the learner's consent panel, and the teacher view (ADR-0011).
 *
 * This file holds no authorisation of its own. Every call goes to a database function that checks whether
 * the caller may do the thing; hiding a button here is a courtesy to the user, never a control. */
(function (root) {
  'use strict';
  const D = root.DS;
  let ctx = null;

  // learner side
  const st = { code: '', pending: null, busy: false, msg: '', msgKind: '', links: null, share: null, log: null, messages: null, showLog: false };
  // teacher side
  const TV = { orgs: null, org: null, roster: null, rosterErr: '', picked: null, detail: null, detailErr: '', exams: null, code: '', busy: false, msg: '', note: '' };
  const tv = Object.assign({}, TV);

  const sc = k => ctx.t(D.UI.school[k]);
  const tc = k => ctx.t(D.UI.teacher[k]);
  const esc = s => String(s === null || s === undefined ? '' : s)
    .replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const pct = x => (x === null || x === undefined ? null : Math.round(Number(x) * 100));
  const day = s => (s ? new Date(s).toLocaleDateString(ctx.lang()) : '');
  const errText = code => ctx.t(D.UI.acct.err[code] || D.UI.acct.err.server);

  /* ---------------------------------------------------------------- learner: consent */

  async function loadLinks() {
    const [r, sh] = await Promise.all([
      ctx.sync.rpc('learner_links'),
      // Whether Provläge results are shared, per school (20261219000001). Sharing counts only if it was turned on
      // at or after the current consent - the same rule the database applies. If this cannot be read (older
      // database), the toggle is simply not shown: no guess either way.
      ctx.sync.table('learner_link?select=org_id,consented_at,share_exams_at')
    ]);
    st.links = r.ok && Array.isArray(r.data) ? r.data : [];
    st.share = null;
    if (sh.ok && Array.isArray(sh.data)) {
      st.share = {};
      sh.data.forEach(x => { st.share[x.org_id] = !!x.share_exams_at && Date.parse(x.share_exams_at) >= Date.parse(x.consented_at); });
    }
    return st.links;
  }

  async function loadLog() {
    const [log, notes, tasks] = await Promise.all([
      ctx.sync.table('access_log?select=action,at,org_id&order=at.desc&limit=25'),
      ctx.sync.table('teacher_note?select=body,created_at&order=created_at.desc&limit=10'),
      ctx.sync.table('assignment?select=kind,area,created_at&order=created_at.desc&limit=10')
    ]);
    st.log = log.ok ? log.data : [];
    st.messages = { notes: notes.ok ? notes.data : [], tasks: tasks.ok ? tasks.data : [] };
  }

  const ACTION_TEXT = { detail_read: 'actDetail', note_sent: 'actNote', assignment_sent: 'actAssign',
    consent_given: 'actConsent', consent_revoked: 'actRevoke',
    exams_read: 'actExams', exam_sharing_on: 'actShareOn', exam_sharing_off: 'actShareOff' };

  /** What the learner is agreeing to, in plain words, before anything is shared. */
  function consentCard(p) {
    return `<div class="consent" role="alertdialog" aria-labelledby="cshead">
      <h4 id="cshead">${sc('consentTitle')}</h4>
      <p class="hint">${sc('consentShows')}</p>
      <ul class="cyes"><li>${sc('cShow1')}</li><li>${sc('cShow2')}</li><li>${sc('cShow3')}</li></ul>
      <p class="hint">${sc('consentNot')}</p>
      <ul class="cno"><li>${sc('cHide1')}</li><li>${sc('cHide2')}</li><li>${sc('cHide3')}</li></ul>
      <p class="hint tiny">${sc('consentWarn')}</p>
      <p class="hint tiny">${sc('consentStaff')}</p>
      <div class="acctrow">
        <button class="primary small" data-school="consent-yes"${st.busy ? ' disabled' : ''}>${sc('consentYes')}</button>
        <button class="ghost small" data-school="consent-no">${sc('consentNo')}</button>
      </div>
    </div>`;
  }

  function learnerHtml() {
    const S = ctx.sync;
    if (!S.configured() || !S.signedIn()) {
      return `<section class="setcard"><h3>${sc('title')}</h3><p class="hint">${sc('signInFirst')}</p></section>`;
    }
    const msg = st.msg ? `<p class="acctmsg ${st.msgKind}" role="status">${esc(st.msg)}</p>` : '';
    if (st.pending) return `<section class="setcard"><h3>${sc('title')}</h3>${consentCard(st.pending)}${msg}</section>`;

    const live = (st.links || []).filter(l => !l.revoked_at);
    const list = live.length
      ? `<ul class="linklist">${live.map(l => `<li>
          <div><b>${esc(l.name)}</b><br><small class="muted">${sc('sharedSince')} ${day(l.consented_at)}</small></div>
          <button class="ghost small" data-school="revoke" data-org="${esc(l.org_id)}">${sc('revoke')}</button>
          ${st.share && l.org_id in st.share ? `<div class="examshare" data-school-examshare="${st.share[l.org_id] ? 'on' : 'off'}">
            <small class="muted">${sc(st.share[l.org_id] ? 'examsShared' : 'examsNotShared')}</small>
            <button class="ghost small" data-school="share-exams" data-org="${esc(l.org_id)}" data-on="${st.share[l.org_id] ? '0' : '1'}"${st.busy ? ' disabled' : ''}>${sc(st.share[l.org_id] ? 'examsStop' : 'examsShare')}</button>
          </div>` : ''}
        </li>`).join('')}</ul>
        <p class="hint tiny">${sc('selfReported')}</p>`
      : `<p class="hint">${sc('none')}</p>`;

    const messages = st.messages && (st.messages.notes.length || st.messages.tasks.length)
      ? `<h4>${sc('fromSchool')}</h4><ul class="msglist">
          ${st.messages.tasks.map(t => `<li><small class="muted">${day(t.created_at)}</small> ${esc(tc('assignArea'))} ${esc(t.area || '')}</li>`).join('')}
          ${st.messages.notes.map(n => `<li><small class="muted">${day(n.created_at)}</small> ${esc(n.body)}</li>`).join('')}
        </ul>` : '';

    const log = st.showLog
      ? (st.log && st.log.length
          ? `<ul class="loglist">${st.log.map(e => `<li><small class="muted">${day(e.at)}</small> ${ctx.t(D.UI.school[ACTION_TEXT[e.action]] || D.UI.school.actDetail)}</li>`).join('')}</ul>`
          : `<p class="hint">${sc('noLooks')}</p>`)
      : '';

    return `<section class="setcard" aria-labelledby="schoolhead">
      <h3 id="schoolhead">${sc('title')}</h3>
      ${list}
      ${messages}
      <form data-school-form="join" class="acctform">
        <label for="joinCode">${sc('haveCode')}</label>
        <input id="joinCode" name="code" maxlength="12" autocomplete="off" spellcheck="false" placeholder="XXXXX-XXXXX" required value="${esc(st.code)}">
        <button class="primary small" type="submit"${st.busy ? ' disabled' : ''}>${sc('connect')}</button>
      </form>
      <button class="ghost small" data-school="log">${sc('whoLooked')}</button>
      ${log}${msg}
    </section>`;
  }

  /** Typing a code shares nothing. It opens the consent panel; only "yes" there redeems the code, and redeeming is
   *  what connects the school. */
  function askConsent(code) {
    st.code = String(code || '').trim(); st.msg = '';
    if (!st.code) return;
    st.pending = { code: st.code }; ctx.redraw();
    const b = ctx.app.querySelector('[data-school=consent-no]'); if (b) b.focus();
  }

  async function joinWithCode(code) {
    st.busy = true; st.msg = ''; ctx.redraw();
    const r = await ctx.sync.rpc('learner_redeem_invite', { p_code: code });
    st.busy = false;
    const row = r.ok && Array.isArray(r.data) ? r.data[0] : null;
    if (!r.ok) { st.msg = errText(r.error); st.msgKind = 'bad'; ctx.redraw(); return; }   // the panel stays, to try again
    st.pending = null;
    if (!row || !row.ok) {
      st.msg = row && row.reason === 'rate_limited' ? sc('errMany') : sc('errBad');
      st.msgKind = 'bad'; ctx.redraw(); return;
    }
    st.code = '';
    await Promise.all([loadLinks(), st.showLog ? loadLog() : Promise.resolve()]);
    st.msg = ''; ctx.redraw();
  }

  /* ---------------------------------------------------------------- teacher */

  async function loadOrgs() {
    const r = await ctx.sync.rpc('org_mine');
    tv.orgs = r.ok && Array.isArray(r.data) ? r.data : [];
    if (!tv.org && tv.orgs.length) tv.org = tv.orgs[0].org_id;
    return tv.orgs;
  }

  async function loadRoster() {
    if (!tv.org) { tv.roster = []; return; }
    const r = await ctx.sync.rpc('org_roster', { p_org: tv.org });
    tv.roster = r.ok && Array.isArray(r.data) ? r.data : [];
    tv.rosterErr = r.ok ? '' : errText(r.error);      // "could not read" must never look like "nobody here"
  }

  async function loadDetail(learner) {
    tv.picked = learner;
    tv.detail = null; tv.detailErr = ''; tv.exams = null; ctx.redraw();
    const [r, ex] = await Promise.all([
      ctx.sync.rpc('org_learner_detail', { p_org: tv.org, p_learner: learner }),
      ctx.sync.rpc('org_learner_exams', { p_org: tv.org, p_learner: learner })
    ]);
    if (tv.picked !== learner) return;   // the teacher picked someone else meanwhile
    tv.detail = r.ok && Array.isArray(r.data) ? r.data[0] : null;
    tv.detailErr = r.ok ? '' : errText(r.error);
    // null = could not be read (then the section is left out); otherwise { shared, results } from the server
    tv.exams = ex.ok && ex.data && typeof ex.data.shared === 'boolean' && Array.isArray(ex.data.results) ? ex.data : null;
    ctx.redraw();
  }

  const statusOf = row => {
    if (row.answered === null || !row.answered) return 'noPractice';
    if (row.readiness !== null && Number(row.readiness) >= 0.9) return 'ready';
    if (!row.streak) return 'inactive';
    return 'inProgress';
  };

  function kpis() {
    if (tv.rosterErr) return '';
    const r = tv.roster || [];
    const withFigure = r.filter(x => x.readiness !== null && x.answered);
    const avg = withFigure.length ? Math.round(withFigure.reduce((s, x) => s + Number(x.readiness), 0) / withFigure.length * 100) : null;
    return `<div class="kpis">
      <div><small>${tc('students')}</small><b>${r.length}</b></div>
      <div><small>${tc('avgReady')}</small><b>${avg === null ? '–' : avg + '%'}</b></div>
      <div><small>${tc('readyForTest')}</small><b>${withFigure.filter(x => Number(x.readiness) >= 0.9).length}</b></div>
      <div><small>${tc('needsHelp')}</small><b>${withFigure.filter(x => Number(x.readiness) < 0.5).length}</b></div>
    </div>`;
  }

  function rosterList() {
    const r = tv.roster || [];
    if (tv.rosterErr) return `<p class="acctmsg bad" role="alert" data-school-error>${esc(tv.rosterErr)}</p>`;
    if (!r.length) return `<p class="hint">${tc('noStudents')}</p>`;
    return `<ul class="roster">${r.map(x => {
      const p = pct(x.readiness);
      const stKey = statusOf(x);
      return `<li${tv.picked === x.learner_id ? ' class="on"' : ''}>
        <button data-school="pick" data-learner="${esc(x.learner_id)}">
          <span class="rname">${esc(x.display_name || '—')}</span>
          <span class="rtag ${stKey}">${tc(stKey)}</span>
          <span class="rmeta">${p === null ? tc('tooLittle') : p + '%'} · <span class="streakicon">${window.DSStart.icon('flame')}</span>${x.streak || 0} · ${x.last_active ? day(x.last_active) : '–'}</span>
          <span class="prog"><i style="width:${p === null ? 0 : p}%"></i></span>
        </button></li>`;
    }).join('')}</ul>`;
  }

  /** Server-marked Provläge results the learner chose to share. Shown apart from the practice figures, which stay
   *  "self-reported": these were computed on the server. Nothing is drawn when there is nothing to show. */
  function examsSection() {
    const e = tv.exams;
    if (!e) return '';
    if (!e.shared) return `<section class="texams" data-school-exams="not-shared"><h4>${tc('examsTitle')}</h4><p class="hint tiny">${tc('examsNotShared')}</p></section>`;
    if (!e.results.length) return `<section class="texams" data-school-exams="none"><h4>${tc('examsTitle')}</h4><p class="hint tiny">${tc('examsNone')}</p></section>`;
    return `<section class="texams" data-school-exams="shared"><h4>${tc('examsTitle')}</h4>
      <ul class="examlist">${e.results.map(x => `<li data-school-exam>
        <small class="muted">${day(x.finished_at)}</small> <b>${Number(x.score)}/${Number(x.total)}</b>
        <span class="${x.passed ? 'pass' : 'fail'}">${tc(x.passed ? 'examPassed' : 'examFailed')}</span></li>`).join('')}</ul>
      <p class="hint tiny">${tc('examsNote')}</p></section>`;
  }

  function detailPanel() {
    if (!tv.picked) return `<p class="hint">${tc('leaveNote')}</p>`;
    const d = tv.detail;
    if (tv.detailErr) return `<p class="acctmsg bad" role="alert" data-school-error>${esc(tv.detailErr)}</p>`;
    if (!d) return `<p class="hint">…</p>`;
    const s = d.summary || {};
    const areas = s.areas || {}, att = s.area_attempts || {};
    const rows = Object.keys(areas).map(a => {
      const enough = (att[a] || 0) >= 5;
      const p = pct(areas[a]);
      return `<li><div class="arow"><span>${esc(ctx.t(root.DSBank.areas[a]) || a)}</span>
        <b>${enough ? p + '%' : `<span class="muted">${tc('tooLittle')}</span>`}</b></div>
        <div class="prog"><i style="width:${enough ? p : 0}%"></i></div></li>`;
    }).join('');
    const weak = Object.keys(areas).filter(a => (att[a] || 0) >= 5).sort((x, y) => areas[x] - areas[y])[0];
    return `<div class="tdetail">
      <h3>${esc(d.display_name || '—')} <span class="big">${s.readiness === undefined || s.readiness === null ? tc('tooLittle') : pct(s.readiness) + '%'}</span></h3>
      <p class="hint tiny">${tc('lastActive')}: ${s.last_active ? day(s.last_active) : tc('noPractice')} · ${tc('seenBy')}</p>
      <h4>${tc('areas')}</h4>
      <ul class="arealist">${rows}</ul>
      ${examsSection()}
      <div class="tactions">
        <div>
          <h4>${tc('assign')}</h4>
          ${weak ? `<p class="hint tiny">${tc('weakest')}: <b>${esc(ctx.t(root.DSBank.areas[weak]) || weak)}</b></p>` : ''}
          ${weak ? `<button class="ghost small" data-school="assign" data-kind="practice_area" data-area="${esc(weak)}">${tc('assignArea')} ${esc(ctx.t(root.DSBank.areas[weak]) || weak)}</button>` : ''}
          <button class="ghost small" data-school="assign" data-kind="exam">${tc('assignExam')}</button>
          <button class="ghost small" data-school="assign" data-kind="intersection">${tc('assignCross')}</button>
        </div>
        <div>
          <h4><label for="studentNote">${tc('note')}</label></h4>
          <form data-school-form="note" class="acctform">
            <textarea id="studentNote" name="body" rows="3" maxlength="1000" placeholder="${esc(tc('notePlaceholder'))}"></textarea>
            <button class="primary small" type="submit"${tv.busy ? ' disabled' : ''}>${tc('send')}</button>
          </form>
        </div>
      </div>
      <div class="tchat">${root.DSChat.teacherThreadHtml(tv.org, tv.picked)}</div>
    </div>`;
  }

  function teacherHtml() {
    const msg = tv.msg ? `<p class="acctmsg ok" role="status">${esc(tv.msg)}</p>` : '';
    if (!tv.orgs) return `<section class="settings"><p class="hint">…</p></section>`;
    if (!tv.orgs.length) {
      return `<section class="settings">
        <div class="setbar"><button class="ghost" data-act="back-settings">${tc('back')}</button><h2 tabindex="-1" id="sethead">${tc('title')}</h2></div>
        <section class="setcard">
          <p class="hint">${tc('createOrJoin')}</p>
          <form data-school-form="create" class="acctform">
            <label for="orgName">${tc('createLabel')}</label>
            <input id="orgName" name="name" maxlength="80" required>
            <button class="primary small" type="submit"${tv.busy ? ' disabled' : ''}>${tc('create')}</button>
          </form>
        </section>${msg}</section>`;
    }
    const org = tv.orgs.find(o => o.org_id === tv.org) || tv.orgs[0];
    return `<section class="settings teacher">
      <div class="setbar"><button class="ghost" data-act="back-settings">${tc('back')}</button><h2 tabindex="-1" id="sethead">${esc(org.name)}</h2></div>
      <p class="hint tiny">${tc('selfReported')}</p>
      ${kpis()}
      <div class="tgrid">
        <section class="setcard">
          <h3>${tc('myStudents')}</h3>
          ${rosterList()}
          <div class="acctrow">
            <button class="ghost small" data-school="invite" data-kind="learner">${tc('invite')}</button>
            ${org.role === 'owner' ? `<button class="ghost small" data-school="invite" data-kind="staff">${tc('inviteStaff')}</button>` : ''}
          </div>
          ${tv.code ? `<p class="codebox"><code>${esc(tv.code)}</code></p><p class="hint tiny">${tc('codeShown')}</p>` : ''}
        </section>
        <section class="setcard">${detailPanel()}</section>
      </div>${msg}</section>`;
  }

  /* ---------------------------------------------------------------- wiring */

  async function onClick(e) {
    const b = e.target.closest('[data-school]');
    if (!b) return;
    e.preventDefault();
    const act = b.dataset.school;
    if (act === 'log') {
      st.showLog = !st.showLog;
      // Always refetch: a cached log would tell the learner nobody has looked when someone just did.
      if (st.showLog) { await loadLog(); }
      ctx.redraw(); return;
    }
    if (act === 'consent-no') { st.pending = null; st.code = ''; st.msg = ''; ctx.redraw(); return; }
    if (act === 'consent-yes') { if (st.pending) await joinWithCode(st.pending.code); return; }
    if (act === 'revoke') {
      const r = await ctx.sync.rpc('learner_revoke', { p_org: b.dataset.org });
      if (!r.ok) { st.msg = errText(r.error); st.msgKind = 'bad'; }
      else { await Promise.all([loadLinks(), st.showLog ? loadLog() : Promise.resolve()]); st.msg = ''; }
      ctx.redraw(); return;
    }
    if (act === 'share-exams') {
      st.busy = true; ctx.redraw();
      const r = await ctx.sync.rpc('learner_set_exam_sharing', { p_org: b.dataset.org, p_share: b.dataset.on === '1' });
      st.busy = false;
      if (!r.ok) { st.msg = errText(r.error); st.msgKind = 'bad'; }
      else { await Promise.all([loadLinks(), st.showLog ? loadLog() : Promise.resolve()]); st.msg = ''; }
      ctx.redraw(); return;
    }
    if (act === 'pick') { await loadDetail(b.dataset.learner); return; }
    if (act === 'invite') {
      tv.busy = true; ctx.redraw();
      const r = await ctx.sync.rpc('org_invite_create', { p_org: tv.org, p_kind: b.dataset.kind, p_days: 14 });
      tv.busy = false;
      if (r.ok) { tv.code = r.data; tv.msg = ''; } else { tv.msg = errText(r.error); }
      ctx.redraw(); return;
    }
    if (act === 'assign') {
      const r = await ctx.sync.rpc('org_assignment_create',
        { p_org: tv.org, p_learner: tv.picked, p_kind: b.dataset.kind, p_area: b.dataset.area || null });
      tv.msg = r.ok ? tc('sent') : errText(r.error);
      ctx.redraw(); return;
    }
  }

  async function onSubmit(form) {
    const data = new FormData(form);
    if (form.dataset.schoolForm === 'join') { askConsent(data.get('code')); return; }
    if (form.dataset.schoolForm === 'create') {
      tv.busy = true; ctx.redraw();
      const r = await ctx.sync.rpc('org_create', { p_name: String(data.get('name') || '') });
      tv.busy = false;
      if (!r.ok) { tv.msg = errText(r.error); ctx.redraw(); return; }
      tv.orgs = null; tv.org = r.data;
      await loadOrgs(); await loadRoster(); ctx.redraw(); return;
    }
    if (form.dataset.schoolForm === 'note') {
      const body = String(data.get('body') || '').trim();
      if (!body) return;
      tv.busy = true; ctx.redraw();
      const r = await ctx.sync.rpc('org_note_create', { p_org: tv.org, p_learner: tv.picked, p_body: body });
      tv.busy = false;
      tv.msg = r.ok ? tc('sent') : errText(r.error);
      ctx.redraw(); return;
    }
  }

  function init(c) {
    ctx = c;
    ctx.app.addEventListener('click', onClick);
    ctx.app.addEventListener('submit', e => {
      const f = e.target.closest('[data-school-form]');
      if (f) { e.preventDefault(); onSubmit(f); }
    });
  }

  /** Called when the learner opens settings. Fetches once per sign-in: redraw() calls settings() again,
   *  so an unguarded fetch here would loop. `force` is for after a change the learner just made. */
  let loading = false;
  async function refreshLearner(force) {
    if (!ctx.sync.configured() || !ctx.sync.signedIn()) return;
    if (loading || (st.links !== null && !force)) return;
    loading = true;
    try { await Promise.all([loadLinks(), loadLog()]); } finally { loading = false; }
    ctx.redraw();
  }

  /** Signing out must not leave the next person looking at someone else's schools. */
  function forget() {
    Object.assign(tv, TV);
    st.pending = null; st.code = ''; st.links = null; st.share = null; st.log = null; st.messages = null; st.showLog = false; st.msg = '';
  }

  async function openTeacher() {
    tv.orgs = null; tv.msg = ''; tv.code = '';
    ctx.redraw();
    await loadOrgs();
    await loadRoster();
    ctx.redraw();
  }

  root.DSSchool = { init, learnerHtml, teacherHtml, refreshLearner, openTeacher, forget,
    hasOrgs: () => !!(tv.orgs && tv.orgs.length) };
})(typeof window !== 'undefined' ? window : globalThis);
