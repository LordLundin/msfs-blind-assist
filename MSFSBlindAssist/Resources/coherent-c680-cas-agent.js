// coherent-c680-cas-agent.js — MSFSBA in-page agent for the Skyward Citation Sovereign+ PFD's
// crew alerting system list (Working Title G3000 "CAS display 2"). Installed by
// CoherentDisplayClient through Runtime.evaluate (no injection) and polled through the shared
// __MSFSBA_DISP.scrape() contract. Also the airspeed tape's colour bands, read on demand
// (speedBands(), Shift+5) over the same socket: the view allows one ([C680-4]).
//
// Measured 2026-09-09/10 on the live aircraft: the list is .full-cas-display-2-list, each row
// .cas-display-2-msg; a live row carries cas-display-2-msg-visible and its severity as
// cas-display-2-msg-warning / -caution / -advisory (a new unacknowledged caution also carries
// -new, an acknowledged one -acked); an empty slot is display:none with no text.
// ES5 ONLY (Chromium 49). Returns "MSFSBA_DISP_INSTALLED".
(function () {
  "use strict";
  var A = {}; A.VERSION = 1;
  var CAS_LIST = ".full-cas-display-2-list", CAS_ROW = ".cas-display-2-msg";
  function txt(e) { return (e.innerText || e.textContent || "").replace(/\s+/g, " ").trim(); }
  function severity(e) {
    var c = " " + String(e.className) + " ";
    if (c.indexOf("cas-display-2-msg-warning") >= 0) return "warning";
    if (c.indexOf("cas-display-2-msg-caution") >= 0) return "caution";
    if (c.indexOf("cas-display-2-msg-advisory") >= 0) return "advisory";
    return "status";
  }
  A.cas = function () {
    try {
      var list = document.querySelector(CAS_LIST);
      if (!list) return JSON.stringify({ ok: true, rows: [] });
      var out = []; var rows = list.querySelectorAll(CAS_ROW);
      for (var i = 0; i < rows.length; i++) {
        var r = rows[i]; var rect = r.getBoundingClientRect();
        if (rect.width === 0 || rect.height === 0) continue;
        var t = txt(r); if (!t) continue;
        out.push({ cls: severity(r), text: t });
      }
      return JSON.stringify({ ok: true, rows: out });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e), rows: [] }); }
  };
  // The shared contract: "warning: ENGINE FIRE L" rows, one per message.
  A.scrape = function () {
    var r = JSON.parse(A.cas()); var rows = [];
    for (var i = 0; i < r.rows.length; i++) rows.push(r.rows[i].cls + ": " + r.rows[i].text);
    return JSON.stringify({ ok: r.ok, rows: rows, error: r.error });
  };
  // ---- The airspeed tape's colour bands (Shift+5), read on demand -------------------------------------
  // The bands are the aircraft's PANEL.XML <AirspeedIndicator><ColorRanges>, which the PFD parses into
  // instrumentConfig.airspeedIndicator.colorRangeDefinitions (WT PFD.js ColorRangeConfig): per band a colour
  // and two endpoint factories. An AoA endpoint is the PFD's own estimate, sqrt(normAoaIasCoef / normAoa),
  // from the PFD instrument pane's DefaultAoaDataProvider (garminsdk.js): the coefficient is smoothed
  // normAoa x IAS squared, null on the ground or with the AoA or ADC failed, when the PFD draws no AoA band.
  // Each endpoint is resolved against that provider exactly as the tape does and destroyed after; an
  // endpoint this context cannot resolve (another type) reads null. Measured 2026-12-11 on MSFS 2020 at
  // the gate: bands Yellow, Red, BarberPole; the left pane is PfdInstrumentContainer; coefficient null.
  A.speedBands = function () {
    try {
      var el = document.querySelector("wtg3000-pfd"), inst = el && (el.fsInstrument || el.instrument);
      if (!inst) return JSON.stringify({ ok: false, error: "no wtg3000-pfd" });
      var cfg = inst.instrumentConfig && inst.instrumentConfig.airspeedIndicator;
      var defs = cfg && cfg.colorRangeDefinitions;
      if (!defs) return JSON.stringify({ ok: false, error: "no airspeed colour bands" });
      var pc = inst.displayPaneContainerRef && inst.displayPaneContainerRef.instance, aoa = null;
      var panes = ["leftPaneRef", "rightPaneRef"];
      for (var p = 0; p < panes.length && !aoa; p++) {
        try { var v = pc[panes[p]].instance.activeView.get(); if (v && v.aoaDataProvider) aoa = v.aoaDataProvider; } catch (x) { }
      }
      if (!aoa) return JSON.stringify({ ok: false, error: "no PFD AoA data" });
      var coef = aoa.normAoaIasCoef.get();
      var ctx = { normAoaIasCoef: aoa.normAoaIasCoef, estimateIasFromNormAoa: function (n) { return aoa.estimateIasFromNormAoa(n); } };
      function resolve(factory) {
        try {
          var r = factory(ctx), raw = r && r.value, n = typeof raw === "number" ? raw : raw && typeof raw.get === "function" ? raw.get() : NaN;
          if (r && typeof r.destroy === "function") r.destroy();
          return typeof n === "number" && isFinite(n) ? n : null;
        } catch (x) { return null; }
      }
      var bands = [];
      for (var i = 0; i < defs.length; i++) bands.push({ color: String(defs[i].color), min: resolve(defs[i].minimum), max: resolve(defs[i].maximum) });
      var ground = false; try { ground = !!aoa.isOnGround.get(); } catch (x) { }
      var failed = false; try { failed = !!aoa.isDataFailed.get(); } catch (x) { }
      return JSON.stringify({ ok: true, coef: coef === null || coef === undefined ? null : coef, onGround: ground, failed: failed, bands: bands });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
  };
  window.__MSFSBA_C680_CAS = A; window.__MSFSBA_DISP = A;
  return "MSFSBA_DISP_INSTALLED";
})();
