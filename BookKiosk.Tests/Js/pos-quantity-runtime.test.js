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
        'btnCheckoutOrder', 'posDiscountPreview', 'posDiscountAmount', 'posFinalPricePreview'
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
    const window = { addEventListener() {} };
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
        setInterval() { return 0; },
        clearInterval() {},
        setTimeout(callback) { callback(); return 0; },
        clearTimeout() {},
        confirm() { return true; },
        showToast() {},
        showLoading() {},
        hideLoading() {},
        fetch: async () => { throw new Error('Unexpected fetch in cart runtime test.'); }
    };
    context.globalThis = context;

    const scriptPath = path.resolve(__dirname, '../../BookKiosk.CMS/wwwroot/js/pos.js');
    vm.runInNewContext(fs.readFileSync(scriptPath, 'utf8'), context, { filename: scriptPath });
    window.PosApp.PromoModule.suggestBestPromo = () => {};
    return { PosApp: window.PosApp, document };
}

function findQuantityInput(document) {
    const inputs = document.querySelectorAll('#posCartTableBody .cart-item-row .qty-input');
    assert.equal(inputs.length, 1, 'Cart must render exactly one quantity input for one book.');
    return inputs[0];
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

function run() {
    const { PosApp, document } = loadProductionPos();
    const cart = PosApp.CartModule;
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

    findQuantityButton(document, '-').listeners.click();
    assert.deepEqual(
        snapshotCart(cart),
        [{ bookId: 17, quantity: 4 }],
        'Minus must move an overstocked line one step toward the latest stock.'
    );
    assert.equal(cart.commitPendingQuantityEdits(), false, 'Checkout validation must reject quantity 4 while stock is 3.');

    findQuantityButton(document, '-').listeners.click();
    assert.deepEqual(snapshotCart(cart), [{ bookId: 17, quantity: 3 }]);
    assert.equal(cart.commitPendingQuantityEdits(), true);
    assert.equal(document.getElementById('btnCheckoutOrder').disabled, false);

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

    console.log('PASS pos-quantity-runtime: stock refresh, recovery decrease, checkout guard, removal');
}

run();
