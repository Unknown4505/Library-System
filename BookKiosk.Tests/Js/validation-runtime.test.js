'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function loadScripts() {
    const fields = new Map();
    const document = {
        addEventListener() {},
        getElementById(id) { return fields.get(id) ?? null; },
        querySelectorAll() { return []; }
    };
    const context = {
        AbortController,
        Array,
        Object,
        String,
        TextEncoder,
        WeakMap,
        WeakSet,
        clearTimeout,
        console,
        document,
        fetch: async () => ({ ok: true }),
        setTimeout,
        window: {
            BookKioskMoneyInput: {
                getValue(input) {
                    const value = String(input?.value ?? '').trim();
                    return { valid: true, value: value || null };
                }
            }
        }
    };
    context.globalThis = context;
    for (const file of ['validation.js', 'advanced-search.js']) {
        const source = fs.readFileSync(path.join(__dirname, '..', '..', 'BookKiosk.CMS', 'wwwroot', 'js', file), 'utf8');
        vm.runInNewContext(source, context, { filename: file });
    }
    return { ...context.window, fields };
}

function field(value = '') {
    const classes = new Set();
    const attributes = new Map();
    return {
        value,
        dataset: {},
        validationMessage: '',
        classList: {
            toggle(name, enabled) { if (enabled) classes.add(name); else classes.delete(name); },
            contains(name) { return classes.has(name); }
        },
        setAttribute(name, value) { attributes.set(name, value); },
        removeAttribute(name) { attributes.delete(name); },
        getAttribute(name) { return attributes.get(name); },
        focus() { this.focused = true; },
        reportValidity() { this.reported = true; },
        matches(selector) { return selector === '[data-money-input]' && this.dataset.moneyInput === 'true'; },
        setCustomValidity(message) { this.validationMessage = message; }
    };
}

function form(values) {
    const elements = {};
    for (const [name, value] of Object.entries(values)) elements[name] = field(value);
    return { elements };
}

test('rawValue preserves onboarding password exactly', () => {
    const { BookKioskValidation, fields } = loadScripts();
    fields.set('password', { value: '  MatKhau  ' });
    assert.equal(BookKioskValidation.rawValue('password'), '  MatKhau  ');
    assert.equal(BookKioskValidation.trimmedValue('password'), 'MatKhau');
});

test('canonical integer comparison does not round 18 digit VND values', () => {
    const { BookKioskValidation } = loadScripts();
    assert.equal(BookKioskValidation.compareCanonicalIntegers('9007199254740993', '9007199254740992'), 1);
    assert.equal(BookKioskValidation.compareCanonicalIntegers('00010', '10'), 0);
    assert.equal(BookKioskValidation.compareCanonicalIntegers('-2', '-1'), -1);
});

test('owned validity does not clear an error replaced by another validator', () => {
    const { BookKioskValidation } = loadScripts();
    const input = field();
    BookKioskValidation.setOwnedValidity(input, 'range', 'Khoảng không hợp lệ.');
    input.setCustomValidity('Lỗi tiền tệ.');
    BookKioskValidation.setOwnedValidity(input, 'range', '');
    assert.equal(input.validationMessage, 'Lỗi tiền tệ.');
});

test('advanced ranges block invalid values and clear after correction or empty bound', () => {
    const { BookKioskAdvancedSearch } = loadScripts();
    const search = form({
        totalAmountMin: '9007199254740993',
        totalAmountMax: '9007199254740992',
        fromDate: '2026-12-05',
        toDate: '2026-12-04'
    });

    assert.equal(BookKioskAdvancedSearch.validateRanges(search), false);
    assert.notEqual(search.elements.totalAmountMax.validationMessage, '');
    assert.notEqual(search.elements.toDate.validationMessage, '');

    search.elements.totalAmountMax.value = '9007199254740994';
    search.elements.toDate.value = '';
    assert.equal(BookKioskAdvancedSearch.validateRanges(search), true);
    assert.equal(search.elements.totalAmountMax.validationMessage, '');
    assert.equal(search.elements.toDate.validationMessage, '');
});

test('advanced exact money range reads the display fields instead of stale canonical inputs', () => {
    const { BookKioskAdvancedSearch } = loadScripts();
    const min = field('9007199254740993');
    const max = field('9007199254740992');
    min.dataset.moneyInput = 'true';
    max.dataset.moneyInput = 'true';
    const minCanonical = field('1');
    const maxCanonical = field('2');
    minCanonical.dataset.moneyCanonical = 'true';
    maxCanonical.dataset.moneyCanonical = 'true';
    const search = {
        elements: {
            sellingPriceMin: minCanonical,
            sellingPriceMin__display: min,
            sellingPriceMax: maxCanonical,
            sellingPriceMax__display: max
        }
    };

    assert.equal(BookKioskAdvancedSearch.validateRanges(search), false);
    assert.notEqual(max.validationMessage, '');
    max.value = '9007199254740994';
    assert.equal(BookKioskAdvancedSearch.validateRanges(search), true);
    assert.equal(max.validationMessage, '');
});

test('date ranges put validity and focus on the visible Flatpickr alt input', () => {
    const { BookKioskValidation } = loadScripts();
    const from = field('2026-12-05');
    const to = field('2026-12-04');
    const visibleTo = field('04/12/2026');
    to._flatpickr = { altInput: visibleTo };

    assert.equal(BookKioskValidation.validateDateRange(from, to, { owner: 'test-range' }), false);
    assert.notEqual(visibleTo.validationMessage, '');
    assert.equal(visibleTo.classList.contains('is-invalid'), true);
    assert.equal(to.validationMessage, '');
    BookKioskValidation.focusField(to);
    assert.equal(visibleTo.focused, true);

    to.value = '2026-12-06';
    assert.equal(BookKioskValidation.validateDateRange(from, to, { owner: 'test-range' }), true);
    assert.equal(visibleTo.validationMessage, '');
    assert.equal(visibleTo.classList.contains('is-invalid'), false);
});

test('password and member phone helpers keep shared policies consistent', () => {
    const { BookKioskValidation } = loadScripts();
    assert.equal(BookKioskValidation.validatePassword('Abcdefg1').valid, true);
    assert.equal(BookKioskValidation.validatePassword('Abcdefg1\n', { disallowControl: true }).valid, false);
    assert.equal(BookKioskValidation.validatePassword(`${'A'.repeat(70)}a1`, { maxUtf8Bytes: 72 }).valid, true);
    assert.equal(BookKioskValidation.validatePassword(`${'A'.repeat(70)}ấ1`, { maxUtf8Bytes: 72 }).valid, false);
    assert.equal(BookKioskValidation.normalizeMemberPhone('09 12 345 678'), '0912345678');
    assert.equal(BookKioskValidation.isMemberPhone('09 12 345 678'), true);
    assert.equal(BookKioskValidation.isMemberPhone('0212345678'), false);
});
