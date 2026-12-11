'use strict';
// The MFD agent's top strip (navBar) and its other map panes (pane(): Traffic, Connext Weather), in the shape
// measured on the live aircraft 2026-12-11 (MSFS 2020, WT G3000 1.2.4): .nav-data-bar of .nav-data-field
// (.nav-data-field-title and the value's pieces), and a .common-map with .map-orientation, the
// .map-indicator-group-* corners and .map-range-display labels.
const { test } = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources', 'coherent-c680-mfd-agent.js'), 'utf8');

function load(html) {
  const dom = new JSDOM('<!DOCTYPE html><html><body>' + html + '</body></html>');
  const { window } = dom;
  window.Element.prototype.getBoundingClientRect = function () {
    return this.closest('.hide') ? { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 } : { left: 0, top: 0, right: 10, bottom: 10, width: 10, height: 10 };
  };
  window.getComputedStyle = () => ({ visibility: 'visible' });
  global.window = window; global.document = window.document; global.NodeFilter = window.NodeFilter;
  assert.strictEqual(window.eval(AGENT), 'MSFSBA_DISP_INSTALLED');
  return window.__MSFSBA_C680_EIS;
}

const field = (title, value) => '<div class="nav-data-bar-field-slot"><div class="nav-data-field nav-data-field-gps">' +
  '<div class="nav-data-field-title">' + title + '</div><div>' + value + '</div></div></div>';

test('the top strip is each field\'s title and its value as the screen shows it', () => {
  const A = load('<div class="nav-data-bar">' +
    field('GS', '<span class="numberunit-num">0</span><span class="numberunit-unit-small">KT</span>') +
    field('TRK', '<span class="bearing-num">303</span><span class="bearing-unit">°</span>') +
    field('ETE', '__:__') +
    field('ETA', '<span class="time-hour">14</span><span class="time-min">: 05</span><span class="time-suffix">UTC</span>') +
    '<div class="hide">' + field('LDG', '12:00') + '</div></div>');
  const r = JSON.parse(A.navBar());
  assert.strictEqual(r.ok, true);
  assert.deepStrictEqual(r.fields, [
    { title: 'GS', value: '0 KT' }, { title: 'TRK', value: '303°' }, { title: 'ETE', value: '__:__' }, { title: 'ETA', value: '14 : 05 UTC' }]);
});

test('a traffic map reads its labels, ranges smallest first, never the compass letter or the picture', () => {
  const A = load('<div class="display-pane display-pane-left"><div class="display-pane-title-text">Traffic Map</div><div class="display-pane-content">' +
    '<div class="hide"><div class="map-indicator-group-top-left"><div class="map-orientation">NORTH UP</div></div></div>' +
    '<div class="traffic-map"><div><div class="map-range-display"><div><span>2</span><span>NM</span></div></div></div>' +
    '<div><div class="map-range-display"><div><span>1</span><span>NM</span></div></div></div>' +
    '<div class="map-minicompass"><div>N</div></div>' +
    '<div class="map-indicator-group-top-left"><div class="map-orientation">HDG UP</div></div>' +
    '<div class="map-indicator-group-top-right"><div class="traffic-map-opmode">TCAS: TA ONLY</div><div class="traffic-map-adsb-opmode">ADS-B: AIRB</div>' +
    '<div class="traffic-map-altmode">UNRESTRICTED</div></div></div></div></div>');
  const r = JSON.parse(A.pane('left'));
  assert.deepStrictEqual(r.rows, ['Pane: Traffic Map', 'Orientation: HDG UP', 'TCAS: TA ONLY', 'ADS-B: AIRB', 'UNRESTRICTED', 'Range rings: 1 NM, 2 NM']);
  assert.strictEqual(r.scroll, undefined, 'no inset on a traffic map');
});

test('a map with one range reads it as the range', () => {
  const A = load('<div class="display-pane display-pane-right"><div class="display-pane-title-text">Connext Weather</div><div class="display-pane-content">' +
    '<div class="connext-map common-map"><div class="map-range-display"><div><span>2.5</span><span>NM</span></div></div>' +
    '<div class="map-indicator-group-top-left"><div class="map-orientation">HDG UP</div></div></div></div></div>');
  assert.deepStrictEqual(JSON.parse(A.pane('right')).rows, ['Pane: Connext Weather', 'Orientation: HDG UP', 'Range: 2.5 NM']);
});
