const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

class FakeClassList {
    constructor() { this.values = new Set(); }
    add(...values) { values.forEach(value => this.values.add(value)); }
    remove(...values) { values.forEach(value => this.values.delete(value)); }
    contains(value) { return this.values.has(value); }
}

class FakeElement {
    constructor(tagName = 'div') {
        this.tagName = tagName.toUpperCase();
        this.children = [];
        this.dataset = {};
        this.classList = new FakeClassList();
        this.listeners = {};
        this.style = {};
        this.value = '';
        this.textContent = '';
        this.disabled = false;
        this.parentElement = null;
    }

    set className(value) {
        this._className = value;
        this.classList = new FakeClassList();
        String(value).split(/\s+/).filter(Boolean).forEach(item => this.classList.add(item));
    }

    get className() { return this._className || ''; }
    appendChild(child) { child.parentElement = this; this.children.push(child); return child; }
    remove() {
        if (this.parentElement) {
            this.parentElement.children = this.parentElement.children.filter(child => child !== this);
        }
    }
    addEventListener(type, callback) { this.listeners[type] = callback; }
    setAttribute(name, value) { this[name] = String(value); }
    click() { return this.listeners.click?.({ target: this, currentTarget: this }); }
    matches() { return false; }
    focus() {}
    select() {}
    blur() {}
    scrollIntoView() {}
    closest(selector) {
        let current = this;
        while (current) {
            if (selector === '.cart-item-row' && current.classList.contains('cart-item-row')) return current;
            current = current.parentElement;
        }
        return null;
    }
    querySelectorAll(selector) {
        const matches = [];
        const visit = element => {
            for (const child of element.children) {
                if (selector.startsWith('.') && child.classList.contains(selector.slice(1))) matches.push(child);
                visit(child);
            }
        };
        visit(this);
        return matches;
    }
}

function createDocument() {
    const elements = new Map();
    const ids = [
        'posCartTableBody', 'cartEmptyRow', 'cartItemCountBadge', 'posSubTotalPrice',
        'btnCheckoutOrder', 'btnCheckoutText', 'btnRetryEndpoint', 'endpointUnavailableBox',
        'posDiscountPreview', 'posDiscountAmount', 'posFinalPricePreview'
    ];
    ids.forEach(id => elements.set(id, new FakeElement()));

    return {
        activeElement: new FakeElement('body'),
        addEventListener() {},
        createElement: tag => new FakeElement(tag),
        getElementById: id => elements.get(id) || null,
        querySelector(selector) {
            if (selector === '.modal.show' || selector === 'input[name="__RequestVerificationToken"]') return null;
            return null;
        },
        querySelectorAll(selector) {
            if (selector === '#posCartTableBody .cart-item-row .qty-input') {
                return elements.get('posCartTableBody').querySelectorAll('.qty-input');
            }
            return [];
        }
    };
}

function loadProductionPos() {
    const document = createDocument();
    const window = { addEventListener() {}, print() {} };
    const requests = [];
    const context = {
        window,
        document,
        console,
        Intl,
        Date,
        Number,
        Math,
        Array,
        JSON,
        String,
        RegExp,
        Node: { ELEMENT_NODE: 1 },
        MutationObserver: class { observe() {} },
        setInterval() { return 0; },
        clearInterval() {},
        setTimeout(callback) { callback(); return 0; },
        clearTimeout() {},
        confirm() { return true; },
        showToast() {},
        showLoading() {},
        hideLoading() {},
        fetch: async (url, options) => {
            requests.push({ url, options });
            return { ok: false, status: 503, json: async () => ({}) };
        }
    };
    context.globalThis = context;

    const moneyPath = path.resolve(__dirname, '../../BookKiosk.CMS/wwwroot/js/money-input.js');
    vm.runInNewContext(fs.readFileSync(moneyPath, 'utf8'), context, { filename: moneyPath });
    const scriptPath = path.resolve(__dirname, '../../BookKiosk.CMS/wwwroot/js/pos.js');
    vm.runInNewContext(fs.readFileSync(scriptPath, 'utf8'), context, { filename: scriptPath });
    window.PosApp.PromoModule.suggestBestPromo = () => {};
    return { PosApp: window.PosApp, document, requests };
}

function findQuantityInput(document) {
    const inputs = document.querySelectorAll('#posCartTableBody .cart-item-row .qty-input');
    assert.equal(inputs.length, 1, 'Cart must render exactly one quantity input for one book.');
    return inputs[0];
}

function findQuantityInputFor(document, bookId) {
    const input = document.querySelectorAll('#posCartTableBody .cart-item-row .qty-input')
        .find(candidate => Number(candidate.closest('.cart-item-row')?.dataset.bookId) === bookId);
    assert.ok(input, `Cart must render a quantity input for book ${bookId}.`);
    return input;
}

function findQuantityButton(document, label) {
    const tableBody = document.getElementById('posCartTableBody');
    const button = tableBody.querySelectorAll('.qty-btn').find(item => item.textContent === label);
    assert.ok(button, `Cart must render the ${label} quantity button.`);
    return button;
}

function snapshotCart(cart) {
    return JSON.parse(JSON.stringify(cart.getItems()));
}

