'use strict';
// The GTC agent against touchscreen pages captured from the live aircraft (gtc-fixture.js, fixtures/gtc): what the
// touchscreen window lists for each page, compared with what the page holds (the 2026-12-14 audit,
// C680-FINDINGS/touchscreen-audit-2026-12-14.md).
const { test } = require('node:test');
const assert = require('node:assert');
const { load, loadHtml, rows, liveRows } = require('./gtc-fixture.js');

const has = (name, row) => assert.ok(rows(load(name).A).includes(row), name + ' lists ' + JSON.stringify(row) + '\n' + rows(load(name).A).join('\n'));
const lacks = (name, row) => assert.ok(!rows(load(name).A).includes(row), name + ' does not list ' + JSON.stringify(row));

// ---- Picture buttons ----------------------------------------------------------------------------------------------

test('a picture-only button is listed, named by its picture', () => {
  has('active-flight-plan', '[Direct To]');                       // icon_small_direct_to.png
  has('audio-radios', '[Playback Backward] (disabled)');           // icon_playback_backward.png
});

test('a picture-only button presses like any other', () => {
  const { A, pressed } = load('active-flight-plan');
  assert.strictEqual(A.press('Direct To'), 'ok');
  assert.strictEqual(pressed.length, 1);
});

// ---- Readouts -----------------------------------------------------------------------------------------------------

test('a caption reads with its value, however the page names the two', () => {
  has('airport-info', 'BRG: 182 °');                   // -field-title over the bearing box (its arrow picture has no text)
  has('airport-info', 'Elev: 13 FT');                  // -field-title over a bare div
  has('airport-info', 'Fuel: blank');
  has('direct-to', 'BRG: 182 °');                      // waypoint-bearing-header
  has('system-tests', 'Status: Ready To Execute');     // system-test-status-label beside system-test-status
  has('propulsion', 'Hours: 41');                      // subheading over value
  has('airport-weather', 'Timestamp: 14–Dec 22:00 UTC');
  has('airport-weather', 'MYNN Observation: BRG 182 °, DIS 0.6 NM');
  lacks('airport-info', 'BRG | DIS');
});

test('a zone that is itself a touch button keeps its name and readouts', () => {
  const r = rows(load('temperature').A);
  for (const t of ['Cockpit', 'Cabin', 'Selected: 21 ° C', 'Current: 28 ° C', 'Supply: 20 ° C']) assert.ok(r.includes(t), t);
  assert.ok(r.indexOf('Cockpit') < r.indexOf('Selected: 21 ° C') && r.indexOf('Selected: 21 ° C') < r.indexOf('Cabin'), 'each zone, then its readouts');
});

test('a clock drawn as touching spans reads as one time', () => {
  assert.ok(rows(load('avionics-settings-units').A).some(r => /\b\d\d:\d\d:\d\d\b/.test(r)), 'hh:mm:ss in one piece');
});

test('a line break inside a row caption is a space, and a row whose only button is hidden is read', () => {
  has('avionics-settings-units', '[Altitude/Vertical Speed, Feet ( FT , FPM )]');
  has('pfd-settings-general', 'Time Offset | blank');   // "––:––", its offset button display:none
});

test('a list row with a dash in it is not read a second time as arithmetic', () => {
  const r = rows(load('simbrief').A);
  assert.ok(!r.some(x => / minus /.test(x)), r.join('\n'));
  assert.ok(r.includes('[BVI9596, KJFK-KMIA, Ready for Import, Import]'));
});

test('a labelled button whose picture is a level says the level', () => {
  has('map-settings-other', '[Map Detail, declutter 3]');         // map_declutter_03.png, the only place the level shows
  has('mfd-home-traffic-pane', '[Direct To]');                    // a directory icon repeats its label: nothing added
});
