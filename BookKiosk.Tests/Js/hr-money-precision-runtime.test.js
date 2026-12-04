'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function domElement() {
    const element = {
        className: '',
        hidden: false,
        textContent: '',
        setAttribute() {},
        insertAdjacentElement(_position, child) { this.nextElementSibling = child; }
    };
    element.classList = {
        contains: name => element.className.split(/\s+/).includes(name),
        toggle() {}
    };
    return element;
}

function loadProductionMoneyInput() {
    const document = {
        readyState: 'loading',
        documentElement: {},
        addEventListener() {},
        createElement: domElement
    };
    const context = {
        console,
        document,
        Event: class {},
        Intl,
        MutationObserver: class { observe() {} },
        Node: { ELEMENT_NODE: 1 },
        window: {}
    };
    const source = fs.readFileSync(path.join(__dirname, '..', '..', 'BookKiosk.CMS', 'wwwroot', 'js', 'money-input.js'), 'utf8');
    vm.runInNewContext(source, context, { filename: 'money-input.js' });
    return context.window.BookKioskMoneyInput;
}

function input(value, exact = true) {
    const element = domElement();
    return Object.assign(element, {
        value,
        required: false,
        dataset: exact ? { moneyExact: 'true' } : {},
        setCustomValidity(message) { this.validationMessage = message; },
        closest() { return null; }
    });
}

const money = loadProductionMoneyInput();
const matrix = [
    ['0', '0'],
    ['1', '1'],
    ['1000', '1.000'],
    ['9007199254740991', '9.007.199.254.740.991'],
    ['9007199254740992', '9.007.199.254.740.992'],
    ['9007199254740993', '9.007.199.254.740.993'],
    ['999999999999999999', '999.999.999.999.999.999']
];

test('production formatter preserves all required 18-digit VND values', () => {
    for (const [canonical, display] of matrix) {
        assert.equal(money.formatExact(canonical), display);
        const parsed = money.parse(display, { nullable: false, exact: true });
        assert.equal(parsed.valid, true);
        assert.equal(parsed.value, canonical);
        assert.equal(typeof parsed.value, 'string');
    }
});

test('exact HR input keeps a string from form prefill through JSON payload', () => {
    const field = input('');
    money.setValue(field, '9007199254740993');
    assert.equal(field.value, '9.007.199.254.740.993');
    const parsed = money.getValue(field, { nullable: false });
    assert.deepEqual(JSON.parse(JSON.stringify({ allowanceAmount: parsed.value })), {
        allowanceAmount: '9007199254740993'
    });
});

test('invalid exact amounts are rejected instead of rounded or clamped', () => {
    for (const value of ['-1', '1.5', '1e3', '1000000000000000000'])
        assert.equal(money.parse(value, { nullable: false, exact: true }).valid, false, value);
});

test('non-HR shared inputs retain safe-number behavior', () => {
    const regular = money.parse('1000', { nullable: false });
    assert.equal(regular.valid, true);
    assert.equal(regular.value, 1000);
    assert.equal(typeof regular.value, 'number');
    assert.equal(money.parse('9007199254740992', { nullable: false }).valid, false);
});
