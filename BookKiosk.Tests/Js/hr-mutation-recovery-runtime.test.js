'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

const cmsJs = name => fs.readFileSync(
    path.join(__dirname, '..', '..', 'BookKiosk.CMS', 'wwwroot', 'js', name), 'utf8');

function extractConstFunction(source, name) {
    const start = source.indexOf(`const ${name} =`);
    assert.notEqual(start, -1, `Missing ${name}`);
    const open = source.indexOf('{', start);
    let depth = 0;
    for (let index = open; index < source.length; index++) {
        if (source[index] === '{') depth++;
        if (source[index] === '}' && --depth === 0) {
            const end = source.indexOf(';', index);
            return source.slice(start, end + 1);
        }
    }
    throw new Error(`Unbalanced function ${name}`);
}

function evaluateFunction(file, name, globals) {
    const context = vm.createContext({ ...globals });
    vm.runInContext(`${extractConstFunction(cmsJs(file), name)}\nglobalThis.extracted = ${name};`, context);
    return context.extracted;
}

function loadHrCommon() {
    const attributes = new Map();
    const root = {
        querySelector() { return null; }, querySelectorAll() { return []; }, addEventListener() {},
        setAttribute(name, value) { attributes.set(name, value); },
        removeAttribute(name) { attributes.delete(name); }
    };
    const document = {
        querySelector(selector) { return selector === '[data-hr-page]' ? root : null; },
        getElementById() { return null; }
    };
    const context = {
        CSS: { escape: value => value }, Error, Map, Object, String, URL, URLSearchParams, WeakMap,
        clearTimeout, document, fetch: async () => ({}), setTimeout,
        window: { BookKioskValidation: { visibleField: value => value } }
    };
    vm.runInNewContext(cmsJs('hr-common.js'), context, { filename: 'hr-common.js' });
    return { hr: context.window.BookKioskHR, attributes };
}

test('async HR action captures currentTarget and always releases mutation cleanup', async () => {
    for (const [file, optionName] of [
        ['work-shifts.js', 'actionOptions'],
        ['salary-payments.js', 'mutationOptions']
    ]) {
        const button = { disabled: false };
        let businessDisabled = false;
        const globals = {
            mutationPending: false,
            updateActions() { button.disabled = businessDisabled; }
        };
        const optionsFactory = evaluateFunction(file, optionName, globals);
        const event = { currentTarget: button };
        const options = optionsFactory(event);
        event.currentTarget = null;

        const { hr, attributes } = loadHrCommon();
        let release;
        const pending = hr.run(() => new Promise(resolve => { release = resolve; }), options);
        await Promise.resolve();
        assert.equal(attributes.get('aria-busy'), 'true');

        let duplicateRan = false;
        await hr.run(async () => { duplicateRan = true; }, { button: { disabled: false }, mutation: true });
        assert.equal(duplicateRan, false, `${file} must keep the shared mutation guard`);

        businessDisabled = true;
        release();
        await pending;
        assert.equal(button.disabled, true);
        assert.equal(attributes.has('aria-busy'), false);
    }

    const { hr, attributes } = loadHrCommon();
    await assert.rejects(() => hr.run(async () => {}, {
        button: { disabled: false }, mutation: true,
        isDisabled() { throw new Error('deferred callback failed'); }
    }), /deferred callback failed/);
    assert.equal(attributes.has('aria-busy'), false);
    let nextRan = false;
    await hr.run(async () => { nextRan = true; }, { button: { disabled: false }, mutation: true });
    assert.equal(nextRan, true);
});

function mutationHarness(file) {
    let postCount = 0;
    let getCount = 0;
    let requiresReload = false;
    let getFailureStatus = null;
    let postFailure = null;
    let postResult = { id: 1 };

    const request = async () => {
        postCount++;
        if (postFailure) throw postFailure;
        return postResult;
    };
    const globals = file === 'work-shifts.js'
        ? {
            request,
            markUncertain(error, force = false) {
                if (!force && error?.status && error.status < 500) return;
                requiresReload = true;
            }
        }
        : {
            request, isCreatePage: false,
            requireReload() { requiresReload = true; }
        };
    const mutate = evaluateFunction(file, 'mutate', globals);
    const authoritativeGet = async () => {
        getCount++;
        if (getFailureStatus != null) {
            const error = new Error('authoritative reload failed');
            error.status = getFailureStatus;
            throw error;
        }
        return { status: 1 };
    };
    const submit = async (validate = () => {}) => {
        if (requiresReload) return;
        return mutate(async mutationRequest => {
            validate();
            const result = await mutationRequest('/mutation', { payload: {} });
            if (result == null) throw new Error('invalid mutation response');
            return authoritativeGet();
        });
    };
    const retryGet = async () => {
        const result = await authoritativeGet();
        requiresReload = false;
        return result;
    };
    return {
        submit, retryGet,
        setGetFailure: value => { getFailureStatus = value; },
        setPostFailure: value => { postFailure = value; },
        setPostResult: value => { postResult = value; },
        counts: () => ({ postCount, getCount }),
        requiresReload: () => requiresReload
    };
}

test('successful mutation plus failed authoritative GET locks writes and recovery retries GET only', async () => {
    for (const file of ['work-shifts.js', 'salary-payments.js']) {
        for (const status of [404, 503]) {
            const harness = mutationHarness(file);
            harness.setGetFailure(status);
            await assert.rejects(() => harness.submit(), /authoritative reload failed/);
            assert.equal(harness.requiresReload(), true, `${file} must recover after GET ${status}`);
            assert.deepEqual(harness.counts(), { postCount: 1, getCount: 1 });

            await harness.submit();
            assert.deepEqual(harness.counts(), { postCount: 1, getCount: 1 }, 'blocked retry must not repeat POST');

            harness.setGetFailure(null);
            await harness.retryGet();
            assert.equal(harness.requiresReload(), false);
            assert.deepEqual(harness.counts(), { postCount: 1, getCount: 2 }, 'recovery must retry GET only');
        }
    }
});

test('local validation stays editable while uncertain or invalid mutation responses require recovery', async () => {
    for (const file of ['work-shifts.js', 'salary-payments.js']) {
        const local = mutationHarness(file);
        await assert.rejects(() => local.submit(() => { throw new Error('local validation'); }), /local validation/);
        assert.equal(local.requiresReload(), false);
        assert.deepEqual(local.counts(), { postCount: 0, getCount: 0 });

        const network = mutationHarness(file);
        network.setPostFailure(new Error('network failed'));
        await assert.rejects(() => network.submit(), /network failed/);
        assert.equal(network.requiresReload(), true);
        await network.submit();
        assert.deepEqual(network.counts(), { postCount: 1, getCount: 0 }, 'uncertain mutation must not auto-repeat POST');

        const invalid = mutationHarness(file);
        invalid.setPostResult(null);
        await assert.rejects(() => invalid.submit(), /invalid mutation response/);
        assert.equal(invalid.requiresReload(), true);
        assert.deepEqual(invalid.counts(), { postCount: 1, getCount: 0 });
    }
});