async function run() {
    const { PosApp, document, requests } = loadProductionPos();
    const cart = PosApp.CartModule;
    PosApp.CheckoutModule.init();
    const baseBook = {
        bookId: 17,
        barcode: '9780000000017',
        title: 'Runtime quantity test',
        sellingPrice: 50000,
        availableStock: 10,
        isActive: true
    };

    cart.addItemFromApi(baseBook);
    let input = findQuantityInput(document);
    input.value = '8';
    assert.equal(cart.commitPendingQuantityEdits(), true);
    assert.deepEqual(snapshotCart(cart), [{ bookId: 17, quantity: 8 }]);

    cart.addItemFromApi({ ...baseBook, availableStock: 8 });
    assert.deepEqual(
        snapshotCart(cart),
        [{ bookId: 17, quantity: 8 }],
        'A duplicate scan must use the latest lower stock and must not create a second row.'
    );

    cart.addItemFromApi({ ...baseBook, availableStock: 12 });
    assert.deepEqual(
        snapshotCart(cart),
        [{ bookId: 17, quantity: 9 }],
        'A duplicate scan must refresh stock before increasing quantity.'
    );

    input = findQuantityInput(document);
    input.value = '11';
    assert.equal(cart.commitPendingQuantityEdits(), true);
    assert.deepEqual(snapshotCart(cart), [{ bookId: 17, quantity: 11 }]);

    input = findQuantityInput(document);
    input.value = '13';
    assert.equal(cart.commitPendingQuantityEdits(), false);
    assert.deepEqual(
        snapshotCart(cart),
        [{ bookId: 17, quantity: 11 }],
        'Invalid pending input must not overwrite the last valid quantity.'
    );

    cart.clearCart();
    cart.addItemFromApi({ ...baseBook, availableStock: 20 });
    input = findQuantityInput(document);
    input.value = '5';
    assert.equal(cart.commitPendingQuantityEdits(), true);

    cart.addItemFromApi({ ...baseBook, availableStock: 3 });
    assert.deepEqual(snapshotCart(cart), [{ bookId: 17, quantity: 5 }]);
    assert.equal(document.getElementById('btnCheckoutOrder').disabled, true);

    input = findQuantityInput(document);
    input.value = '4';
    assert.equal(
        cart.commitPendingQuantityEdits(),
        false,
        'A recovery edit may be committed, but checkout must remain blocked while quantity 4 exceeds stock 3.'
    );
    assert.deepEqual(
        snapshotCart(cart),
        [{ bookId: 17, quantity: 4 }],
        'The recovery edit must not be silently clamped.'
    );
    document.getElementById('btnRetryEndpoint').click();
    await Promise.resolve();
    assert.equal(requests.length, 0, 'Retry must not POST while any cart line exceeds latest stock.');

    findQuantityButton(document, '-').listeners.click();
    assert.deepEqual(snapshotCart(cart), [{ bookId: 17, quantity: 3 }]);
    assert.equal(cart.commitPendingQuantityEdits(), true);
    assert.equal(document.getElementById('btnCheckoutOrder').disabled, false);

    await document.getElementById('btnCheckoutOrder').click();
    assert.equal(requests.length, 1, 'A valid cart must issue exactly one checkout request.');
    assert.equal(requests[0].url, '/Pos/Checkout');
    assert.deepEqual(JSON.parse(requests[0].options.body).items, [{ bookId: 17, quantity: 3 }]);

    findQuantityButton(document, '+').listeners.click();
    assert.deepEqual(
        snapshotCart(cart),
        [{ bookId: 17, quantity: 3 }],
        'Plus must remain blocked above the latest stock.'
    );

    cart.addItemFromApi({ ...baseBook, availableStock: 0 });
    findQuantityButton(document, '-').listeners.click();
    findQuantityButton(document, '-').listeners.click();
    findQuantityButton(document, '-').listeners.click();
    assert.deepEqual(snapshotCart(cart), [], 'Stock zero must still allow recovery by removing the line.');

    const multi = loadProductionPos();
    multi.PosApp.CheckoutModule.init();
    const secondBook = { ...baseBook, bookId: 18, barcode: '9780000000018', title: 'Second row' };
    multi.PosApp.CartModule.addItemFromApi({ ...baseBook, availableStock: 5 });
    multi.PosApp.CartModule.addItemFromApi({ ...secondBook, availableStock: 5 });
    findQuantityInputFor(multi.document, 18).value = '4';
    assert.equal(multi.PosApp.CartModule.commitPendingQuantityEdits(), true);
    multi.PosApp.CartModule.addItemFromApi({ ...secondBook, availableStock: 2 });
    findQuantityInputFor(multi.document, 18).value = '3';
    multi.document.getElementById('btnRetryEndpoint').click();
    await Promise.resolve();
    assert.equal(multi.requests.length, 0, 'Retry must scan every row and block when one recovered row is still overstocked.');
    findQuantityInputFor(multi.document, 18).value = '2';
    await multi.document.getElementById('btnCheckoutOrder').click();
    assert.equal(multi.requests.length, 1);
    assert.deepEqual(JSON.parse(multi.requests[0].options.body).items, [
        { bookId: 17, quantity: 1 },
        { bookId: 18, quantity: 2 }
    ]);

    console.log('PASS pos-quantity-runtime: stock refresh, recovery decrease, actual checkout guard, removal');
}

run().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
