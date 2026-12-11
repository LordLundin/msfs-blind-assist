'use strict';
// The GTC agent's paneButtons() (coherent-gtc-agent.js): the MFD pane selectors read from WT's component tree.
// The tree is in the shape the WT G3000 v2 source keeps it (GTC.js GtcService.registeredViews / renderView,
// GtcDesignatedPaneButton; msfssdk buildComponent: a component vnode is { instance, props, children:
// [instance.render()] }, an element vnode { instance: element, props, children }; checked 2026-12-11).
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-gtc-agent.js'), 'utf8');

const subject = v => ({ get: () => v });
const el = (children) => ({ instance: {}, props: {}, children: children || null });
// A GtcDesignatedPaneButton: props.label is the unselected label, isSelected its mapped subject.
const paneButton = (label, selected, enabled) => {
  const instance = { props: { label, selectedPaneViewKeys: ['k-' + label], isEnabled: enabled === undefined ? true : enabled }, isSelected: subject(!!selected) };
  return { instance, props: instance.props, children: [el([el()])] };
};
const imgButton = label => { const instance = { props: { label } }; return { instance, props: instance.props, children: [el()] }; };
const view = (key, title, tree) => [key, {
  key, ref: { _title: subject(title) },
  wrapperRef: { getOrDefault: () => ({ props: { children: [{ instance: {}, props: {}, children: [tree] }] } }) }
}];

function load(stacks, pane, active) {
  const dom = new JSDOM('<!DOCTYPE html><html><head><title>WTG3000_GTC_2</title></head><body><wtg3000-gtc></wtg3000-gtc></body></html>');
  const { window } = dom;
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  class GtcService { static getViewStackKey(mode, overlay, i) { return mode + (overlay ? 'Overlay' : '') + i; } }
  const svc = new GtcService();
  svc.registeredViews = new Map(Object.entries(stacks).map(([k, v]) => [k, new Map(v)]));
  svc.thisGtcSelectedPane = subject(pane);
  svc.controlModeHomePages = { PFD: 'PfdHome', MFD: 'MfdHome', NAV_COM: 'NavComHome' };
  svc.activeView = subject({ key: active });
  window.document.querySelector('wtg3000-gtc').fsInstrument = { gtcService: svc };
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  const r = JSON.parse(window.__MSFSBA_GTC.paneButtons());
  assert.strictEqual(r.ok, true, r.error);
  return r;
}

// MFD Home as WT builds it (rows of buttons; the C680 on MSFS 2020: Checklist a plain disabled button).
const HOME = el([
  el([paneButton('Map', true), paneButton('Traffic'), paneButton('Weather'), imgButton('TAWS')]),
  el([imgButton('Direct To'), imgButton('Flight Plan'), imgButton('PROC'), imgButton('Charts')]),
  el([imgButton('Aircraft<br>Systems'), imgButton('Checklist'), imgButton('Services')]),
]);
const SYSTEMS = el([el([el(), el([paneButton('Summary'), paneButton('Hydraulics'), paneButton('Fuel'), paneButton('Electrical', true)])]),
  el([el(), el([imgButton('Systems Test'), imgButton('Temp')])])]);

test('MFD Home lists its pane selectors only, by their own unselected label, in screen order', () => {
  const r = load({ MFD1: [view('MfdHome', 'MFD Home', HOME)], MFD2: [view('MfdHome', 'MFD Home', el())] }, 1, 'MfdHome');
  assert.strictEqual(r.home, 'MfdHome');
  assert.strictEqual(r.active, 'MfdHome');
  assert.deepStrictEqual(r.buttons.map(b => [b.view, b.page, b.label, b.selected, b.enabled]), [
    ['MfdHome', 'MFD Home', 'Map', true, true], ['MfdHome', 'MFD Home', 'Traffic', false, true], ['MfdHome', 'MFD Home', 'Weather', false, true]]);
});

test('an open page adds its selectors, and a view not rendered adds nothing', () => {
  const notRendered = ['Charts', { key: 'Charts', ref: undefined, wrapperRef: undefined }];
  const r = load({ MFD1: [view('MfdHome', 'MFD Home', HOME), view('AircraftSystems', 'Aircraft Systems', SYSTEMS), notRendered] }, 1, 'AircraftSystems');
  assert.deepStrictEqual(r.buttons.filter(b => b.view === 'AircraftSystems').map(b => b.label + (b.selected ? '*' : '')),
    ['Summary', 'Hydraulics', 'Fuel', 'Electrical*']);
  assert.strictEqual(r.active, 'AircraftSystems');
});

test('the stack read is the pane this touchscreen controls', () => {
  const other = el([paneButton('Other')]);
  const r = load({ MFD1: [view('MfdHome', 'MFD Home', HOME)], MFD2: [view('MfdHome', 'MFD Home', other)] }, 2, 'MfdHome');
  assert.deepStrictEqual(r.buttons.map(b => b.label), ['Other']);
});

test('a subject label and a <br> label read as one line; a disabled selector says so', () => {
  const r = load({ MFD1: [view('MfdHome', 'MFD Home', el([paneButton(subject('Weather<br>Selection')), paneButton('Checklist', false, subject(false))]))] }, 1, 'MfdHome');
  assert.deepStrictEqual(r.buttons.map(b => [b.label, b.enabled]), [['Weather Selection', true], ['Checklist', false]]);
});
