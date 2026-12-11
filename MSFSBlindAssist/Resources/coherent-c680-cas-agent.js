// coherent-c680-cas-agent.js — MSFSBA in-page agent for the Skyward Citation Sovereign+ PFD's
// crew alerting system (Working Title G3000 "CAS display 2"). Installed by CoherentDisplayClient
// through Runtime.evaluate (no injection) and polled through the shared __MSFSBA_DISP.scrape() contract.
//
// Read from the PFD's own CAS system (msfssdk CasSystem, WTG3000 PFD.js: wtg3000-pfd → fsInstrument.casSystem;
// read 2026-12-11, MSFS 2020, WT G3000 + Skyward 1.0.7), never from the screen first: the screen shows 12 lines
// (11 split) and scrolls, so a message scrolled out of view would read as cleared ([C680-51]).
//   casActiveMessageSubject.getArray(): every message the PFD shows, in its order; each {uuid, message, priority
//     (the page's AnnunciationType), suffixes, acknowledged, acknowledgedSuffixes}. The screen text is message +
//     " " + suffixes joined by "-" (CasDisplay2.setSlot).
//   allMessages (priority → uuid → message): every active message, with .inhibited while an inhibit hides it and
//     .suppressed; activeInhibitStates: the inhibit states now set (takeoff-op-inhibit, landing-op-inhibit, ...);
//     registeredAlerts.get(uuid).inhibitedBy: the states that hide that alert.
// Rows: "cls|uuid|shown|text", "cls|uuid|new|text" (a warning or caution not acknowledged, flashing),
// "cls|uuid|hidden:state+state|text", and "inhibit|state" per active state.
// Without the CAS system (another G3000 build) the screen is read: .full-cas-display-2-list's visible
// .cas-display-2-msg rows (severity -warning / -caution / -advisory, -new while unacknowledged; measured 2026-09-10).
// ES5 ONLY (Chromium 49). Returns "MSFSBA_DISP_INSTALLED".
(function () {
  "use strict";
  var A = {}; A.VERSION = 2;
  var CAS_LIST = ".full-cas-display-2-list", CAS_ROW = ".cas-display-2-msg";
  function txt(e) { return (e.innerText || e.textContent || "").replace(/\s+/g, " ").trim(); }
  function clean(s) { return String(s).replace(/[|\r\n]+/g, " ").replace(/\s+/g, " ").trim(); }
  function severity(e) {
    var c = " " + String(e.className) + " ";
    if (c.indexOf("cas-display-2-msg-warning") >= 0) return "warning";
    if (c.indexOf("cas-display-2-msg-caution") >= 0) return "caution";
    if (c.indexOf("cas-display-2-msg-advisory") >= 0) return "advisory";
    return "status";
  }
  function casSystem() {
    var el = document.querySelector("wtg3000-pfd"), inst = el && (el.fsInstrument || el.instrument);
    var cs = inst && inst.casSystem;
    return cs && cs.casActiveMessageSubject && typeof cs.casActiveMessageSubject.getArray === "function" ? cs : null;
  }
  // The page's own AnnunciationType names it (msfssdk: Warning, Caution, Advisory, SafeOp), reverse-mapped.
  function clsOf(priority) {
    var e = window.msfssdk && window.msfssdk.AnnunciationType, n = e ? e[priority] : undefined;
    if (n === "Warning") return "warning"; if (n === "Caution") return "caution"; if (n === "Advisory") return "advisory";
    return "status";
  }
  function textOf(m) { return clean((m.message || "") + (m.suffixes && m.suffixes.length ? " " + m.suffixes.join("-") : "")); }
  function isNew(m, cls) {
    if (cls !== "warning" && cls !== "caution") return false;
    if (m.suffixes && m.suffixes.length) {
      for (var i = 0; i < m.suffixes.length; i++) if (!(m.acknowledgedSuffixes && m.acknowledgedSuffixes.indexOf(m.suffixes[i]) >= 0)) return true;
      return false;
    }
    return !m.acknowledged;
  }
  function fromSystem(cs) {
    var rows = [], shown = {}, list = cs.casActiveMessageSubject.getArray();
    for (var i = 0; i < list.length; i++) {
      var m = list[i], cls = clsOf(m.priority);
      shown[m.priority + "|" + m.uuid] = true;
      rows.push(cls + "|" + clean(m.uuid) + "|" + (isNew(m, cls) ? "new" : "shown") + "|" + textOf(m));
    }
    var active = [];
    if (cs.activeInhibitStates && cs.activeInhibitStates.forEach) cs.activeInhibitStates.forEach(function (s) { active.push(String(s)); });
    if (cs.allMessages && cs.allMessages.forEach) {
      cs.allMessages.forEach(function (byUuid, priority) {
        if (!byUuid || !byUuid.forEach) return;
        byUuid.forEach(function (m, uuid) {
          if (!m || !m.inhibited || m.suppressed || shown[priority + "|" + uuid]) return;
          var def = cs.registeredAlerts && cs.registeredAlerts.get ? cs.registeredAlerts.get(uuid) : null, by = [];
          var states = (def && def.inhibitedBy) || [];
          for (var k = 0; k < states.length; k++) if (active.indexOf(states[k]) >= 0) by.push(clean(states[k]));
          rows.push(clsOf(priority) + "|" + clean(uuid) + "|hidden:" + by.join("+") + "|" + textOf(m));
        });
      });
    }
    for (var a = 0; a < active.length; a++) rows.push("inhibit|" + clean(active[a]));
    return rows;
  }
  function fromScreen() {
    var list = document.querySelector(CAS_LIST); if (!list) return [];
    var out = [], rows = list.querySelectorAll(CAS_ROW);
    for (var i = 0; i < rows.length; i++) {
      var r = rows[i], rect = r.getBoundingClientRect();
      if (rect.width === 0 || rect.height === 0) continue;
      var t = clean(txt(r)); if (!t) continue;
      var cls = severity(r), fresh = (" " + String(r.className) + " ").indexOf(" cas-display-2-msg-new ") >= 0;
      out.push(cls + "|" + t + "|" + (fresh ? "new" : "shown") + "|" + t);
    }
    return out;
  }
  A.cas = function () {
    try {
      var cs = casSystem();
      return JSON.stringify({ ok: true, source: cs ? "system" : "screen", rows: cs ? fromSystem(cs) : fromScreen() });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), rows: [] }); }
  };
  // The shared contract: one row per message (above), one per active inhibit.
  A.scrape = function () {
    var r = JSON.parse(A.cas());
    return JSON.stringify({ ok: r.ok, rows: r.rows, error: r.error });
  };
  window.__MSFSBA_C680_CAS = A; window.__MSFSBA_DISP = A;
  return "MSFSBA_DISP_INSTALLED";
})();
