'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function createState() {
    const context = { window: {}, Object, Map, String };
    const source = fs.readFileSync(
        path.join(__dirname, '..', '..', 'BookKiosk.CMS', 'wwwroot', 'js', 'inventory-draft-state.js'),
        'utf8');
    vm.runInNewContext(source, context, { filename: 'inventory-draft-state.js' });
    return context.window.BookKioskInventoryDraftState.create();
}

test('invalid quantity and price survive another row render until corrected', () => {
    const state = createState();
    state.reject('quantity', 10, '1.5', 'Số lượng phải là số nguyên.');
    state.reject('price', 10, 'abc', 'Giá nhập không hợp lệ.');

    // A valid update on another row causes the table to render again.
    state.accept('quantity', 20);
    assert.equal(state.value('quantity', 10, 4), '1.5');
    assert.equal(state.error('quantity', 10), 'Số lượng phải là số nguyên.');
    assert.equal(state.value('price', 10, '50000'), 'abc');
    assert.equal(state.error('price', 10), 'Giá nhập không hợp lệ.');
    assert.equal(state.hasErrors(), true);

    state.accept('quantity', 10);
    state.accept('price', 10);
    assert.equal(state.value('quantity', 10, 4), 4);
    assert.equal(state.value('price', 10, '50000'), '50000');
    assert.equal(state.hasErrors(), false);
});

test('valid zero is preserved and removing a row clears only its draft errors', () => {
    const state = createState();
    state.reject('price', 1, '', 'Giá nhập không hợp lệ.');
    state.reject('quantity', 2, '', 'Số lượng không hợp lệ.');
    state.remove(1);

    assert.equal(state.value('price', 1, 0), 0);
    assert.equal(state.error('price', 1), '');
    assert.equal(state.error('quantity', 2), 'Số lượng không hợp lệ.');
});
