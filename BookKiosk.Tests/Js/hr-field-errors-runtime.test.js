'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function classList() {
    const values = new Set();
    return {
        add(value) { values.add(value); },
        remove(value) { values.delete(value); },
        contains(value) { return values.has(value); }
    };
}

function input(id) {
    return {
        id,
        classList: classList(),
        attributes: new Map(),
        setAttribute(name, value) { this.attributes.set(name, value); },
        removeAttribute(name) { this.attributes.delete(name); },
        focus() { this.focused = true; },
        closest() { return this; }
    };
}

function loadHr() {
    const employeeCode = input('employee-code');
    const accountUsername = input('account-username');
    const messages = {
        'data-error-for:employeeCode': { textContent: '', parentElement: { querySelector: () => employeeCode } },
        'data-account-error-for:username': { textContent: '', parentElement: { querySelector: () => accountUsername } }
    };
    let inputHandler;
    const root = {
        querySelector(selector) {
            const match = /^\[(data-(?:account-)?error-for)="(.+)"\]$/.exec(selector);
            return match ? messages[`${match[1]}:${match[2]}`] ?? null : null;
        },
        querySelectorAll() { return []; },
        addEventListener(type, handler) { if (type === 'input') inputHandler = handler; }
    };
    const ids = new Map([['employee-code', employeeCode], ['account-username', accountUsername]]);
    const document = {
        querySelector(selector) { return selector === '[data-hr-page]' ? root : null; },
        getElementById(id) { return ids.get(id) ?? null; },
        createElement() { throw new Error('Unexpected dynamic feedback element'); }
    };
    const context = {
        CSS: { escape: value => value },
        Error,
        Map,
        Object,
        String,
        URL,
        URLSearchParams,
        WeakMap,
        clearTimeout,
        document,
        fetch: async () => ({}),
        setTimeout,
        window: { BookKioskValidation: { visibleField: value => value } }
    };
    const source = fs.readFileSync(path.join(__dirname, '..', '..', 'BookKiosk.CMS', 'wwwroot', 'js', 'hr-common.js'), 'utf8');
    vm.runInNewContext(source, context, { filename: 'hr-common.js' });
    return { hr: context.window.BookKioskHR, employeeCode, accountUsername, messages, dispatchInput: target => inputHandler({ target }) };
}

test('employee field errors map by data-error-for and clear only when that input changes', () => {
    const { hr, employeeCode, messages, dispatchInput } = loadHr();
    hr.showFieldErrors({ EmployeeCode: ['Mã nhân viên đã tồn tại.'] });
    assert.equal(employeeCode.classList.contains('is-invalid'), true);
    assert.equal(messages['data-error-for:employeeCode'].textContent, 'Mã nhân viên đã tồn tại.');

    dispatchInput(employeeCode);
    assert.equal(employeeCode.classList.contains('is-invalid'), false);
    assert.equal(messages['data-error-for:employeeCode'].textContent, '');
});

test('account errors use the account mapping and clear on the matching account input', () => {
    const { hr, accountUsername, messages, dispatchInput } = loadHr();
    hr.showFieldErrors({ Username: ['Tên đăng nhập đã tồn tại.'] }, true);
    assert.equal(accountUsername.classList.contains('is-invalid'), true);
    assert.equal(messages['data-account-error-for:username'].textContent, 'Tên đăng nhập đã tồn tại.');

    dispatchInput(accountUsername);
    assert.equal(accountUsername.classList.contains('is-invalid'), false);
    assert.equal(messages['data-account-error-for:username'].textContent, '');
});
