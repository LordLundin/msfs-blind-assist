'use strict';
// The MFD agent's engine strip (coherent-c680-mfd-agent.js, eis()): the FLAPS, APU and ELECTRICAL groups in
// the shapes the vendor's SovereignMfdPlugins.js (1.0.7) builds them, measured live 2026-12-05 on MSFS 2020.
// jsdom has no layout, so each element's rectangle is given here; an element under display:none or the
// vendor's "hidden" class has none, as on the page.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-mfd-agent.js'), 'utf8');

// The flaps scale as the vendor renders it: the gauge container is the needle's offsetParent; the needle sits
// at left 7 / top 0 and turns about its transform-origin 5px 8px; the SVG labels sit at their x/y attributes
// in an SVG drawn from the same corner (left 7). Label boxes are 12 px high, as wide as their text.
const LABELS = [['UP', 65, 11, 20], ['1', 60, 38, 7], ['2', 42, 60, 7], ['FULL', 0, 74, 27]];
function flaps({ needle, carrot, up, noLabelBoxes }) {
  return '<div class="flaps-section"><span class="eis-title-text">FLAPS</span><div class="flaps-gauge-container">' +
    '<div class="flaps-up' + (up ? ' ' : ' hidden ') + '">UP</div>' +
    '<div class="flaps-indicator-container' + (up ? ' hidden ' : ' ') + '"><svg><path d="M 15 51 a 42 42 0 0 0 34 -44"></path>' +
    LABELS.map(([t, x, y]) => '<text x="' + x + '" y="' + y + '" font-size="12">' + t + '</text>').join('') + '</svg>' +
    '<div class="flaps-needle" style="transform: rotate3d(0, 0, 1, ' + needle + 'deg);"><svg height="8px" width="47px"></svg></div>' +
    '<div class="flaps-cyan-carrot" style="transform: rotate3d(0, 0, 1, ' + carrot + 'deg);"><svg></svg></div>' +
    '</div></div></div>' + (noLabelBoxes ? '<i id="no-label-boxes"></i>' : '');
}

function apu({ on, rpm, egt }) {
  return '<div class="apu-section"><span class="eis-title-text"' + (on ? '' : ' style="display: none;"') + '>APU</span>' +
    '<div class="apu-gauge"><div class="apu-on"' + (on ? '' : ' style="display: none;"') + '>' +
    '<div class="apu-row"><div class="apu-label">RPM%</div><div>' + rpm + '</div></div>' +
    '<div class="apu-row"><div class="apu-label">EGT°C</div>' + egt + '</div></div>' +
    '<div class="apu-off"' + (on ? ' style="display: none;"' : '') + '>APU OFF</div></div></div>';
}

function electrical({ apuGen }) {
  const row = (l, a, b) => '<div>' + a + '</div><div class="electrical-label">' + l + '</div><div class="electrical-row-right-aligned">' + b + '</div>';
  return '<div class="electrical-section"><span class="eis-title-text">ELECTRICAL</span><div class="electrical-row">' +
    row('BATT V', 28, 28) + row('BATT A', 5, 5) + row('GEN V', 0, 0) + row('GEN A', 0, 0) +
    '<div class="electrical-apu-row"' + (apuGen ? '' : ' style="display: none;"') + '><span class="electrical-label">APU</span>' +
    '<span class="electrical-apu-value-label">120<span class="electrical-label">A</span></span>' +
    '<span class="electrical-apu-value-label">28<span class="electrical-label">V</span></span></div></div></div>';
}

function hidden(e) {
  for (let n = e; n && n.nodeType === 1; n = n.parentElement) {
    if (n.style && n.style.display === 'none') return true;
    if (n.classList && n.classList.contains('hidden')) return true;
  }
  return false;
}

