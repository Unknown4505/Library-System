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
        this.checked = false;
        this.options = [];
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
        'posDiscountPreview', 'posDiscountAmount', 'posFinalPricePreview',
        'btnLookupMember', 'posMemberPhoneInput', 'posPointsToUseInput', 'pointsDeductionPreview',
        'memberLookupFormGroup', 'selectedMemberBox', 'selectedMemberName', 'selectedMemberPhone',
        'selectedMemberPoints', 'btnUseMaxPoints', 'posPromotionSelect', 'posVoucherCode',
        'draftPayCash', 'draftPayQR'
    ];
    ids.forEach(id => elements.set(id, new FakeElement()));
    elements.get('draftPayCash').value = 'Cash';
    elements.get('draftPayCash').checked = true;
    elements.get('draftPayQR').value = 'QR';

    return {
        activeElement: new FakeElement('body'),
        addEventListener() {},
        createElement: tag => new FakeElement(tag),
        getElementById: id => elements.get(id) || null,
        querySelector(selector) {
            if (selector === '.modal.show' || selector === 'input[name="__RequestVerificationToken"]') return null;
            if (selector === 'input[name="draftPaymentMethod"]:checked') {
                return elements.get('draftPayQR').checked
                    ? elements.get('draftPayQR')
                    : elements.get('draftPayCash');
            }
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

function loadProductionPos(options = {}) {
    const document = createDocument();
    if (options.storage) {
        const wrapper = new FakeElement();
        wrapper.dataset.cartScope = 'test-cashier';
        const originalGet = document.getElementById;
        document.getElementById = id => id === 'posWrapper' ? wrapper : originalGet(id);
    }
    const window = { addEventListener() {}, print() {} };
    const requests = [];
    const messages = [];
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
        sessionStorage: options.storage,
        showToast(message, type) { messages.push({ message, type }); },
        showLoading() {},
        hideLoading() {},
        fetch: async (url, requestOptions) => {
            requests.push({ url, options: requestOptions });
            if (url.startsWith('/Pos/ScanBarcode?') && options?.book)
                return { ok: true, json: async () => ({ success: true, data: options.book }) };
            if (url.startsWith('/Pos/LookupMember?') && options?.member)
                return { ok: true, json: async () => ({ success: true, data: options.member }) };
            if (url === '/Pos/CheckoutPreview') {
                const payload = JSON.parse(requestOptions.body);
                return { ok: true, json: async () => ({ success: true, data: {
                    checkoutEligible: true,
                    quoteToken: JSON.stringify(payload),
                    automaticDiscountAmount: 0,
                    automaticDiscountRate: 0,
                    discountAmount: 0,
                    totalAmount: payload.items.reduce((sum, item) => sum + item.quantity * 50000, 0),
                    maxPointsAllowed: 0
                } }) };
            }
            return { ok: false, status: 503, json: async () => ({}) };
        }
    };
    context.globalThis = context;

    const moneyPath = path.resolve(__dirname, '../../BookKiosk.CMS/wwwroot/js/money-input.js');
    vm.runInNewContext(fs.readFileSync(moneyPath, 'utf8'), context, { filename: moneyPath });
    const scriptPath = path.resolve(__dirname, '../../BookKiosk.CMS/wwwroot/js/pos.js');
    vm.runInNewContext(fs.readFileSync(scriptPath, 'utf8'), context, { filename: scriptPath });
    window.PosApp.PromoModule.suggestBestPromo = () => {};
    return { PosApp: window.PosApp, document, requests, messages };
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
    assert.equal(requests.length, 1, 'The first click must obtain an authoritative preview.');
    assert.equal(requests[0].url, '/Pos/CheckoutPreview');
    await document.getElementById('btnCheckoutOrder').click();
    assert.equal(requests.length, 3, 'The confirmed click must revalidate pricing before checkout.');
    assert.equal(requests[1].url, '/Pos/CheckoutPreview');
    assert.equal(requests[2].url, '/Pos/Checkout');
    const checkoutPayload = JSON.parse(requests[2].options.body);
    assert.deepEqual(checkoutPayload.items, [{ bookId: 17, quantity: 3 }]);
    assert.equal(checkoutPayload.paymentMethod, 'Cash');
    assert.ok(checkoutPayload.acceptedQuoteToken);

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
    multi.document.getElementById('draftPayCash').checked = false;
    multi.document.getElementById('draftPayQR').checked = true;
    await multi.document.getElementById('btnCheckoutOrder').click();
    await multi.document.getElementById('btnCheckoutOrder').click();
    assert.equal(multi.requests.length, 3);
    const multiPayload = JSON.parse(multi.requests[2].options.body);
    assert.deepEqual(multiPayload.items, [
        { bookId: 17, quantity: 1 },
        { bookId: 18, quantity: 2 }
    ]);
    assert.equal(multiPayload.paymentMethod, 'QR');

    const saved = new Map();
    const storage = {
        getItem: key => saved.get(key) ?? null,
        setItem: (key, value) => saved.set(key, value),
        removeItem: key => saved.delete(key)
    };
    const member = { memberId: 9101, phoneNumber: '0981110001', fullName: 'Test Member', points: 20 };
    const firstVisit = loadProductionPos({ storage, member });
    firstVisit.PosApp.MemberModule.init();
    firstVisit.document.getElementById('posMemberPhoneInput').value = member.phoneNumber;
    await firstVisit.document.getElementById('btnLookupMember').click();
    const pointsInput = firstVisit.document.getElementById('posPointsToUseInput');
    pointsInput.value = '5';
    pointsInput.listeners.input();
    const voucher = firstVisit.document.getElementById('posVoucherCode');
    voucher.value = 'SAVE10';
    firstVisit.document.getElementById('draftPayQR').checked = true;
    firstVisit.PosApp.CartModule.addItemFromApi(baseBook);
    findQuantityInput(firstVisit.document).value = '4';
    assert.equal(firstVisit.PosApp.CartModule.commitPendingQuantityEdits(), true);
    const draft = JSON.parse(saved.get('bookkiosk.pos.draft.test-cashier'));
    assert.deepEqual(draft.items, [{ barcode: baseBook.barcode, quantity: 4 }]);
    assert.equal(draft.context.memberId, member.memberId);
    assert.equal(draft.context.pointsToUse, 5);
    assert.equal(draft.context.promotionId, undefined, 'V9 drafts must not persist a legacy promotion selection.');
    assert.equal(draft.context.voucherCode, 'SAVE10');
    assert.equal(draft.context.paymentMethod, 'QR');

    const secondVisit = loadProductionPos({ storage, member,
        book: { ...baseBook, sellingPrice: 60000, availableStock: 3 } });
    await secondVisit.PosApp.CartModule.restoreDraft();
    assert.ok(secondVisit.messages.some(item => item.message.includes('Đã khôi phục 1 đầu sách')));
    assert.deepEqual(snapshotCart(secondVisit.PosApp.CartModule), [{ bookId: 17, quantity: 4 }]);
    assert.equal(secondVisit.document.getElementById('posSubTotalPrice').textContent, '240.000 ₫');
    assert.equal(secondVisit.document.getElementById('btnCheckoutOrder').disabled, true,
        'Restored quantity must be checked against current stock.');
    assert.equal(secondVisit.PosApp.MemberModule.getMemberId(), member.memberId);
    assert.equal(secondVisit.PosApp.MemberModule.getPointsToUse(), 5);
    assert.equal(secondVisit.document.getElementById('posVoucherCode').value, 'SAVE10');
    assert.equal(secondVisit.document.getElementById('draftPayQR').checked, true);
    findQuantityInput(secondVisit.document).value = '3';
    assert.equal(secondVisit.PosApp.CartModule.commitPendingQuantityEdits(), true);
    secondVisit.PosApp.CartModule.clearCart();
    assert.equal(saved.size, 1, 'Clearing books must retain member and payment selections.');
    secondVisit.PosApp.MemberModule.reset();
    secondVisit.PosApp.PromoModule.reset();
    secondVisit.document.getElementById('draftPayQR').checked = false;
    secondVisit.PosApp.CartModule.saveDraft();
    assert.equal(saved.size, 0, 'A fully cleared draft must be removed.');

    saved.set('bookkiosk.pos.draft.test-cashier', JSON.stringify([{ barcode: baseBook.barcode, quantity: 2 }]));
    const unavailableVisit = loadProductionPos({ storage, book: { ...baseBook, isActive: false } });
    await unavailableVisit.PosApp.CartModule.restoreDraft();
    assert.ok(unavailableVisit.messages.some(item => item.message.includes('không còn khả dụng')));
    assert.equal(saved.size, 0);

    saved.set('bookkiosk.pos.draft.test-cashier', JSON.stringify([{ barcode: baseBook.barcode, quantity: 2 }]));
    const failedVisit = loadProductionPos({ storage });
    await failedVisit.PosApp.CartModule.restoreDraft();
    assert.ok(failedVisit.messages.some(item => item.message.includes('Chưa khôi phục đủ')));
    failedVisit.PosApp.CartModule.addItemFromApi(baseBook);
    assert.deepEqual(snapshotCart(failedVisit.PosApp.CartModule), []);
    assert.equal(saved.size, 1, 'Failed restoration must preserve the stored draft.');

    const zeroPointMember = { memberId: 362, phoneNumber: '0911111234', fullName: 'Zero Point Member', points: 0 };
    const zeroPointVisit = loadProductionPos({ member: zeroPointMember });
    zeroPointVisit.PosApp.MemberModule.init();
    zeroPointVisit.PosApp.CheckoutModule.init();
    zeroPointVisit.PosApp.CartModule.addItemFromApi(baseBook);
    zeroPointVisit.document.getElementById('posMemberPhoneInput').value = zeroPointMember.phoneNumber;
    await zeroPointVisit.document.getElementById('btnCheckoutOrder').click();
    await zeroPointVisit.document.getElementById('btnCheckoutOrder').click();
    assert.deepEqual(zeroPointVisit.requests.map(request => request.url), [
        `/Pos/LookupMember?phone=${zeroPointMember.phoneNumber}`,
        '/Pos/CheckoutPreview', '/Pos/CheckoutPreview', '/Pos/Checkout'
    ], 'Checkout must resolve a typed zero-point member before creating the order.');
    assert.equal(JSON.parse(zeroPointVisit.requests[3].options.body).memberId, zeroPointMember.memberId);
    assert.equal(JSON.parse(zeroPointVisit.requests[3].options.body).pointsToUse, 0);

    const pointsVisit = loadProductionPos({ member });
    pointsVisit.PosApp.MemberModule.init();
    pointsVisit.PosApp.CheckoutModule.init();
    pointsVisit.PosApp.CartModule.addItemFromApi(baseBook);
    pointsVisit.document.getElementById('posMemberPhoneInput').value = member.phoneNumber;
    await pointsVisit.document.getElementById('btnLookupMember').click();
    pointsVisit.document.getElementById('posPointsToUseInput').value = '5';
    pointsVisit.document.getElementById('posPointsToUseInput').listeners.input();
    await pointsVisit.document.getElementById('btnCheckoutOrder').click();
    await pointsVisit.document.getElementById('btnCheckoutOrder').click();
    const pointsPayload = JSON.parse(pointsVisit.requests.at(-1).options.body);
    assert.equal(pointsPayload.memberId, member.memberId);
    assert.equal(pointsPayload.pointsToUse, 5, 'Selected points must reach the checkout API.');

    const unresolvedVisit = loadProductionPos();
    unresolvedVisit.PosApp.MemberModule.init();
    unresolvedVisit.PosApp.CheckoutModule.init();
    unresolvedVisit.PosApp.CartModule.addItemFromApi(baseBook);
    unresolvedVisit.document.getElementById('posMemberPhoneInput').value = zeroPointMember.phoneNumber;
    await unresolvedVisit.document.getElementById('btnCheckoutOrder').click();
    assert.deepEqual(unresolvedVisit.requests.map(request => request.url),
        [`/Pos/LookupMember?phone=${zeroPointMember.phoneNumber}`],
        'A member lookup failure must never silently create a guest order.');

    console.log('PASS pos-quantity-runtime: stock refresh, checkout guard, draft restoration, removal');
}

run().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
