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

test('a labelled button whose picture is a level says the level', () => {
  has('map-settings-other', '[Map Detail, declutter 3]');         // map_declutter_03.png, the only place the level shows
  has('mfd-home-traffic-pane', '[Direct To]');                    // a directory icon repeats its label: nothing added
});
