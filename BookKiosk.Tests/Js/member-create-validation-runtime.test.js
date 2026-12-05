'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function eventTarget(id, value = '') {
    const handlers = new Map();
    return {
        id,
        value,
        handlers,
        addEventListener(type, handler) { handlers.set(type, handler); }
    };
}

function loadMemberCreateScript() {
    const memberForm = eventTarget('memberCreateForm');
    const logoutForm = eventTarget('logoutForm');
    const phone = eventTarget('phoneInput');
    const feedback = { textContent: '' };
    let ready;
    const document = {
        addEventListener(type, handler) { if (type === 'DOMContentLoaded') ready = handler; },
        getElementById(id) {
            return { memberCreateForm: memberForm, logoutForm, phoneInput: phone }[id] ?? null;
        },
        querySelector(selector) {
            if (selector === 'form[method="post"]') return logoutForm;
            if (selector === '[data-valmsg-for="PhoneNumber"]') return feedback;
            return null;
        }
    };
    const validation = {
        normalizeMemberPhone: value => String(value ?? '').replace(/\s+/g, ''),
        isMemberPhone: value => /^(03|05|07|08|09)\d{8}$/.test(value),
        setOwnedFieldValidity(field, owner, message) { field.validationMessage = message; },
        focusField(field) { field.focused = true; }
    };
    const view = fs.readFileSync(path.join(__dirname, '..', '..', 'BookKiosk.CMS', 'Views', 'Members', 'Create.cshtml'), 'utf8');
    const script = /<script>\s*([\s\S]*?)\s*<\/script>/.exec(view)?.[1];
    assert.ok(script, 'Member Create inline script was not found.');
    vm.runInNewContext(script, { BookKioskValidation: validation, document }, { filename: 'Members/Create.cshtml' });
    ready();
    return { memberForm, logoutForm, phone, feedback };
}

test('member phone validation binds only to memberCreateForm and leaves Logout untouched', () => {
    const { memberForm, logoutForm, phone, feedback } = loadMemberCreateScript();
    assert.equal(typeof memberForm.handlers.get('submit'), 'function');
    assert.equal(logoutForm.handlers.has('submit'), false);

    phone.value = '0123';
    let prevented = false;
    memberForm.handlers.get('submit')({ preventDefault() { prevented = true; } });
    assert.equal(prevented, true);
    assert.notEqual(feedback.textContent, '');
    assert.equal(phone.focused, true);

    phone.value = '09 12 345 678';
    prevented = false;
    memberForm.handlers.get('submit')({ preventDefault() { prevented = true; } });
    assert.equal(prevented, false);
    assert.equal(phone.value, '0912345678');
    assert.equal(feedback.textContent, '');
});
