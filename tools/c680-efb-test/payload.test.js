'use strict';
const { test } = require('node:test');
const assert = require('node:assert');
const { load, scrape } = require('./run');

// The Payload cabin in the EFB's shape: a .cabin-switch per seat, named by data-title, "active" while occupied.
const seat = (title, on) => `<div class="cabin-switch${on ? ' active' : ''}" data-title="${title}"></div>`;
const PAYLOAD_PAGE =
  '<div id="menu-bar"><div class="menu-item active" data-page="services">Services</div></div>' +
  '<div id="page-container"><div class="page active" id="services-page"><div id="cabin-subpage" class="active">' +
  seat('Pilot', true) + seat('Copilot', true) + seat('Passenger L1', true) + seat('Passenger R1', false) +
  seat('Passenger L2', true) + seat('Crew', false) +
  '</div></div></div>';

test('the passenger count leads the seats', () => {
  const items = scrape(load(PAYLOAD_PAGE));
  const at = items.findIndex(e => e.text === 'Passengers: 2 of 3');
  assert.ok(at >= 0, 'no passenger count');
  assert.strictEqual(items[at + 1].text, 'Pilot occupied');
  assert.strictEqual(items.filter(e => e.kind === 'checkbox').length, 6);
});