// Run the real agent's strip read over `html` and return its group rows by title.
function strip(html) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  const doc = window.document;
  const noLabelBoxes = !!doc.getElementById('no-label-boxes');
  const rect = (l, t, w, h) => ({ left: l, top: t, right: l + w, bottom: t + h, width: w, height: h });
  window.Element.prototype.getBoundingClientRect = function () {
    if (hidden(this)) return rect(0, 0, 0, 0);
    if (this.tagName.toLowerCase() === 'text') {
      if (noLabelBoxes) return rect(0, 0, 0, 0);   // the attribute fallback
      const [, x, y, w] = LABELS.find(([t]) => t === this.textContent);
      return rect(7 + x, y - 10, w, 12);
    }
    if (this.classList.contains('flaps-gauge-container')) return rect(0, 0, 95, 95);
    if (this.tagName.toLowerCase() === 'svg' && this.parentElement.classList.contains('flaps-indicator-container')) return rect(7, 0, 80, 80);
    return rect(0, 0, 10, 10);
  };
  for (const n of doc.querySelectorAll('.flaps-needle')) {
    Object.defineProperty(n, 'offsetParent', { get: () => n.closest('.flaps-gauge-container') });
    Object.defineProperty(n, 'offsetLeft', { get: () => 7 });
    Object.defineProperty(n, 'offsetTop', { get: () => 0 });
  }
  window.getComputedStyle = e => ({ visibility: 'visible', transformOrigin: e.classList.contains('flaps-needle') ? '5px 8px' : '' });
  global.window = window; global.document = doc; global.NodeFilter = window.NodeFilter;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  const r = JSON.parse(window.__MSFSBA_C680_EIS.eis());
  assert.strictEqual(r.ok, true, r.error);
  return Object.fromEntries(r.rows.map(s => [s.slice(0, s.indexOf(': ')), s.slice(s.indexOf(': ') + 2)]));
}

// Needle and carrot angles are the vendor's (updateFlaps / updateFlapsHandle): only the page's own transforms
// reach the agent; the labels' angles it measures from their boxes.
test('flaps at a detent read as that detent\'s label', () => {
  assert.strictEqual(strip(flaps({ needle: 0, carrot: -1 })).FLAPS, 'UP');
  assert.strictEqual(strip(flaps({ needle: 25.33, carrot: 25.33 })).FLAPS, '1');
  assert.strictEqual(strip(flaps({ needle: 51.66, carrot: 51.67 })).FLAPS, '2');
  assert.strictEqual(strip(flaps({ needle: 77, carrot: 78 })).FLAPS, 'FULL');
});

test('flaps travelling read between two labels, with the selected one', () => {
  assert.strictEqual(strip(flaps({ needle: 38, carrot: 51.67 })).FLAPS, 'between 1 and 2, selected 2');
  assert.strictEqual(strip(flaps({ needle: 12, carrot: -1 })).FLAPS, 'between UP and 1, selected UP');
  assert.strictEqual(strip(flaps({ needle: 25.33, carrot: 78 })).FLAPS, '1, selected FULL');
});

test('the airborne UP text replaces the scale', () => {
  assert.strictEqual(strip(flaps({ needle: 0, carrot: -1, up: true })).FLAPS, 'UP');
});

test('labels without a box are placed from their SVG x/y', () => {
  assert.strictEqual(strip(flaps({ needle: 51.66, carrot: 51.67, noLabelBoxes: true })).FLAPS, '2');
  assert.strictEqual(strip(flaps({ needle: 77, carrot: 78, noLabelBoxes: true })).FLAPS, 'FULL');
});

test('APU reads both rows, the EGT value being a bare text node', () => {
  assert.strictEqual(strip(apu({ on: true, rpm: 100, egt: 412 })).APU, 'RPM% 100, EGT°C 412');
});

test('ELECTRICAL reads the four rows, then the APU generator once, with no label rows of its own', () => {
  assert.strictEqual(strip(electrical({ apuGen: true })).ELECTRICAL,
    'BATT V left 28, right 28; BATT A left 5, right 5; GEN V left 0, right 0; GEN A left 0, right 0; APU 120 A, 28 V');
  assert.strictEqual(strip(electrical({ apuGen: false })).ELECTRICAL,
    'BATT V left 28, right 28; BATT A left 5, right 5; GEN V left 0, right 0; GEN A left 0, right 0');
});
