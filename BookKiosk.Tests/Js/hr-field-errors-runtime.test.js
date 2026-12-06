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
    const accountPassword = input('account-password');
    const accountConfirmation = input('account-confirm-password');
    const employeeMessages = {
        'data-error-for:employeeCode': { textContent: '', parentElement: { querySelector: () => employeeCode } }
    };
    const accountMessages = {
        'data-account-error-for:username': { textContent: '', parentElement: { querySelector: () => accountUsername } },
        'data-account-error-for:password': { textContent: '', parentElement: { querySelector: () => accountPassword } },
        'data-account-error-for:confirmPassword': { textContent: '', parentElement: { querySelector: () => accountConfirmation } }
    };
    const findMessage = (messages, selector) => {
        const match = /^\[(data-(?:account-)?error-for)="(.+)"\]$/.exec(selector);
        return match ? messages[`${match[1]}:${match[2]}`] ?? null : null;
    };
    let rootInputHandler;
    let accountInputHandler;
    const root = {
        querySelector(selector) { return findMessage(employeeMessages, selector); },
        querySelectorAll() { return []; },
        setAttribute() {},
        removeAttribute() {},
        addEventListener(type, handler) { if (type === 'input') rootInputHandler = handler; }
    };
    const accountModal = {
        querySelector(selector) { return findMessage(accountMessages, selector); },
        querySelectorAll() { return []; },
        addEventListener(type, handler) { if (type === 'input') accountInputHandler = handler; }
    };
    const ids = new Map([
        ['employee-code', employeeCode],
        ['account-username', accountUsername],
        ['account-password', accountPassword],
        ['account-confirm-password', accountConfirmation],
        ['employee-account-modal', accountModal]
    ]);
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
    return {
        hr: context.window.BookKioskHR,
        employeeCode,
        accountUsername,
        accountPassword,
        accountConfirmation,
        employeeMessages,
        accountMessages,
        dispatchRootInput: target => rootInputHandler({ target }),
        dispatchAccountInput: target => accountInputHandler({ target })
    };
}

test('employee field errors map by data-error-for and clear only when that input changes', () => {
    const { hr, employeeCode, employeeMessages, dispatchRootInput } = loadHr();
    hr.showFieldErrors({ EmployeeCode: ['Mã nhân viên đã tồn tại.'] });
    assert.equal(employeeCode.classList.contains('is-invalid'), true);
    assert.equal(employeeMessages['data-error-for:employeeCode'].textContent, 'Mã nhân viên đã tồn tại.');

    dispatchRootInput(employeeCode);
    assert.equal(employeeCode.classList.contains('is-invalid'), false);
    assert.equal(employeeMessages['data-error-for:employeeCode'].textContent, '');
});

test('HR action keeps a business-disabled button disabled after completion', async () => {
    const { hr } = loadHr();
    const button = { disabled: false };
    let locked = false;
    await hr.run(async () => { locked = true; }, { button, isDisabled: () => locked });
    assert.equal(button.disabled, true);
});

test('account errors resolve in the sibling modal and clear only from the matching modal input', () => {
    const {
        hr, employeeCode, accountUsername, accountPassword, accountConfirmation,
        accountMessages, dispatchRootInput, dispatchAccountInput
    } = loadHr();
    hr.showFieldErrors({
        Username: ['Tên đăng nhập đã tồn tại.'],
        Password: ['Mật khẩu chưa hợp lệ.'],
        ConfirmPassword: ['Mật khẩu xác nhận không khớp.']
    }, true);
    assert.equal(accountUsername.classList.contains('is-invalid'), true);
    assert.equal(accountPassword.classList.contains('is-invalid'), true);
    assert.equal(accountConfirmation.classList.contains('is-invalid'), true);
    assert.equal(accountMessages['data-account-error-for:username'].textContent, 'Tên đăng nhập đã tồn tại.');

    dispatchRootInput(employeeCode);
    assert.equal(accountUsername.classList.contains('is-invalid'), true);
    assert.equal(accountMessages['data-account-error-for:username'].textContent, 'Tên đăng nhập đã tồn tại.');

    dispatchAccountInput(accountUsername);
    assert.equal(accountUsername.classList.contains('is-invalid'), false);
    assert.equal(accountMessages['data-account-error-for:username'].textContent, '');
    assert.equal(accountPassword.classList.contains('is-invalid'), true);
    assert.equal(accountConfirmation.classList.contains('is-invalid'), true);

    dispatchAccountInput(accountPassword);
    dispatchAccountInput(accountConfirmation);
    assert.equal(accountMessages['data-account-error-for:password'].textContent, '');
    assert.equal(accountMessages['data-account-error-for:confirmPassword'].textContent, '');
});
