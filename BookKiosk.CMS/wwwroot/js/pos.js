/**
 * ====================================================================
 * POS BÁN TẠI QUẦY (PHÂN HỆ G) - CLIENT JAVASCRIPT
 * Module hóa: Scan, Cart, Member, Promo, Checkout, Timer, Poll, Clock
 * Tuân thủ nghiêm ngặt Thin Client: Không tự tính tiền giảm/thực trả
 * ====================================================================
 */

(function (window, document) {
    'use strict';

    // Namespace toàn cục
    const PosApp = {};

    // Helper trích xuất Anti-Forgery Token
    function getAntiForgeryToken() {
        const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
        return tokenInput ? tokenInput.value : '';
    }

    function orderStatus(data) {
        if (data?.isPaid || data?.status === 2) return 'paid';
        if (data?.isCancelled || data?.status === 3) return 'cancelled';
        return String(data?.status ?? data?.statusString ?? '').toLowerCase();
    }

    // Helper định dạng tiền VNĐ chuẩn hiển thị
    function formatMoneyVnd(amount) {
        return window.BookKioskMoneyInput.formatVnd(amount ?? 0);
    }

    // Helper định dạng ngày giờ VN
    function formatDateTime(dtStr) {
        if (!dtStr) return '--/--/---- --:--';
        try {
            const dt = new Date(dtStr);
            return dt.toLocaleString('vi-VN', {
                hour: '2-digit', minute: '2-digit', second: '2-digit',
                day: '2-digit', month: '2-digit', year: 'numeric'
            });
        } catch {
            return dtStr;
        }
    }

    // ====================================================================
    // 1. SCAN MODULE: Súng quét mã vạch & Quản lý Focus
    // ====================================================================
    PosApp.ScanModule = (function () {
        let keyBuffer = '';
        let lastKeyTime = Date.now();
        const SCANNER_THRESHOLD_MS = 50;

        function init() {
            window.addEventListener('keydown', handleGlobalKeydown);

            const devInput = document.getElementById('devBarcodeInput');
            const devBtn = document.getElementById('btnDevBarcodeScan');
            if (devInput && devBtn) {
                devBtn.addEventListener('click', function () {
                    const code = devInput.value.trim();
                    if (code) {
                        PosApp.CartModule.addByBarcode(code);
                        devInput.value = '';
                    }
                });

                devInput.addEventListener('keydown', function (e) {
                    if (e.key === 'Enter') {
                        e.preventDefault();
                        devBtn.click();
                    }
                });
            }
        }

        function handleGlobalKeydown(e) {
            // Phím tắt F9: Chỉ tạo đơn hàng ở trạng thái Draft
            if (e.key === 'F9') {
                e.preventDefault();
                const draftPanel = document.getElementById('posDraftPanel');
                const checkoutBtn = document.getElementById('btnCheckoutOrder');
                if (draftPanel && !draftPanel.classList.contains('d-none') && checkoutBtn && !checkoutBtn.disabled) {
                    checkoutBtn.click();
                }
                return;
            }

            const activeTag = document.activeElement ? document.activeElement.tagName : '';
            const isModalOpen = document.querySelector('.modal.show');
            if (isModalOpen || ['INPUT', 'SELECT', 'TEXTAREA'].includes(activeTag)) {
                return;
            }

            const currentTime = Date.now();
            const timeDiff = currentTime - lastKeyTime;
            lastKeyTime = currentTime;

            if (e.key === 'Enter') {
                if (keyBuffer.length >= 3) {
                    e.preventDefault();
                    const barcode = keyBuffer;
                    keyBuffer = '';
                    PosApp.CartModule.addByBarcode(barcode);
                } else {
                    keyBuffer = '';
                }
                return;
            }

            if (e.key.length === 1) {
                if (timeDiff > SCANNER_THRESHOLD_MS && keyBuffer.length > 0) {
                    keyBuffer = '';
                }
                keyBuffer += e.key;
            }
        }

        function refocusScanner() {
            const activeTag = document.activeElement ? document.activeElement.tagName : '';
            const isModalOpen = document.querySelector('.modal.show');
            if (!isModalOpen && !['INPUT', 'SELECT', 'TEXTAREA'].includes(activeTag)) {
                const devInput = document.getElementById('devBarcodeInput');
                if (devInput) {
                    devInput.focus();
                }
            }
        }

        return {
            init: init,
            refocusScanner: refocusScanner
        };
    })();

    // ====================================================================
    // 2. CART MODULE: Quản lý giỏ hàng & Tính Tạm tính Preview
    // ====================================================================
    PosApp.CartModule = (function () {
        let cartItems = [];
        let searchPagination;
        let draftRestoreBlocked = false;
        let restoringDraft = false;
        let storageWarningShown = false;
        const cartScope = document.getElementById('posWrapper')?.dataset.cartScope;
        const draftKey = cartScope ? `bookkiosk.pos.draft.${cartScope}` : null;

        function warnStorageUnavailable() {
            if (storageWarningShown) return;
            storageWarningShown = true;
            if (typeof showToast === 'function')
                showToast('Trình duyệt không lưu được đơn tạm. Sách và thông tin thanh toán có thể mất khi rời trang.', 'warning');
        }

        function getDraftContext() {
            const member = PosApp.MemberModule.getDraftState();
            return {
                memberPhone: member.phone,
                memberId: member.memberId,
                pointsToUse: member.pointsToUse,
                voucherCode: document.getElementById('posVoucherCode')?.value || '',
                paymentMethod: document.getElementById('draftPayQR')?.checked ? 'QR' : 'Cash',
                shiftId: document.getElementById('posActiveShift')?.value || '',
                assignmentId: document.getElementById('posActiveEmployee')?.value || ''
            };
        }

        function saveDraft() {
            if (!draftKey || draftRestoreBlocked || restoringDraft) return;
            try {
                const context = getDraftContext();
                if (cartItems.length === 0 && !context.memberPhone &&
                    !context.voucherCode && context.paymentMethod === 'Cash' && !context.shiftId) {
                    sessionStorage.removeItem(draftKey);
                } else {
                    sessionStorage.setItem(draftKey, JSON.stringify({ version: 2,
                        items: cartItems.map(item => ({ barcode: item.barcode, quantity: item.quantity })),
                        context }));
                }
            } catch (error) {
                console.warn('Không thể lưu đơn tạm trên trình duyệt:', error);
                warnStorageUnavailable();
            }
        }

        function clearSavedDraft() {
            if (!draftKey) return;
            try { sessionStorage.removeItem(draftKey); }
            catch (_) { warnStorageUnavailable(); }
        }

        async function restoreDraft() {
            if (!draftKey) return;
            let raw;
            try { raw = sessionStorage.getItem(draftKey); }
            catch (_) { warnStorageUnavailable(); return; }
            let saved;
            try { saved = JSON.parse(raw || '[]'); }
            catch (_) { saved = null; }
            const rows = Array.isArray(saved) ? saved :
                saved?.version === 2 && Array.isArray(saved.items) ? saved.items : null;
            const context = !Array.isArray(saved) && saved?.version === 2 &&
                saved.context && typeof saved.context === 'object' && !Array.isArray(saved.context)
                ? saved.context : null;
            if (!rows || (!Array.isArray(saved) && !context)) {
                clearSavedDraft();
                if (typeof showToast === 'function')
                    showToast('Dữ liệu đơn tạm không hợp lệ và đã được xóa. Vui lòng nhập lại.', 'warning');
                return;
            }
            if (rows.length === 0 && !context) return;

            const restored = [];
            let failedLookup = false;
            let unavailableCount = 0;
            const tooManyRows = rows.length > 100;
            restoringDraft = true;
            try {
                for (const row of rows.slice(0, 100)) {
                    if (typeof row?.barcode !== 'string' || !/^[A-Za-z0-9_-]{1,64}$/.test(row.barcode)
                        || !Number.isSafeInteger(row.quantity) || row.quantity < 1) { unavailableCount++; continue; }
                    try {
                        const response = await fetch(`/Pos/ScanBarcode?barcode=${encodeURIComponent(row.barcode)}`,
                            { headers: { 'Accept': 'application/json' } });
                        if (!response.ok) { failedLookup = true; continue; }
                        const result = await response.json();
                        const book = result.data;
                        if (!result.success && result.statusCode !== 404) { failedLookup = true; continue; }
                        if (!result.success || !book?.isActive || book.barcode !== row.barcode) { unavailableCount++; continue; }
                        const stock = Math.max(0, Number(book.availableStock) || 0);
                        restored.push({ bookId: book.bookId, barcode: book.barcode, title: book.title,
                            unitPrice: Number(book.sellingPrice) || 0, availableStock: stock, quantity: row.quantity });
                    } catch (_) { failedLookup = true; }
                }
                // Never expose a partial cart for checkout when a lookup failed.
                // Keep the original draft for the next visit instead.
                draftRestoreBlocked = failedLookup || tooManyRows;
                cartItems = draftRestoreBlocked ? [] : restored;
                if (context) {
                    PosApp.PromoModule.restoreDraft(context);
                    const qrRadio = document.getElementById('draftPayQR');
                    if (qrRadio) qrRadio.checked = context.paymentMethod === 'QR';
                    const cashRadio = document.getElementById('draftPayCash');
                    if (cashRadio) cashRadio.checked = context.paymentMethod !== 'QR';
                    const memberReady = await PosApp.MemberModule.restoreDraft(context);
                    const assignmentReady = await PosApp.AssignmentModule.restoreDraft(context);
                    if (!memberReady || !assignmentReady) {
                        draftRestoreBlocked = true;
                        cartItems = [];
                    }
                }
            } finally {
                restoringDraft = false;
            }
            renderCart(false);
            if (!draftRestoreBlocked) saveDraft();
            if (draftRestoreBlocked && typeof showToast === 'function') {
                const message = tooManyRows
                    ? 'Giỏ tạm có quá nhiều đầu sách để khôi phục. Hãy xóa giỏ tạm để bắt đầu lại.'
                    : 'Chưa khôi phục đủ giỏ tạm. Hãy tải lại trang khi kết nối ổn định hoặc xóa giỏ tạm để bắt đầu lại.';
                showToast(message, 'warning');
            }
            else {
                if (restored.length > 0 && typeof showToast === 'function')
                    showToast(`Đã khôi phục ${restored.length} đầu sách trong giỏ tạm.`, 'info');
                else if (context && typeof showToast === 'function')
                    showToast('Đã khôi phục thông tin đơn tạm.', 'info');
                if (unavailableCount > 0 && typeof showToast === 'function')
                    showToast(`${unavailableCount} đầu sách trong giỏ tạm không còn khả dụng và đã được bỏ qua.`, 'warning');
            }
        }

        function init() {
            const btnClear = document.getElementById('btnClearCart');
            if (btnClear) {
                btnClear.addEventListener('click', function () {
                    if (cartItems.length === 0 && !draftRestoreBlocked) return;
                    const prompt = draftRestoreBlocked
                        ? 'Giỏ tạm chưa tải đủ. Bạn có chắc muốn xóa giỏ đã lưu và bắt đầu lại?'
                        : 'Bạn có chắc chắn muốn xóa toàn bộ sản phẩm trong giỏ hàng hiện tại?';
                    if (confirm(prompt)) {
                        clearCart();
                        if (typeof showToast === 'function') {
                            showToast('Đã xóa sạch giỏ hàng.', 'info');
                        }
                    }
                });
            }

            const btnSearch = document.getElementById('btnSearchBooks');
            const searchKeyword = document.getElementById('posSearchKeyword');
            const searchCategory = document.getElementById('posSearchCategory');
            const btnClearSearch = document.getElementById('btnClearSearch');
            const btnCloseSearchResults = document.getElementById('btnCloseSearchResults');

            if (btnSearch && searchKeyword) {
                searchPagination = window.CmsPagination.create(document.getElementById('posSearchPagination'), {
                    async loadPage(query, signal) {
                        const params = new URLSearchParams(Object.entries(query).filter(([, value]) => value !== ''));
                        const response = await fetch('/Pos/SearchBooks?' + params, {
                            signal, headers: { Accept: 'application/json' }
                        });
                        if (response.redirected || response.status === 401 || response.status === 403)
                            throw new Error('Phiên đăng nhập đã hết hạn hoặc bạn không có quyền tìm sách.');
                        if (!response.ok) throw new Error('Không tải được kết quả tìm kiếm sách.');
                        const result = await response.json();
                        if (!result.success) throw new Error(result.message || 'Không tải được kết quả tìm kiếm sách.');
                        return result.data;
                    },
                    render(data) {
                        renderSearchResults(data.items, data.totalCount);
                        document.querySelector('.pos-search-shell')
                            ?.dispatchEvent(new CustomEvent('bookkiosk:advanced-search-applied'));
                    },
                    loading(active) {
                        const list = document.getElementById('posSearchResultsList');
                        list.setAttribute('aria-busy', String(active));
                        if (active) {
                            list.replaceChildren();
                            document.getElementById('searchResultCount').textContent = '…';
                        }
                    },
                    message() {
                        document.getElementById('posSearchResultsList').replaceChildren();
                        document.getElementById('searchResultCount').textContent = '—';
                    }
                });
                btnSearch.addEventListener('click', performBookSearch);
                searchCategory.addEventListener('change', () => {
                    if (searchCategory.value || searchKeyword.value.trim()) performBookSearch();
                    else hideSearchResults();
                });
                searchKeyword.addEventListener('keydown', function (e) {
                    if (e.key === 'Enter') {
                        e.preventDefault();
                        performBookSearch();
                    }
                });
            }

            if (btnClearSearch) {
                btnClearSearch.addEventListener('click', function () {
                    searchKeyword.value = '';
                    searchCategory.value = '';
                    const area = document.getElementById('posSearchArea');
                    const priceMin = document.getElementById('posPriceMin');
                    const priceMax = document.getElementById('posPriceMax');
                    const availableOnly = document.getElementById('posAvailableOnly');
                    if (area) area.value = '';
                    if (priceMin) priceMin.value = '';
                    if (priceMax) priceMax.value = '';
                    if (availableOnly) availableOnly.checked = true;
                    hideSearchResults();
                    document.querySelector('.pos-search-shell')
                        ?.dispatchEvent(new CustomEvent('bookkiosk:advanced-search-applied'));
                });
            }

            if (btnCloseSearchResults) {
                btnCloseSearchResults.addEventListener('click', hideSearchResults);
            }
        }

        async function addByBarcode(barcode) {
            barcode = barcode.trim();
            if (!barcode) return;

            if (typeof showLoading === 'function') showLoading('Đang tra cứu mã vạch...');

            try {
                const response = await fetch(`/Pos/ScanBarcode?barcode=${encodeURIComponent(barcode)}`, {
                    headers: { 'Accept': 'application/json' }
                });
                const result = await response.json();

                if (result.success && result.data) {
                    addItemFromApi(result.data);
                } else {
                    if (typeof showToast === 'function') {
                        showToast(result.message || `Không tìm thấy sách với mã vạch: ${barcode}`, 'warning');
                    }
                }
            } catch (err) {
                console.error('Lỗi khi quét barcode:', err);
                if (typeof showToast === 'function') {
                    showToast('Lỗi kết nối khi quét mã vạch.', 'danger');
                }
            } finally {
                if (typeof hideLoading === 'function') hideLoading();
                PosApp.ScanModule.refocusScanner();
            }
        }

        function addItemFromApi(book) {
            if (draftRestoreBlocked) {
                if (typeof showToast === 'function')
                    showToast('Giỏ tạm chưa khôi phục đủ. Hãy tải lại trang hoặc xóa giỏ tạm trước khi thêm sách.', 'warning');
                return;
            }
            if (!book.isActive) {
                if (typeof showToast === 'function') {
                    showToast(`Sách "${book.title}" đã ngừng kinh doanh.`, 'warning');
                }
                return;
            }

            const latestAvailableStock = Math.max(0, Number(book.availableStock) || 0);
            const existing = cartItems.find(i => i.bookId === book.bookId);
            if (existing) {
                // The scan response is the freshest stock snapshot. Keep the cart row
                // identity, but never validate a duplicate scan against stale stock.
                existing.availableStock = latestAvailableStock;
                if (!setQuantity(existing.bookId, existing.quantity + 1)) return;
            } else if (latestAvailableStock <= 0) {
                if (typeof showToast === 'function') {
                    showToast(`Sách "${book.title}" hiện đã hết hàng trong kho.`, 'danger');
                }
                return;
            } else {
                cartItems.push({
                    bookId: book.bookId,
                    barcode: book.barcode,
                    title: book.title,
                    unitPrice: Number(book.sellingPrice) || 0,
                    availableStock: latestAvailableStock,
                    quantity: 1
                });

                renderCart();
            }

            if (typeof showToast === 'function') {
                showToast(`Đã thêm: ${book.title}`, 'success');
            }
        }

        function setQuantity(bookId, requestedQuantity, options = {}) {
            const item = cartItems.find(i => i.bookId === bookId);
            if (!item) return false;

            const normalizedQuantity = typeof requestedQuantity === 'string'
                ? requestedQuantity.trim()
                : requestedQuantity;
            const hasValidIntegerFormat = typeof normalizedQuantity === 'number'
                ? Number.isInteger(normalizedQuantity)
                : /^\d+$/.test(normalizedQuantity);
            const targetQty = Number(normalizedQuantity);

            if (!hasValidIntegerFormat || !Number.isSafeInteger(targetQty) || targetQty < 1) {
                if (options.removeWhenZero && targetQty <= 0) {
                    if (confirm(`Bạn có muốn xóa cuốn "${item.title}" khỏi giỏ hàng?`)) {
                        removeItem(bookId);
                        return true;
                    }
                } else if (typeof showToast === 'function') {
                    showToast('Số lượng phải là số nguyên lớn hơn hoặc bằng 1.', 'warning');
                }

                renderCart();
                return false;
            }

            // A stock refresh can leave an existing cart line temporarily above stock.
            // Allow only movements toward a valid state; increases and unchanged
            // overstock values remain invalid, including the checkout revalidation.
            const isRecoveryDecrease = targetQty < item.quantity;
            if (targetQty > item.availableStock && !isRecoveryDecrease) {
                if (typeof showToast === 'function') {
                    const message = item.quantity > item.availableStock
                        ? `Tồn kho vừa thay đổi, hiện chỉ còn ${item.availableStock} cuốn. Vui lòng giảm số lượng trước khi tạo đơn.`
                        : `Không thể vượt quá tồn kho khả dụng (${item.availableStock} cuốn)!`;
                    showToast(message, 'warning');
                }
                renderCart();
                return false;
            }

            if (item.quantity !== targetQty) {
                item.quantity = targetQty;
                renderCart();

                if (targetQty > item.availableStock && typeof showToast === 'function') {
                    showToast(
                        `Đã giảm số lượng. Vui lòng tiếp tục giảm về tối đa ${item.availableStock} cuốn trước khi thanh toán.`,
                        'warning');
                }
            }

            return true;
        }

        function updateQuantity(bookId, delta) {
            const item = cartItems.find(i => i.bookId === bookId);
            if (!item) return;
            setQuantity(bookId, item.quantity + delta, { removeWhenZero: true });
        }

        function removeItem(bookId) {
            cartItems = cartItems.filter(i => i.bookId !== bookId);
            renderCart();
        }

        function clearCart() {
            draftRestoreBlocked = false;
            cartItems = [];
            renderCart();
        }

        function calculateSubTotal() {
            return cartItems.reduce((sum, item) => sum + (item.unitPrice * item.quantity), 0);
        }

        function renderCart(persist = true) {
            if (PosApp.PromoModule?.clearPreview) PosApp.PromoModule.clearPreview();
            if (persist) saveDraft();
            const tbody = document.getElementById('posCartTableBody');
            const emptyRow = document.getElementById('cartEmptyRow');
            const badgeCount = document.getElementById('cartItemCountBadge');
            const subTotalDisplay = document.getElementById('posSubTotalPrice');
            const checkoutBtn = document.getElementById('btnCheckoutOrder');

            if (!tbody) return;

            const oldRows = tbody.querySelectorAll('.cart-item-row');
            oldRows.forEach(r => r.remove());

            if (cartItems.length === 0) {
                if (emptyRow) emptyRow.classList.remove('d-none');
                if (badgeCount) badgeCount.textContent = '0';
                if (subTotalDisplay) subTotalDisplay.textContent = '0 ₫';
                if (checkoutBtn) checkoutBtn.disabled = true;
                return;
            }

            if (emptyRow) emptyRow.classList.add('d-none');

            let totalQty = 0;

            cartItems.forEach((item, index) => {
                totalQty += item.quantity;
                const lineTotal = item.unitPrice * item.quantity;

                const tr = document.createElement('tr');
                tr.className = 'cart-item-row';
                tr.dataset.bookId = item.bookId;

                // 1. STT
                const tdStt = document.createElement('td');
                tdStt.className = 'text-center fw-semibold text-muted';
                tdStt.textContent = (index + 1).toString();
                tr.appendChild(tdStt);

                // 2. Tên sách & Mã vạch
                const tdTitle = document.createElement('td');
                tdTitle.className = 'cart-item-title-col';
                const titleDiv = document.createElement('div');
                titleDiv.className = 'fw-bold text-dark cart-item-title';
                titleDiv.textContent = item.title;

                const barcodeSpan = document.createElement('span');
                barcodeSpan.className = 'badge bg-light text-secondary border font-monospace small';
                barcodeSpan.textContent = item.barcode;

                tdTitle.appendChild(titleDiv);
                tdTitle.appendChild(barcodeSpan);
                tr.appendChild(tdTitle);

                // 3. Đơn giá
                const tdPrice = document.createElement('td');
                tdPrice.className = 'text-end fw-semibold text-dark';
                tdPrice.textContent = formatMoneyVnd(item.unitPrice);
                tr.appendChild(tdPrice);

                // 4. Số lượng
                const tdQty = document.createElement('td');
                tdQty.className = 'text-center';

                const qtyGroup = document.createElement('div');
                qtyGroup.className = 'd-inline-flex align-items-center gap-1';

                const btnMinus = document.createElement('button');
                btnMinus.type = 'button';
                btnMinus.className = 'btn btn-sm btn-outline-secondary qty-btn';
                btnMinus.textContent = '-';
                btnMinus.addEventListener('click', () => updateQuantity(item.bookId, -1));

                const qtyInput = document.createElement('input');
                qtyInput.type = 'number';
                qtyInput.min = '1';
                qtyInput.max = item.availableStock.toString();
                qtyInput.step = '1';
                qtyInput.inputMode = 'numeric';
                qtyInput.className = 'form-control form-control-sm qty-input fw-bold text-center';
                qtyInput.value = item.quantity.toString();
                qtyInput.setAttribute('aria-label', `Số lượng ${item.title}`);
                qtyInput.addEventListener('focus', () => qtyInput.select());
                qtyInput.addEventListener('change', () => setQuantity(item.bookId, qtyInput.value));
                qtyInput.addEventListener('keydown', e => {
                    if (['e', 'E', '+', '-', '.', ','].includes(e.key)) {
                        e.preventDefault();
                        return;
                    }
                    if (e.key === 'Enter') {
                        e.preventDefault();
                        qtyInput.blur();
                    }
                });

                const btnPlus = document.createElement('button');
                btnPlus.type = 'button';
                btnPlus.className = 'btn btn-sm btn-outline-secondary qty-btn';
                btnPlus.textContent = '+';
                btnPlus.addEventListener('click', () => updateQuantity(item.bookId, 1));

                qtyGroup.appendChild(btnMinus);
                qtyGroup.appendChild(qtyInput);
                qtyGroup.appendChild(btnPlus);
                tdQty.appendChild(qtyGroup);
                tr.appendChild(tdQty);

                // 5. Tồn kho
                const tdStock = document.createElement('td');
                tdStock.className = 'text-center';
                const stockBadge = document.createElement('span');
                if (item.availableStock <= 3) {
                    stockBadge.className = 'badge badge-stock-low small';
                } else {
                    stockBadge.className = 'badge badge-stock-ample small';
                }
                stockBadge.textContent = item.availableStock.toString();
                tdStock.appendChild(stockBadge);
                tr.appendChild(tdStock);

                // 6. Thành tiền
                const tdLineTotal = document.createElement('td');
                tdLineTotal.className = 'text-end fw-bold text-primary cart-item-linetotal-col';
                tdLineTotal.textContent = formatMoneyVnd(lineTotal);
                tr.appendChild(tdLineTotal);

                // 7. Xóa
                const tdAction = document.createElement('td');
                tdAction.className = 'text-center';
                const btnRemove = document.createElement('button');
                btnRemove.type = 'button';
                btnRemove.className = 'btn btn-sm btn-link text-danger p-0';
                btnRemove.title = 'Xóa dòng';
                btnRemove.innerHTML = '<i class="fas fa-times-circle fs-6"></i>';
                btnRemove.addEventListener('click', () => removeItem(item.bookId));
                tdAction.appendChild(btnRemove);
                tr.appendChild(tdAction);

                tbody.appendChild(tr);
            });

            const subTotal = calculateSubTotal();
            if (badgeCount) badgeCount.textContent = totalQty.toString();
            if (subTotalDisplay) subTotalDisplay.textContent = formatMoneyVnd(subTotal);
            if (checkoutBtn) {
                const hasOverstockedLine = cartItems.some(item => item.quantity > item.availableStock);
                checkoutBtn.disabled = hasOverstockedLine || restoringDraft || draftRestoreBlocked;
                checkoutBtn.title = hasOverstockedLine
                    ? 'Vui lòng giảm các dòng vượt tồn kho trước khi tạo đơn.'
                    : restoringDraft ? 'Đang khôi phục thông tin đơn tạm.' : '';
            }

        }

        async function performBookSearch() {
            const keyword = document.getElementById('posSearchKeyword').value.trim();
            const categoryId = document.getElementById('posSearchCategory').value;
            const areaId = document.getElementById('posSearchArea')?.value;
            const priceMinResult = window.BookKioskMoneyInput?.getValue(document.getElementById('posPriceMin'));
            const priceMaxResult = window.BookKioskMoneyInput?.getValue(document.getElementById('posPriceMax'));
            if (priceMinResult && !priceMinResult.valid) {
                document.getElementById('posPriceMin')?.reportValidity();
                return;
            }
            if (priceMaxResult && !priceMaxResult.valid) {
                document.getElementById('posPriceMax')?.reportValidity();
                return;
            }
            const priceMin = priceMinResult?.value;
            const priceMax = priceMaxResult?.value;
            const priceComparison = priceMin != null && priceMax != null
                ? window.BookKioskValidation?.compareCanonicalIntegers(priceMin, priceMax)
                : null;
            const priceMaxInput = document.getElementById('posPriceMax');
            window.BookKioskValidation?.setOwnedValidity(
                priceMaxInput,
                'pos-search-range',
                priceComparison > 0 ? 'Giá bán đến phải lớn hơn hoặc bằng giá bán từ.' : ''
            );
            if (priceComparison > 0) {
                priceMaxInput?.reportValidity();
                priceMaxInput?.focus();
                return;
            }

            if (!keyword && !categoryId && !areaId && priceMin == null && priceMax == null) {
                if (typeof showToast === 'function') {
                    showToast('Vui lòng nhập từ khóa hoặc chọn ít nhất một bộ lọc để tìm sách.', 'info');
                }
                return;
            }

            document.getElementById('posSearchResultsContainer').classList.remove('d-none');
            document.getElementById('posSearchResultsList').replaceChildren();
            document.getElementById('searchResultCount').textContent = '…';
            await searchPagination.reset({
                keyword,
                categoryId,
                areaId,
                sellingPriceMin: priceMin ?? '',
                sellingPriceMax: priceMax ?? '',
                availableOnly: document.getElementById('posAvailableOnly')?.checked !== false
            });
        }

        function renderSearchResults(books, totalCount) {
            const container = document.getElementById('posSearchResultsContainer');
            const list = document.getElementById('posSearchResultsList');
            const countSpan = document.getElementById('searchResultCount');

            if (!container || !list) return;

            list.innerHTML = '';
            if (countSpan) countSpan.textContent = totalCount.toString();

            if (books.length === 0) {
                list.innerHTML = '<div class="col-12 text-center py-3 text-muted small">Không tìm thấy sách nào phù hợp.</div>';
            } else {
                books.forEach(book => {
                    const col = document.createElement('div');
                    col.className = 'col-md-6 col-lg-4';

                    const card = document.createElement('div');
                    card.className = 'card h-100 border shadow-sm p-2';

                    const titleDiv = document.createElement('div');
                    titleDiv.className = 'fw-bold text-dark small text-truncate mb-1';
                    titleDiv.textContent = book.title;
                    titleDiv.title = book.title;

                    const priceAndStock = document.createElement('div');
                    priceAndStock.className = 'd-flex justify-content-between align-items-center mb-2';

                    const priceSpan = document.createElement('span');
                    priceSpan.className = 'fw-bold text-primary small';
                    priceSpan.textContent = formatMoneyVnd(book.sellingPrice);

                    const stockSpan = document.createElement('span');
                    stockSpan.className = book.availableStock > 0 ? 'badge bg-light text-dark border small' : 'badge bg-danger small';
                    stockSpan.textContent = book.availableStock > 0 ? `Còn ${book.availableStock}` : 'Hết hàng';

                    priceAndStock.appendChild(priceSpan);
                    priceAndStock.appendChild(stockSpan);

                    const btnAdd = document.createElement('button');
                    btnAdd.type = 'button';
                    btnAdd.className = 'btn btn-xs btn-outline-primary w-100 fw-semibold';
                    btnAdd.textContent = '+ Thêm vào đơn';
                    if (!book.isActive || book.availableStock <= 0) {
                        btnAdd.disabled = true;
                        btnAdd.className = 'btn btn-xs btn-secondary w-100';
                        btnAdd.textContent = 'Hết hàng';
                    } else {
                        btnAdd.addEventListener('click', () => {
                            addItemFromApi(book);
                        });
                    }

                    card.appendChild(titleDiv);
                    card.appendChild(priceAndStock);
                    card.appendChild(btnAdd);
                    col.appendChild(card);
                    list.appendChild(col);
                });
            }

            container.classList.remove('d-none');
        }

        function hideSearchResults() {
            searchPagination?.cancel();
            const container = document.getElementById('posSearchResultsContainer');
            if (container) container.classList.add('d-none');
        }

        function getItems() {
            return cartItems.map(i => ({ bookId: i.bookId, quantity: i.quantity }));
        }

        function hasValidCheckoutState() {
            return cartItems.length > 0 && cartItems.every(item =>
                Number.isSafeInteger(item.quantity) &&
                item.quantity >= 1 &&
                Number.isSafeInteger(item.availableStock) &&
                item.availableStock >= 0 &&
                item.quantity <= item.availableStock);
        }

        function commitPendingQuantityEdits() {
            const pendingInputs = Array.from(document.querySelectorAll('#posCartTableBody .cart-item-row .qty-input'));
            for (const input of pendingInputs) {
                const row = input.closest('.cart-item-row');
                const bookId = Number(row?.dataset.bookId);
                if (!Number.isInteger(bookId) || !setQuantity(bookId, input.value)) {
                    return false;
                }
            }

            // A refreshed stock can require several recovery decreases (for
            // example 5 -> 4 -> 3). Keep that workflow, but never let a
            // partially recovered cart cross the checkout boundary.
            if (cartItems.length > 0 && !hasValidCheckoutState()) {
                if (typeof showToast === 'function') {
                    showToast('Giỏ hàng còn sách vượt tồn kho. Vui lòng giảm số lượng trước khi tạo đơn.', 'warning');
                }
                return false;
            }

            return true;
        }

        return {
            init: init,
            addByBarcode: addByBarcode,
            addItemFromApi: addItemFromApi,
            clearCart: clearCart,
            calculateSubTotal: calculateSubTotal,
            commitPendingQuantityEdits: commitPendingQuantityEdits,
            getItems: getItems,
            restoreDraft: restoreDraft,
            clearSavedDraft: clearSavedDraft,
            saveDraft: saveDraft
        };
    })();

    // ====================================================================
    // 3. MEMBER MODULE: Tra cứu SĐT, Dùng điểm & Đăng ký nhanh
    // ====================================================================
    PosApp.MemberModule = (function () {
        let currentMember = null;

        function init() {
            const btnLookup = document.getElementById('btnLookupMember');
            const phoneInput = document.getElementById('posMemberPhoneInput');
            const btnRemove = document.getElementById('btnRemoveSelectedMember');
            const pointsInput = document.getElementById('posPointsToUseInput');
            const btnUseMax = document.getElementById('btnUseMaxPoints');

            if (btnLookup && phoneInput) {
                btnLookup.addEventListener('click', lookupMember);
                phoneInput.addEventListener('input', function () {
                    this.value = window.BookKioskValidation?.normalizeMemberPhone(this.value) ?? this.value.replace(/\s+/g, '');
                    PosApp.CartModule.saveDraft();
                });
                phoneInput.addEventListener('keydown', function (e) {
                    if (e.key === 'Enter') {
                        e.preventDefault();
                        lookupMember();
                    }
                });
            }

            if (btnRemove) {
                btnRemove.addEventListener('click', removeSelectedMember);
            }

            if (pointsInput) {
                pointsInput.addEventListener('input', handlePointsInputChange);
            }

            if (btnUseMax) {
                btnUseMax.addEventListener('click', async function () {
                    if (!currentMember) return;
                    pointsInput.value = '0';
                    const quote = await PosApp.PromoModule.ensureCurrentQuote();
                    pointsInput.value = String(quote?.maxPointsAllowed ?? 0);
                    handlePointsInputChange();
                });
            }

            const btnOpenModal = document.getElementById('btnOpenQuickMemberModal');
            const btnSubmitQuick = document.getElementById('btnSubmitQuickMember');

            if (btnOpenModal) {
                btnOpenModal.addEventListener('click', function () {
                    const modalEl = document.getElementById('quickMemberModal');
                    if (modalEl) {
                        const alertBox = document.getElementById('quickMemberErrorAlert');
                        if (alertBox) alertBox.classList.add('d-none');
                        document.getElementById('quickMemberPhone').value = window.BookKioskValidation?.normalizeMemberPhone(phoneInput.value) ?? phoneInput.value.replace(/\s+/g, '');
                        document.getElementById('quickMemberName').value = '';
                        const modal = new bootstrap.Modal(modalEl);
                        modal.show();
                    }
                });
            }

            if (btnSubmitQuick) {
                btnSubmitQuick.addEventListener('click', submitQuickRegister);
            }
        }

        async function lookupMember() {
            const phoneInput = document.getElementById('posMemberPhoneInput');
            const phone = window.BookKioskValidation?.normalizeMemberPhone(phoneInput?.value) ?? (phoneInput?.value ?? '').replace(/\s+/g, '');

            if (!(window.BookKioskValidation?.isMemberPhone(phone) ?? /^(03|05|07|08|09)\d{8}$/.test(phone))) {
                if (typeof showToast === 'function') {
                    showToast('Vui lòng nhập số điện thoại di động hợp lệ (10 số, bắt đầu bằng 03, 05, 07, 08, 09).', 'warning');
                }
                return false;
            }

            if (typeof showLoading === 'function') showLoading('Đang tra cứu thành viên...');

            try {
                const response = await fetch(`/Pos/LookupMember?phone=${encodeURIComponent(phone)}`, {
                    headers: { 'Accept': 'application/json' }
                });
                const result = await response.json();

                if (response.ok && result.success && Number.isSafeInteger(result.data?.memberId) &&
                    result.data.memberId > 0 && result.data.phoneNumber === phone) {
                    setSelectedMember(result.data);
                    if (typeof showToast === 'function') {
                        showToast(`Đã tìm thấy thành viên: ${result.data.fullName}`, 'success');
                    }
                    return true;
                } else {
                    if (typeof showToast === 'function') {
                        showToast(result.message || 'Không tìm thấy thành viên với số điện thoại này.', 'info');
                    }
                    return false;
                }
            } catch (err) {
                console.error('Lỗi tra cứu thành viên:', err);
                if (typeof showToast === 'function') {
                    showToast('Lỗi kết nối khi tra cứu thành viên.', 'danger');
                }
                return false;
            } finally {
                if (typeof hideLoading === 'function') hideLoading();
                PosApp.ScanModule.refocusScanner();
            }
        }

        function setSelectedMember(member) {
            currentMember = member;

            const formGroup = document.getElementById('memberLookupFormGroup');
            const selectedBox = document.getElementById('selectedMemberBox');
            const nameSpan = document.getElementById('selectedMemberName');
            const phoneSpan = document.getElementById('selectedMemberPhone');
            const pointsSpan = document.getElementById('selectedMemberPoints');
            const pointsInput = document.getElementById('posPointsToUseInput');
            const btnUseMax = document.getElementById('btnUseMaxPoints');

            if (nameSpan) nameSpan.textContent = member.fullName;
            if (phoneSpan) phoneSpan.textContent = member.phoneNumber;
            if (pointsSpan) pointsSpan.textContent = (member.points || 0).toLocaleString('vi-VN');

            if (formGroup) formGroup.classList.add('d-none');
            if (selectedBox) selectedBox.classList.remove('d-none');

            if (pointsInput) {
                pointsInput.disabled = false;
                pointsInput.max = Math.min(100, member.points || 0).toString();
                pointsInput.value = '0';
            }
            if (btnUseMax) btnUseMax.disabled = false;

            handlePointsInputChange();
        }

        function removeSelectedMember() {
            currentMember = null;

            const formGroup = document.getElementById('memberLookupFormGroup');
            const selectedBox = document.getElementById('selectedMemberBox');
            const pointsInput = document.getElementById('posPointsToUseInput');
            const btnUseMax = document.getElementById('btnUseMaxPoints');

            if (formGroup) formGroup.classList.remove('d-none');
            if (selectedBox) selectedBox.classList.add('d-none');

            if (pointsInput) {
                pointsInput.value = '0';
                pointsInput.disabled = true;
            }
            if (btnUseMax) btnUseMax.disabled = true;

            handlePointsInputChange();
            PosApp.ScanModule.refocusScanner();
        }

        function handlePointsInputChange() {
            const pointsInput = document.getElementById('posPointsToUseInput');
            const previewSpan = document.getElementById('pointsDeductionPreview');
            if (!pointsInput || !previewSpan) return;

            let pts = parseInt(pointsInput.value, 10);
            if (isNaN(pts) || pts < 0) pts = 0;

            previewSpan.textContent = `${pts} điểm = ${formatMoneyVnd(pts * 1000)}`;
            PosApp.PromoModule?.clearPreview?.();
            PosApp.CartModule.saveDraft();
        }

        async function submitQuickRegister() {
            const phoneInput = document.getElementById('quickMemberPhone');
            const phone = window.BookKioskValidation?.normalizeMemberPhone(phoneInput.value) ?? phoneInput.value.replace(/\s+/g, '');
            phoneInput.value = phone;
            const name = document.getElementById('quickMemberName').value.trim();
            const alertBox = document.getElementById('quickMemberErrorAlert');

            if (!(window.BookKioskValidation?.isMemberPhone(phone) ?? /^(03|05|07|08|09)\d{8}$/.test(phone))) {
                if (alertBox) {
                    alertBox.textContent = 'Số điện thoại không đúng định dạng di động 10 số!';
                    alertBox.classList.remove('d-none');
                }
                return;
            }

            if (!name) {
                if (alertBox) {
                    alertBox.textContent = 'Họ và tên thành viên không được để trống!';
                    alertBox.classList.remove('d-none');
                }
                return;
            }

            if (typeof showLoading === 'function') showLoading('Đang đăng ký thành viên...');

            try {
                const response = await fetch('/Pos/QuickRegisterMember', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': getAntiForgeryToken()
                    },
                    body: JSON.stringify({ phoneNumber: phone, fullName: name })
                });

                const result = await response.json();

                if (result.success && result.data) {
                    const modalEl = document.getElementById('quickMemberModal');
                    const modal = bootstrap.Modal.getInstance(modalEl);
                    if (modal) modal.hide();

                    setSelectedMember(result.data);
                    if (typeof showToast === 'function') {
                        showToast(`Đăng ký thành công thành viên: ${result.data.fullName}`, 'success');
                    }
                } else {
                    if (alertBox) {
                        alertBox.textContent = result.message || 'Đăng ký thành viên thất bại.';
                        alertBox.classList.remove('d-none');
                    }
                }
            } catch (err) {
                console.error('Lỗi đăng ký nhanh thành viên:', err);
                if (alertBox) {
                    alertBox.textContent = 'Lỗi kết nối khi đăng ký thành viên.';
                    alertBox.classList.remove('d-none');
                }
            } finally {
                if (typeof hideLoading === 'function') hideLoading();
                PosApp.ScanModule.refocusScanner();
            }
        }

        function getMemberId() {
            return currentMember ? currentMember.memberId : null;
        }

        async function resolveForCheckout() {
            if (currentMember) return true;
            const phone = document.getElementById('posMemberPhoneInput')?.value.trim() || '';
            // A typed phone number is an intent to attach a member, even when the
            // account has zero points. Never silently turn that sale into a guest order.
            return !phone || await lookupMember();
        }

        function getPointsToUse() {
            const pointsInput = document.getElementById('posPointsToUseInput');
            if (!pointsInput || pointsInput.disabled) return 0;
            return parseInt(pointsInput.value, 10) || 0;
        }

        function getDraftState() {
            return {
                phone: currentMember?.phoneNumber || document.getElementById('posMemberPhoneInput')?.value || '',
                memberId: currentMember?.memberId ?? null,
                pointsToUse: getPointsToUse()
            };
        }

        async function restoreDraft(context) {
            const phoneInput = document.getElementById('posMemberPhoneInput');
            const phone = typeof context.memberPhone === 'string' ? context.memberPhone.slice(0, 10) : '';
            if (phoneInput) phoneInput.value = phone;
            if (context.memberId == null) return true;
            if (!Number.isSafeInteger(context.memberId) || context.memberId <= 0 ||
                !(window.BookKioskValidation?.isMemberPhone(phone) ?? /^(03|05|07|08|09)\d{8}$/.test(phone))) return false;

            try {
                const response = await fetch(`/Pos/LookupMember?phone=${encodeURIComponent(phone)}`,
                    { headers: { Accept: 'application/json' } });
                if (!response.ok || response.redirected) throw new Error('member lookup failed');
                const result = await response.json();
                if (!result.success || result.data?.memberId !== context.memberId) throw new Error('member changed');
                setSelectedMember(result.data);
                const pointsInput = document.getElementById('posPointsToUseInput');
                if (pointsInput) {
                    const savedPoints = Number.isSafeInteger(context.pointsToUse) ? context.pointsToUse : 0;
                    pointsInput.value = Math.max(0, Math.min(savedPoints, 100, result.data.points || 0));
                    handlePointsInputChange();
                }
                return true;
            } catch (_) {
                if (typeof showToast === 'function')
                    showToast('Không xác minh được thành viên trong đơn tạm. Vui lòng tra cứu lại trước khi thanh toán.', 'warning');
                return false;
            }
        }

        function reset() {
            removeSelectedMember();
            const phoneInput = document.getElementById('posMemberPhoneInput');
            if (phoneInput) phoneInput.value = '';
            PosApp.CartModule.saveDraft();
        }

        return {
            init: init,
            getMemberId: getMemberId,
            resolveForCheckout: resolveForCheckout,
            getPointsToUse: getPointsToUse,
            getDraftState: getDraftState,
            restoreDraft: restoreDraft,
            reset: reset
        };
    })();

    // ====================================================================
    // 4. PROMO MODULE: Chọn Khuyến mãi Hóa đơn & Gợi ý KM tốt nhất
    // ====================================================================
    PosApp.PromoModule = (function () {
        let acceptedQuote = null;
        let requestVersion = 0;
        function init() {
            const voucher = document.getElementById('posVoucherCode');
            voucher?.addEventListener('input', () => {
                voucher.value = voucher.value.toUpperCase();
                clearPreview();
                PosApp.CartModule.saveDraft();
            });
            document.getElementById('btnClearVoucher')?.addEventListener('click', () => {
                voucher.value = ''; clearPreview(); PosApp.CartModule.saveDraft(); PosApp.ScanModule.refocusScanner();
            });
            document.getElementById('btnApplyPromotionPreview')?.addEventListener('click', () => preview());
        }

        function clearPreview() {
            requestVersion++;
            acceptedQuote = null;
            const state = document.getElementById('promotionPreviewState');
            if (state) { state.textContent = 'Báo giá do Backend xác nhận; Checkout sẽ kiểm tra lại.'; state.className = 'form-text'; }
            ['posProductDiscount', 'posOrderDiscount', 'posVoucherDiscount', 'posPointsDiscount', 'posPreviewTotal']
                .forEach(id => {
                    const element = document.getElementById(id);
                    if (element) element.textContent = '—';
                });
        }

        async function preview() {
            const version = ++requestVersion;
            const state = document.getElementById('promotionPreviewState');
            const items = PosApp.CartModule.getItems();
            if (!items.length) { if (state) state.textContent = 'Giỏ hàng đang trống.'; return; }
            const payload = {
                memberId: PosApp.MemberModule.getMemberId(), voucherCode: getVoucherCode(),
                pointsToUse: PosApp.MemberModule.getPointsToUse(), items: items
            };
            try {
                const response = await fetch('/Pos/CheckoutPreview', { method: 'POST', headers: {
                    'Content-Type': 'application/json', 'RequestVerificationToken': getAntiForgeryToken()
                }, body: JSON.stringify(payload) });
                const result = await response.json();
                if (!result.success || !result.data) throw new Error(result.message || 'Không thể áp dụng ưu đãi.');
                const data = result.data;
                if (version !== requestVersion) return null;
                acceptedQuote = data.checkoutEligible ? data : null;
                const next = data.remainingAmountToNextTier > 0
                    ? `; mua thêm ${Number(data.remainingAmountToNextTier).toLocaleString('vi-VN')} đ để đạt mức tiếp theo`
                    : '';
                if (state) {
                    state.textContent = data.voucherValidation?.requested && !data.voucherValidation?.isValid
                        ? data.voucherValidation.message
                        : `Tự động giảm ${Number(data.automaticDiscountAmount).toLocaleString('vi-VN')} đ (${(Number(data.automaticDiscountRate) * 100).toLocaleString('vi-VN', { maximumFractionDigits: 2 })}%); tổng giảm KM ${Number(data.discountAmount).toLocaleString('vi-VN')} đ; thực trả ${Number(data.totalAmount).toLocaleString('vi-VN')} đ${next}`;
                    state.className = data.checkoutEligible ? 'form-text text-success' : 'form-text text-danger';
                }
                setMoney('posProductDiscount', data.productDiscountAmount);
                setMoney('posOrderDiscount', data.orderDiscountAmount);
                setMoney('posVoucherDiscount', data.voucherDiscountAmount);
                setMoney('posPointsDiscount', data.pointsUsedAmount);
                setMoney('posPreviewTotal', data.totalAmount);
                const points = document.getElementById('posPointsToUseInput');
                if (points) points.max = String(data.maxPointsAllowed ?? 0);
                return data;
            } catch (error) {
                if (version === requestVersion) acceptedQuote = null;
                if (state) { state.textContent = error.message || 'Không thể kiểm tra ưu đãi.'; state.className = 'form-text text-danger'; }
                return null;
            }
        }

        async function ensureCurrentQuote() {
            const previouslyAcceptedToken = acceptedQuote?.quoteToken || null;
            const quote = await preview();
            return {
                quote: quote,
                requiresConfirmation: !!quote && previouslyAcceptedToken !== quote.quoteToken
            };
        }

        function setMoney(id, value) {
            const element = document.getElementById(id);
            if (element) element.textContent = `${Number(value || 0).toLocaleString('vi-VN')} ₫`;
        }

        function getVoucherCode() {
            const value = document.getElementById('posVoucherCode')?.value.trim().toUpperCase();
            return value || null;
        }

        function restoreDraft(context) {
            const voucher = document.getElementById('posVoucherCode');
            if (voucher && typeof context.voucherCode === 'string')
                voucher.value = context.voucherCode.slice(0, 32).toUpperCase();
            clearPreview();
        }

        function reset() {
            const voucher = document.getElementById('posVoucherCode');
            if (voucher) voucher.value = '';
            clearPreview();
            PosApp.CartModule.saveDraft();
        }

        return {
            init: init,
            getVoucherCode: getVoucherCode,
            ensureCurrentQuote: ensureCurrentQuote,
            getAcceptedQuoteToken: () => acceptedQuote?.quoteToken || null,
            clearPreview: clearPreview,
            restoreDraft: restoreDraft,
            reset: reset
        };
    })();

    // ====================================================================
    // 5. TIMER MODULE: Đếm ngược thời gian thanh toán (JS dùng performance.now())
    // ====================================================================
    PosApp.TimerModule = (function () {
        let timerTimeoutId = null;
        let initialRemainingSeconds = 240;
        let startPerformanceTime = 0;
        let isRunning = false;

        function start(remainingSeconds, expiresAtUtc, serverTimeUtc) {
            stop();

            // Nếu server đã tính remainingSeconds thì ưu tiên dùng trực tiếp
            if (typeof remainingSeconds === 'number' && remainingSeconds >= 0) {
                initialRemainingSeconds = remainingSeconds;
            } else if (expiresAtUtc) {
                const targetMs = new Date(expiresAtUtc).getTime();
                const serverOffset = serverTimeUtc ? (new Date(serverTimeUtc).getTime() - Date.now()) : 0;
                const diffMs = targetMs - (Date.now() + serverOffset);
                initialRemainingSeconds = Math.max(0, Math.floor(diffMs / 1000));
            } else {
                initialRemainingSeconds = 240; // 4 phút mặc định
            }

            startPerformanceTime = performance.now();
            isRunning = true;
            renderTimer(initialRemainingSeconds);

            function scheduleNextTick() {
                if (!isRunning) return;

                const elapsedSeconds = (performance.now() - startPerformanceTime) / 1000;
                const currentRemaining = Math.max(0, Math.ceil(initialRemainingSeconds - elapsedSeconds));

                renderTimer(currentRemaining);

                if (currentRemaining <= 0) {
                    stop();
                    handleTimeoutExpiry();
                } else {
                    timerTimeoutId = setTimeout(scheduleNextTick, 250);
                }
            }

            timerTimeoutId = setTimeout(scheduleNextTick, 250);
        }

        function stop() {
            isRunning = false;
            if (timerTimeoutId) {
                clearTimeout(timerTimeoutId);
                timerTimeoutId = null;
            }
        }

        function renderTimer(seconds) {
            const timerSpan = document.getElementById('pendingCountdownTimer');
            const timerBadge = document.getElementById('pendingTimerBadge');
            if (!timerSpan) return;

            const mins = Math.floor(seconds / 60);
            const secs = seconds % 60;
            const formatted = `${mins.toString().padStart(2, '0')}:${secs.toString().padStart(2, '0')}`;
            timerSpan.textContent = formatted;

            if (timerBadge) {
                if (seconds <= 60) {
                    timerBadge.className = 'badge bg-danger text-white font-monospace fs-6';
                } else {
                    timerBadge.className = 'badge bg-warning text-dark font-monospace fs-6';
                }
            }
        }

        async function handleTimeoutExpiry() {
            console.warn('[POS Timer] Đơn hàng đã về 00:00. Kích hoạt quy trình kiểm tra hết hạn...');
            PosApp.CheckoutModule.handleOrderTimeoutExpired();
        }

        return {
            start: start,
            stop: stop
        };
    })();

    // ====================================================================
    // 6. POLL MODULE: Polling trạng thái đơn hàng (3s/lần cho nhánh QR)
    // ====================================================================
    PosApp.PollModule = (function () {
        let pollInterval = null;
        let pollingOrderId = null;

        function startPolling(orderId) {
            stopPolling();
            pollingOrderId = orderId;

            pollInterval = setInterval(async function () {
                if (!pollingOrderId) return;

                try {
                    const response = await fetch(`/Pos/PollStatus?orderId=${pollingOrderId}`, {
                        headers: { 'Accept': 'application/json' }
                    });
                    const result = await response.json();

                    if (result.success && result.data) {
                        const statusData = result.data;
                        const statusStr = orderStatus(statusData);

                        if (statusStr === 'paid') {
                            console.log('[POS Poll] Đơn hàng đã thanh toán thành công (Webhook Paid)!');
                            const paidOrderId = pollingOrderId;
                            stopPolling();
                            PosApp.CheckoutModule.onOrderPaidByWebhook(paidOrderId);
                        } else if (statusStr === 'cancelled') {
                            console.log('[POS Poll] Đơn hàng đã bị hủy.');
                            stopPolling();
                            PosApp.CheckoutModule.onOrderCancelledRemotely();
                        }
                    }
                } catch (err) {
                    console.error('[POS Poll] Lỗi khi polling trạng thái đơn:', err);
                }
            }, 3000);
        }

        function stopPolling() {
            if (pollInterval) {
                clearInterval(pollInterval);
                pollInterval = null;
            }
            pollingOrderId = null;
        }

        return {
            startPolling: startPolling,
            stopPolling: stopPolling
        };
    })();

    // ====================================================================
    // 7. CHECKOUT MODULE: Vòng đời đơn hàng, Thanh toán & Hóa đơn K80
    // ====================================================================
    PosApp.CheckoutModule = (function () {
        let currentOrder = null;
        let isSubmitting = false;

        function init() {
            // Nút Tạo đơn hàng (F9)
            const btnCheckout = document.getElementById('btnCheckoutOrder');
            if (btnCheckout) {
                btnCheckout.addEventListener('click', createCounterOrder);
            }

            document.querySelectorAll('input[name="draftPaymentMethod"]').forEach(radio =>
                radio.addEventListener('change', PosApp.CartModule.saveDraft));
            document.getElementById('btnSimulateQrPayment')?.addEventListener('click', simulateQrPayment);

            // Tiền khách đưa (P2 Cash Change Calculator)
            const cashInput = document.getElementById('cashGivenInput');
            if (cashInput) {
                cashInput.addEventListener('input', calculateCashChange);
            }

            // Các nút gợi ý tiền nhanh
            const quickCashBtns = document.querySelectorAll('.btn-quick-cash');
            quickCashBtns.forEach(btn => {
                btn.addEventListener('click', function () {
                    if (!currentOrder) return;
                    const type = btn.getAttribute('data-type');
                    const amount = btn.getAttribute('data-amount');

                    if (type === 'exact') {
                        window.BookKioskMoneyInput?.setValue(cashInput, Math.round(currentOrder.totalAmount));
                    } else if (amount) {
                        window.BookKioskMoneyInput?.setValue(cashInput, amount);
                    }
                    calculateCashChange();
                });
            });

            // Nút Xác nhận thanh toán tiền mặt
            const btnConfirmCash = document.getElementById('btnConfirmCashPayment');
            if (btnConfirmCash) {
                btnConfirmCash.addEventListener('click', confirmCashPayment);
            }

            // Nút Mở modal Hủy đơn
            const btnOpenCancel = document.getElementById('btnOpenCancelModal');
            const btnConfirmCancel = document.getElementById('btnConfirmCancelOrder');
            if (btnOpenCancel) {
                btnOpenCancel.addEventListener('click', function () {
                    const modalEl = document.getElementById('cancelOrderModal');
                    if (modalEl) {
                        const modal = new bootstrap.Modal(modalEl);
                        modal.show();
                    }
                });
            }
            if (btnConfirmCancel) {
                btnConfirmCancel.addEventListener('click', executeCancelOrder);
            }

            // Nút In hóa đơn K80 (CMS-POS-PRINT-01: Chặn in khi chưa có hóa đơn chính thức)
            const btnPrint = document.getElementById('btnPrintReceipt');
            if (btnPrint) {
                btnPrint.addEventListener('click', function () {
                    const receiptArea = document.getElementById('receiptPrintArea');
                    const isOfficial = receiptArea && receiptArea.getAttribute('data-receipt-official') === 'true';
                    if (!isOfficial) {
                        if (typeof showToast === 'function') {
                            showToast('Chưa có hóa đơn chính thức - không dùng làm chứng từ.', 'warning');
                        }
                        return;
                    }
                    window.print();
                });
            }

            // Nút Tạo đơn mới sau khi in bill: Reset DOM và marker official
            const btnNewOrder = document.getElementById('btnReceiptNewOrder');
            if (btnNewOrder) {
                btnNewOrder.addEventListener('click', function () {
                    clearReceiptDom();
                    resetToDraft();
                });
            }

            // Reset marker và DOM khi đóng modal hóa đơn
            const receiptModalEl = document.getElementById('receiptModal');
            if (receiptModalEl) {
                receiptModalEl.addEventListener('hidden.bs.modal', function () {
                    clearReceiptDom();
                    // Đơn đã Paid nhưng người dùng đóng hóa đơn bằng nút X:
                    // thoát trạng thái Pending cũ và mở phiên bán hàng mới.
                    // Nút "Đơn mới" đã reset trước khi modal đóng nên currentOrder
                    // khi đó là null và không bị reset/đăng ký lại lần hai.
                    if (currentOrder) {
                        resetToDraft();
                    }
                });
            }

            // CMS-POS-PRINT-01: Chặn mọi window.print() và dọn sạch DOM trước khi in nếu chưa chính thức
            window.addEventListener('beforeprint', function () {
                const receiptArea = document.getElementById('receiptPrintArea');
                const isOfficial = receiptArea && receiptArea.getAttribute('data-receipt-official') === 'true';
                if (!isOfficial) {
                    clearReceiptDom();
                }
            });

            const nativePrint = window.print.bind(window);
            window.print = function () {
                const receiptArea = document.getElementById('receiptPrintArea');
                const isOfficial = receiptArea && receiptArea.getAttribute('data-receipt-official') === 'true';
                if (!isOfficial) {
                    console.warn('In bị chặn: Chưa có hóa đơn chính thức từ máy chủ.');
                    if (typeof showToast === 'function') {
                        showToast('Chưa có hóa đơn chính thức - không dùng làm chứng từ.', 'warning');
                    }
                    return;
                }
                nativePrint();
            };

            // Nút Thử tải lại hóa đơn chính thức (CMS-POS-02)
            const btnRetryReceipt = document.getElementById('btnRetryFetchReceipt');
            if (btnRetryReceipt) {
                btnRetryReceipt.addEventListener('click', function () {
                    if (currentOrder) {
                        fetchOfficialReceipt(currentOrder.orderId);
                    }
                });
            }

            // Nút Thử lại & Bỏ qua cảnh báo EndpointUnavailable
            const btnRetry = document.getElementById('btnRetryEndpoint');
            const btnDismiss = document.getElementById('btnDismissEndpointWarning');
            if (btnRetry) {
                btnRetry.addEventListener('click', function () {
                    hideEndpointWarning();
                    createCounterOrder();
                });
            }
            if (btnDismiss) {
                btnDismiss.addEventListener('click', hideEndpointWarning);
            }

            // Nút Thử lại & Hủy đơn khi gặp lỗi QR
            const btnRetryQr = document.getElementById('btnRetryQrCheck');
            const btnCancelQr = document.getElementById('btnCancelFromQrError');
            if (btnRetryQr) {
                btnRetryQr.addEventListener('click', function () {
                    switchPaymentBranch('QR');
                });
            }
            if (btnCancelQr) {
                btnCancelQr.addEventListener('click', function () {
                    const btnOpenCancel = document.getElementById('btnOpenCancelModal');
                    if (btnOpenCancel) btnOpenCancel.click();
                });
            }
        }

        async function createCounterOrder() {
            if (isSubmitting) return;
            isSubmitting = true;
            const checkoutBtn = document.getElementById('btnCheckoutOrder');
            const checkoutText = document.getElementById('btnCheckoutText');
            if (checkoutBtn) checkoutBtn.disabled = true;
            if (checkoutText) checkoutText.textContent = 'ĐANG TẠO ĐƠN...';
            try {
                if (!PosApp.CartModule.commitPendingQuantityEdits()) {
                    if (typeof showToast === 'function') {
                        showToast('Vui lòng sửa số lượng chưa hợp lệ trước khi tạo đơn.', 'warning');
                    }
                    return;
                }

                if (PosApp.CartModule.getItems().length === 0) {
                    if (typeof showToast === 'function') {
                        showToast('Giỏ hàng đang trống. Vui lòng thêm sách trước khi tạo đơn.', 'warning');
                    }
                    return;
                }

                if (!await PosApp.MemberModule.resolveForCheckout()) return;

                let assignmentId = null;
                if (document.getElementById('posActiveShift')) {
                    assignmentId = await PosApp.AssignmentModule.validate();
                    if (assignmentId === null) return;
                }

                if (typeof showLoading === 'function') showLoading('Đang kiểm tra báo giá hiện tại...');
                const quoteCheck = await PosApp.PromoModule.ensureCurrentQuote();
                const confirmedQuote = quoteCheck?.quote;
                if (!confirmedQuote || !confirmedQuote.checkoutEligible) {
                    if (typeof showToast === 'function') {
                        showToast('Báo giá chưa hợp lệ. Vui lòng kiểm tra voucher và điểm sử dụng.', 'warning');
                    }
                    return;
                }
                if (quoteCheck.requiresConfirmation) {
                    if (typeof showToast === 'function') {
                        showToast('Báo giá đã được cập nhật. Vui lòng kiểm tra tổng tiền và bấm Tạo đơn hàng lần nữa để xác nhận.', 'warning');
                    }
                    return;
                }

                const items = PosApp.CartModule.getItems();
                const paymentMethod = document.querySelector('input[name="draftPaymentMethod"]:checked')?.value === 'QR'
                    ? 'QR' : 'Cash';
                const payload = {
                    memberId: PosApp.MemberModule.getMemberId(),
                    voucherCode: PosApp.PromoModule.getVoucherCode(),
                    acceptedQuoteToken: confirmedQuote.quoteToken,
                    pointsToUse: PosApp.MemberModule.getPointsToUse(),
                    paymentMethod: paymentMethod,
                    items: items
                };
                if (assignmentId > 0) payload.assignmentId = assignmentId;

                if (typeof showLoading === 'function') showLoading('Đang kết nối Backend giữ kho sách...');
                const response = await fetch('/Pos/Checkout', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': getAntiForgeryToken()
                    },
                    body: JSON.stringify(payload)
                });

                // Kiểm tra nếu HTTP pipeline trả lỗi mạng/500/unauthorized cấp middleware
                if (!response.ok) {
                    let errMsg = 'Lỗi máy chủ (' + response.status + '). Vui lòng thử lại.';
                    if (response.status === 401 || response.status === 403) {
                        errMsg = 'Phiên làm việc đã hết hạn hoặc không có quyền thực hiện. Vui lòng đăng nhập lại.';
                    }
                    if (typeof showToast === 'function') {
                        showToast(errMsg, 'danger');
                    }
                    return;
                }

                const result = await response.json();

                if (result.isEndpointUnavailable) {
                    showEndpointWarning(result.message);
                    return;
                }

                // Xử lý JSON bọc từ PosController.FormatApiResponse (statusCode nằm trong JSON body)
                if (result.success && result.data) {
                    hideEndpointWarning();
                    transitionToPending(result.data, payload.paymentMethod);
                } else {
                    const statusCode = result.statusCode || 400;
                    let toastType = 'danger';

                    if (statusCode === 401 || statusCode === 403) {
                        toastType = 'warning';
                    } else if (statusCode === 409) {
                        toastType = 'warning';
                        if (result.code === 'PRICING_CHANGED') {
                            PosApp.PromoModule.clearPreview();
                            const refreshed = await PosApp.PromoModule.ensureCurrentQuote();
                            if (typeof showToast === 'function') {
                                showToast(refreshed?.quote
                                    ? 'Báo giá vừa thay đổi. Vui lòng kiểm tra lại và bấm Tạo đơn hàng lần nữa để xác nhận.'
                                    : 'Báo giá vừa thay đổi nhưng chưa thể tải lại. Vui lòng thử kiểm tra ưu đãi.', 'warning');
                            }
                            return;
                        }
                        await PosApp.AssignmentModule.refresh(true);
                    }

                    if (typeof showToast === 'function') {
                        showToast(result.message || 'Tạo đơn hàng thất bại từ Backend.', toastType);
                    }
                }
            } catch (err) {
                console.error('Lỗi khi tạo đơn hàng:', err);
                if (typeof showToast === 'function') {
                    showToast('Lỗi mạng hoặc không thể kết nối Backend.', 'danger');
                }
            } finally {
                isSubmitting = false;
                if (checkoutBtn) checkoutBtn.disabled = false;
                if (checkoutText) checkoutText.textContent = 'TẠO ĐƠN HÀNG';
                if (typeof hideLoading === 'function') hideLoading();
                if (!document.activeElement?.matches('#posActiveShift, #posActiveEmployee, #posReloadAssignments'))
                    PosApp.ScanModule.refocusScanner();
            }
        }

        function updateCartBreakdownFromPending(items) {
            if (!items || !Array.isArray(items) || items.length === 0) return;

            const tbody = document.getElementById('posCartTableBody');
            if (!tbody) return;

            // Kiểm tra xem đơn hàng có dữ liệu chiết khấu V7.1 hay không
            const hasV71Discount = items.some(function (i) {
                return (Number(i.discountPerUnit) > 0 || Number(i.lineDiscountAmount) > 0);
            });

            // Nếu đơn không có khuyến mãi V7.1, giữ nguyên hiển thị niêm yết cũ
            if (!hasV71Discount) return;

            // Xây dựng bản đồ dòng giỏ hàng theo data-book-id để ghép chính xác theo BookId (Backend OrderBy BookId)
            const rowMap = new Map();
            tbody.querySelectorAll('.cart-item-row[data-book-id]').forEach(function (row) {
                rowMap.set(Number(row.dataset.bookId), row);
            });

            // Duyệt từng item từ Backend và tìm hàng theo bookId
            items.forEach(function (serverItem) {
                const tr = rowMap.get(Number(serverItem.bookId));
                if (!tr) return; // Nếu không tìm thấy dòng sách trong giỏ thì bỏ qua an toàn

                const discountPerUnit = Number(serverItem.discountPerUnit) || 0;
                const lineDiscount = Number(serverItem.lineDiscountAmount) || 0;
                const netLineTotal = Number(serverItem.netLineTotal) || (serverItem.lineTotal - lineDiscount);

                // 1. Cập nhật cột Tên sách: nếu có giảm theo cuốn thì thêm badge chiết khấu
                if (discountPerUnit > 0) {
                    const tdTitle = tr.querySelector('.cart-item-title-col') || tr.children[1];
                    if (tdTitle && !tdTitle.querySelector('.promo-unit-badge')) {
                        const promoBadge = document.createElement('div');
                        promoBadge.className = 'badge bg-success-subtle text-success border border-success-subtle small mt-1 promo-unit-badge';
                        promoBadge.textContent = 'Giảm -' + formatMoneyVnd(discountPerUnit) + '/cuốn';
                        tdTitle.appendChild(promoBadge);
                    }
                }

                // 2. Cập nhật cột Thành tiền: xác định bằng class selector ổn định (.cart-item-linetotal-col)
                const tdLineTotal = tr.querySelector('.cart-item-linetotal-col') || tr.children[5];
                if (tdLineTotal) {
                    while (tdLineTotal.firstChild) {
                        tdLineTotal.removeChild(tdLineTotal.firstChild);
                    }

                    if (lineDiscount > 0) {
                        const originalSpan = document.createElement('div');
                        originalSpan.className = 'text-decoration-line-through text-muted small';
                        originalSpan.textContent = formatMoneyVnd(serverItem.lineTotal);
                        tdLineTotal.appendChild(originalSpan);

                        const netSpan = document.createElement('div');
                        netSpan.className = 'fw-bold text-danger fs-6';
                        netSpan.textContent = formatMoneyVnd(netLineTotal);
                        tdLineTotal.appendChild(netSpan);
                    } else {
                        const normalSpan = document.createElement('span');
                        normalSpan.className = 'fw-bold text-primary';
                        normalSpan.textContent = formatMoneyVnd(serverItem.lineTotal);
                        tdLineTotal.appendChild(normalSpan);
                    }
                }
            });
        }

        function transitionToPending(orderData, paymentMethod) {
            currentOrder = orderData;
            currentOrder.paymentMethod = paymentMethod;
            PosApp.CartModule.clearSavedDraft();

            // 1. Khóa giỏ hàng sang chế độ Read-only
            const cartCard = document.getElementById('posCartCard');
            const scanCard = document.getElementById('posScanSearchCard');
            if (cartCard) cartCard.classList.add('pos-cart-readonly');
            if (scanCard) scanCard.classList.add('pos-cart-readonly');

            // 2. Chuyển đổi panel hiển thị Cột Phải
            const draftPanel = document.getElementById('posDraftPanel');
            const pendingPanel = document.getElementById('posPendingPanel');
            if (draftPanel) draftPanel.classList.add('d-none');
            if (pendingPanel) pendingPanel.classList.remove('d-none');

            // 3. Bind bảng tiền CHÍNH THỨC từ Backend
            document.getElementById('pendingOrderCode').textContent = orderData.orderCode;
            document.getElementById('pendingSubTotal').textContent = formatMoneyVnd(orderData.subTotal);

            const discountRow = document.getElementById('pendingDiscountRow');
            const discountAmount = document.getElementById('pendingDiscountAmount');
            const promoNameEl = document.getElementById('pendingPromoName');
            if (promoNameEl) {
                promoNameEl.textContent = orderData.promotionName ? ' (' + orderData.promotionName + ')' : '';
            }

            if (orderData.discountAmount > 0) {
                discountAmount.textContent = '-' + formatMoneyVnd(orderData.discountAmount);
                discountRow.classList.remove('d-none');
            } else {
                discountRow.classList.add('d-none');
            }

            const pointsRow = document.getElementById('pendingPointsRow');
            const pointsAmount = document.getElementById('pendingPointsAmount');
            if (orderData.pointsUsedAmount > 0) {
                pointsAmount.textContent = '-' + formatMoneyVnd(orderData.pointsUsedAmount);
                pointsRow.classList.remove('d-none');
            } else {
                pointsRow.classList.add('d-none');
            }

            document.getElementById('pendingTotalAmount').textContent = formatMoneyVnd(orderData.totalAmount);

            // 4. Cập nhật chi tiết giảm giá từng dòng trong giỏ hàng (V7.1 ProductDiscount)
            if (orderData.items && orderData.items.length > 0) {
                updateCartBreakdownFromPending(orderData.items);
            }

            // 5. Khởi tạo tính tiền thối lại (P2)
            const cashInput = document.getElementById('cashGivenInput');
            if (cashInput) window.BookKioskMoneyInput.setValue(cashInput, '');
            calculateCashChange();

            // 6. Khởi động Timer đếm ngược (RemainingSeconds từ server, đồng hồ JS dùng performance.now)
            PosApp.TimerModule.start(orderData.remainingSeconds, orderData.expiresAt, orderData.serverTime);

            // 7. Cảnh báo beforeunload khi có đơn Pending
            window.onbeforeunload = function () {
                return 'Đơn hàng đang chờ thanh toán. Bạn có chắc chắn muốn rời khỏi trang?';
            };

            document.getElementById(paymentMethod === 'QR' ? 'payMethodQR' : 'payMethodCash').checked = true;
            switchPaymentBranch(paymentMethod);

            if (typeof showToast === 'function') {
                showToast(`Đã tạo đơn ${orderData.orderCode} (Pending). Vui lòng thanh toán!`, 'success');
            }
        }

        function switchPaymentBranch(method) {
            if (!currentOrder) return;
            currentOrder.paymentMethod = method;

            const cashBranch = document.getElementById('cashPaymentBranch');
            const qrBranch = document.getElementById('qrPaymentBranch');

            if (method === 'Cash') {
                if (cashBranch) cashBranch.classList.remove('d-none');
                if (qrBranch) qrBranch.classList.add('d-none');
                PosApp.PollModule.stopPolling();
            } else if (method === 'QR') {
                if (cashBranch) cashBranch.classList.add('d-none');
                if (qrBranch) qrBranch.classList.remove('d-none');

                const qrBox = document.getElementById('qrContentBox');
                const qrErrorBox = document.getElementById('qrErrorBox');
                const qrImg = document.getElementById('pendingQrImage');
                const qrDes = document.getElementById('pendingQrDes');

                // Production chỉ nhận URL HTTPS từ Backend. Development dùng QR thật về mặt mã hóa,
                // nhưng nội dung chỉ là mã đơn thử nghiệm và không chứa thông tin chuyển khoản.
                const rawQrUrl = (currentOrder && currentOrder.sepayQrCodeUrl) ? currentOrder.sepayQrCodeUrl.trim() : '';
                const demoMode = window.POS_CONFIG?.allowDemoPayment === true;
                const demoQrUrl = currentOrder?.orderCode
                    ? `/Pos/DemoQr?orderCode=${encodeURIComponent(currentOrder.orderCode)}` : '';
                const qrUrl = demoMode ? demoQrUrl : rawQrUrl;
                const allowMockQr = (window.POS_CONFIG && window.POS_CONFIG.allowMockQr === true) ||
                                    (document.getElementById('posWrapper')?.dataset?.allowMockQr === 'true');
                const isInternalMockQr = allowMockQr && (qrUrl === '/images/mock-qr.svg');
                const isValidQr = qrUrl.length > 0 && (qrUrl.toLowerCase().startsWith('https://') ||
                    isInternalMockQr || (demoMode && qrUrl === demoQrUrl));

                if (isValidQr) {
                    if (qrBox) qrBox.classList.remove('d-none');
                    if (qrErrorBox) qrErrorBox.classList.add('d-none');
                    if (qrImg) {
                        qrImg.alt = demoMode ? 'Mã QR thử nghiệm, không dùng để chuyển tiền' : 'Mã VietQR thanh toán';
                        qrImg.onerror = () => {
                            qrBox?.classList.add('d-none');
                            qrErrorBox?.classList.remove('d-none');
                            PosApp.PollModule.stopPolling();
                            if (typeof showToast === 'function')
                                showToast('Không tải được hình mã QR. Vui lòng kiểm tra lại đơn hàng.', 'warning');
                        };
                        qrImg.src = qrUrl;
                    }
                    if (qrDes) qrDes.textContent = currentOrder.orderCode;
                    const instruction = document.getElementById('pendingQrInstruction');
                    if (instruction && demoMode) instruction.textContent = 'Mã QR thử nghiệm — không dùng để chuyển tiền';
                    document.getElementById('pendingQrPollingNote')?.classList.toggle('d-none', demoMode);

                    if (demoMode) PosApp.PollModule.stopPolling();
                    else PosApp.PollModule.startPolling(currentOrder.orderId);
                } else {
                    // Không có URL hợp lệ: chặn hiển thị QR, dừng polling và hiển thị thông báo lỗi
                    if (qrBox) qrBox.classList.add('d-none');
                    if (qrErrorBox) qrErrorBox.classList.remove('d-none');
                    PosApp.PollModule.stopPolling();

                    if (typeof showToast === 'function') {
                        showToast('Không thể hiển thị mã QR: Máy chủ chưa cung cấp liên kết thanh toán hợp lệ.', 'danger');
                    }
                }
            }
        }

        async function simulateQrPayment() {
            if (!window.POS_CONFIG?.allowDemoPayment || !currentOrder || currentOrder.paymentMethod !== 'QR' || isSubmitting) return;
            const orderId = currentOrder.orderId;
            const button = document.getElementById('btnSimulateQrPayment');
            const originalLabel = button?.textContent;
            isSubmitting = true;
            if (button) {
                button.disabled = true;
                button.textContent = 'Đang xác nhận thanh toán...';
            }
            try {
                const response = await fetch(`/Pos/SimulateQrPayment?orderId=${orderId}`, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': getAntiForgeryToken(), 'Accept': 'application/json' }
                });
                if (response.redirected && response.url?.includes('/Account/Login')) {
                    if (typeof showToast === 'function')
                        showToast('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại rồi kiểm tra trạng thái đơn.', 'warning');
                    return;
                }
                if (!response.ok) {
                    if (typeof showToast === 'function')
                        showToast('Không thể xác nhận thanh toán mô phỏng. Vui lòng kiểm tra trạng thái đơn và thử lại.', 'warning');
                    return;
                }
                const result = await response.json();
                if (result.success && result.data && orderStatus(result.data) === 'paid') {
                    PosApp.PollModule.stopPolling();
                    onOrderPaidByWebhook(orderId);
                } else if (typeof showToast === 'function') {
                    showToast(result.message || 'Chưa thể hoàn tất thanh toán mô phỏng.', 'warning');
                }
            } catch (error) {
                console.error('Lỗi xác nhận thanh toán mô phỏng:', error);
                if (typeof showToast === 'function') showToast('Không kết nối được máy chủ. Vui lòng kiểm tra trạng thái đơn.', 'warning');
            } finally {
                isSubmitting = false;
                if (button) {
                    button.disabled = false;
                    button.textContent = originalLabel;
                }
            }
        }

        function calculateCashChange() {
            if (!currentOrder) return;
            const cashInput = document.getElementById('cashGivenInput');
            const changeSpan = document.getElementById('cashChangeAmount');
            if (!cashInput || !changeSpan) return;

            const parsedCash = window.BookKioskMoneyInput?.getValue(cashInput, { nullable: true });
            const given = parsedCash?.valid && parsedCash.value != null ? parsedCash.value : 0;
            const diff = given - currentOrder.totalAmount;

            if (diff >= 0) {
                changeSpan.textContent = formatMoneyVnd(diff);
                changeSpan.className = 'text-success fs-6';
            } else {
                changeSpan.textContent = `Thiếu ${formatMoneyVnd(Math.abs(diff))}`;
                changeSpan.className = 'text-danger fs-6';
            }
        }

        async function confirmCashPayment() {
            if (!currentOrder || isSubmitting) return;

            isSubmitting = true;
            const btn = document.getElementById('btnConfirmCashPayment');
            const btnCancel = document.getElementById('btnOpenCancelModal');
            const cashInput = document.getElementById('cashGivenInput');
            
            // Chuyển sang trạng thái CONFIRMING: Khóa thao tác tránh click trùng
            if (btn) {
                btn.disabled = true;
                btn.innerHTML = '<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>ĐANG XÁC NHẬN...';
            }
            if (btnCancel) btnCancel.disabled = true;
            if (cashInput) cashInput.disabled = true;

            if (typeof showLoading === 'function') showLoading('Đang xác nhận thu tiền mặt...');

            try {
                // docs 04 §3.3: POST không body
                const response = await fetch(`/Pos/ConfirmPayment?orderId=${currentOrder.orderId}`, {
                    method: 'POST',
                    headers: {
                        'RequestVerificationToken': getAntiForgeryToken()
                    }
                });

                const result = await response.json();

                // 1. Trạng thái ENDPOINT_UNAVAILABLE (Backend chưa có route / không wrapper)
                if (result.isEndpointUnavailable) {
                    showEndpointWarning(result.message);
                    return;
                }

                // 2. Thành công -> Xuất hóa đơn
                if (result.success && result.data) {
                    onPaymentSuccess(result.data);
                    return;
                }

                // 3. Xử lý lỗi 409 Conflict: Đơn đã Paid qua SePay hoặc đã bị worker 4 phút Cancel
                if (result.statusCode === 409) {
                    console.warn('[POS Confirm] Gặp mã lỗi 409 Conflict. Kiểm tra lại trạng thái thực tế từ Backend...');
                    try {
                        const pollResp = await fetch(`/Pos/PollStatus?orderId=${currentOrder.orderId}`, {
                            headers: { 'Accept': 'application/json' }
                        });
                        const pollResult = await pollResp.json();
                        if (pollResult.success && pollResult.data) {
                            const st = orderStatus(pollResult.data);
                            if (st === 'paid') {
                                if (typeof showToast === 'function') {
                                    showToast('Đơn hàng đã được thanh toán thành công!', 'success');
                                }
                                fetchReceiptAndShow(currentOrder.orderId, 'Cash');
                                return;
                            } else if (st === 'cancelled') {
                                PosApp.TimerModule.stop();
                                PosApp.PollModule.stopPolling();
                                window.onbeforeunload = null;
                                reopenCartAfterCancellation('Đơn hàng đã bị hủy tự động do hết hạn (Worker 4 phút). Kho sách đã được nhả về giỏ hàng.');
                                return;
                            }
                        }
                    } catch (pollErr) {
                        console.error('Lỗi khi thăm dò trạng thái sau 409:', pollErr);
                        // Lỗi mạng không bao giờ báo "đã thanh toán"
                        if (typeof showToast === 'function') {
                            showToast('Lỗi kết nối khi kiểm tra trạng thái đơn hàng. Vui lòng bấm thử lại.', 'warning');
                        }
                        return;
                    }
                }

                // Các lỗi nghiệp vụ khác
                if (typeof showToast === 'function') {
                    showToast(result.message || 'Xác nhận thanh toán thất bại.', 'danger');
                }
            } catch (err) {
                console.error('Lỗi mạng khi xác nhận thanh toán:', err);
                // Giữ nguyên trạng thái Pending để thu ngân có thể bấm thử lại — Lỗi mạng không bao giờ báo "đã thanh toán"
                if (typeof showToast === 'function') {
                    showToast('Lỗi kết nối khi xác nhận thanh toán. Đơn hàng được giữ nguyên để bạn thử lại.', 'warning');
                }
            } finally {
                isSubmitting = false;
                if (btn) {
                    btn.disabled = false;
                    btn.innerHTML = '<i class="fas fa-check-circle me-2"></i>XÁC NHẬN ĐÃ THU TIỀN MẶT';
                }
                if (btnCancel) btnCancel.disabled = false;
                if (cashInput) cashInput.disabled = false;
                if (typeof hideLoading === 'function') hideLoading();
            }
        }

        function onOrderPaidByWebhook(orderId) {
            // Khi webhook SePay chốt đơn tự động
            if (!currentOrder || currentOrder.orderId !== orderId) return;

            // Vô hiệu hóa nút nhận tiền mặt ngay lập tức
            const btn = document.getElementById('btnConfirmCashPayment');
            if (btn) btn.disabled = true;

            if (typeof showToast === 'function') {
                const message = window.POS_CONFIG?.allowDemoPayment
                    ? `Thanh toán mô phỏng thành công cho đơn ${currentOrder.orderCode}.`
                    : `Khách đã chuyển khoản thành công cho đơn ${currentOrder.orderCode}!`;
                showToast(message, 'success');
            }

            // CMS-POS-02: Không gọi POST /Pos/ConfirmPayment (write) cho đơn QR đã Paid.
            // Thử đọc receipt từ endpoint đọc; nếu chưa có thì hiển thị trạng thái chưa tải được hóa đơn
            fetchReceiptAndShow(orderId, 'QR');
        }

        async function fetchReceiptAndShow(orderId, method) {
            if (typeof showLoading === 'function') showLoading('Đang tải hóa đơn bán lẻ...');
            try {
                // Thử đọc hóa đơn chính thức qua GET /Orders/Receipt/{id} (read operation)
                const response = await fetch(`/Orders/Receipt/${orderId}`, {
                    headers: { 'Accept': 'application/json' }
                });

                const result = await response.json();
                if (result.success && result.data) {
                    onPaymentSuccess(result.data, true);
                    return;
                }
            } catch (err) {
                console.warn('Endpoint đọc hóa đơn chưa có hoặc lỗi mạng (Issue #34):', err);
            } finally {
                if (typeof hideLoading === 'function') hideLoading();
            }

            // CMS-POS-02: Tuyệt đối không tự dựng hóa đơn giả ở client (không tự tạo completedAt, không tự tính pointsEarned)
            // Hiển thị trạng thái "Đã thanh toán, chưa tải được hóa đơn chính thức" và khóa nút in
            showPaidWithoutReceipt(currentOrder, method);
        }

        async function fetchOfficialReceipt(orderId) {
            if (!orderId) return;
            if (typeof showLoading === 'function') showLoading('Đang tải lại hóa đơn chính thức từ máy chủ...');
            try {
                const response = await fetch(`/Orders/Receipt/${orderId}`, {
                    headers: { 'Accept': 'application/json' }
                });
                const result = await response.json();
                if (result.success && result.data) {
                    onPaymentSuccess(result.data, true);
                    if (typeof showToast === 'function') {
                        showToast('Đã tải hóa đơn chính thức thành công!', 'success');
                    }
                } else {
                    if (typeof showToast === 'function') {
                        showToast(result.message || 'Chưa thể tải hóa đơn chính thức từ máy chủ (Chờ Issue #34).', 'warning');
                    }
                }
            } catch (err) {
                console.error('Lỗi khi tải lại hóa đơn:', err);
                if (typeof showToast === 'function') {
                    showToast('Lỗi kết nối khi tải lại hóa đơn.', 'danger');
                }
            } finally {
                if (typeof hideLoading === 'function') hideLoading();
            }
        }

        function showPaidWithoutReceipt(order, method) {
            if (!order) return;
            PosApp.TimerModule.stop();
            PosApp.PollModule.stopPolling();
            window.onbeforeunload = null;

            // CMS-POS-PRINT-01: Tuyệt đối KHÔNG đổ dữ liệu giỏ hàng, dòng sách, số tiền vào #receiptPrintArea khi chưa có hóa đơn chính thức
            onPaymentSuccess(null, false);
        }

        function clearReceiptDom() {
            const receiptArea = document.getElementById('receiptPrintArea');
            if (receiptArea) receiptArea.setAttribute('data-receipt-official', 'false');

            const unofficialNotice = document.getElementById('receiptUnofficialNotice');
            if (unofficialNotice) unofficialNotice.classList.remove('d-none');

            const orderCodeEl = document.getElementById('receiptOrderCode');
            if (orderCodeEl) orderCodeEl.textContent = '--';

            const createdAtEl = document.getElementById('receiptCreatedAt');
            if (createdAtEl) createdAtEl.textContent = '--/--/---- --:--';

            const completedAtEl = document.getElementById('receiptCompletedAt');
            if (completedAtEl) completedAtEl.textContent = '--/--/---- --:--';

            const cashierEl = document.getElementById('receiptCashierName');
            if (cashierEl) cashierEl.textContent = '--';

            const memberEl = document.getElementById('receiptMemberName');
            if (memberEl) memberEl.textContent = '--';

            const pointsRow = document.getElementById('receiptPointsEarnedRow');
            if (pointsRow) pointsRow.classList.add('d-none');

            const tbody = document.getElementById('receiptItemsBody');
            if (tbody) tbody.innerHTML = '';

            const subTotalEl = document.getElementById('receiptSubTotal');
            if (subTotalEl) subTotalEl.textContent = '--';

            const discountRow = document.getElementById('receiptDiscountRow');
            if (discountRow) discountRow.classList.add('d-none');

            const pointsUsedRow = document.getElementById('receiptPointsUsedRow');
            if (pointsUsedRow) pointsUsedRow.classList.add('d-none');

            const totalEl = document.getElementById('receiptTotalAmount');
            if (totalEl) totalEl.textContent = '--';

            const paymentMethodEl = document.getElementById('receiptPaymentMethod');
            if (paymentMethodEl) paymentMethodEl.textContent = '--';
        }

        function onPaymentSuccess(receiptData, isOfficial = true) {
            PosApp.TimerModule.stop();
            PosApp.PollModule.stopPolling();
            window.onbeforeunload = null;

            renderReceipt(receiptData, isOfficial);

            const receiptModalEl = document.getElementById('receiptModal');
            if (receiptModalEl) {
                const modal = new bootstrap.Modal(receiptModalEl);
                modal.show();
            }
        }

        function renderReceipt(receipt, isOfficial = true) {
            // CMS-POS-02 & CMS-POS-PRINT-01: Phân biệt hóa đơn chính thức vs chưa có hóa đơn chính thức
            const receiptArea = document.getElementById('receiptPrintArea');
            const alertPending = document.getElementById('receiptPendingAlert');
            const btnRetryReceipt = document.getElementById('btnRetryFetchReceipt');
            const btnPrint = document.getElementById('btnPrintReceipt');
            const unofficialNotice = document.getElementById('receiptUnofficialNotice');

            if (isOfficial && receipt) {
                if (receiptArea) receiptArea.setAttribute('data-receipt-official', 'true');
                if (alertPending) alertPending.classList.add('d-none');
                if (btnRetryReceipt) btnRetryReceipt.classList.add('d-none');
                if (unofficialNotice) unofficialNotice.classList.add('d-none');
                if (btnPrint) {
                    btnPrint.disabled = false;
                    btnPrint.title = '';
                }

                // Thông tin cửa hàng (lấy từ Backend / appsettings)
                const storeNameEl = document.getElementById('receiptStoreName');
                const storeAddressEl = document.getElementById('receiptStoreAddress');
                const storeContactEl = document.getElementById('receiptStoreContact');
                if (storeNameEl && receipt.storeName) storeNameEl.textContent = receipt.storeName;
                if (storeAddressEl && receipt.storeAddress) storeAddressEl.textContent = receipt.storeAddress;
                if (storeContactEl) {
                    const contactParts = [];
                    if (receipt.storeHotline) contactParts.push(`Hotline: ${receipt.storeHotline}`);
                    if (receipt.storeWebsite) contactParts.push(`Web: ${receipt.storeWebsite}`);
                    if (contactParts.length > 0) storeContactEl.textContent = contactParts.join(' - ');
                }

                document.getElementById('receiptOrderCode').textContent = receipt.orderCode || '--';
                document.getElementById('receiptCreatedAt').textContent = formatDateTime(receipt.createdAt);
                document.getElementById('receiptCompletedAt').textContent = receipt.completedAt ? formatDateTime(receipt.completedAt) : '--/--/---- --:--';
                document.getElementById('receiptCashierName').textContent =
                    [receipt.employeeName?.trim() || receipt.cashierName || 'Thu ngân',
                        receipt.employeeCode?.trim()].filter(Boolean).join(' · ');
                document.getElementById('receiptMemberName').textContent = receipt.memberDisplayName || 'Khách vãng lai';

                const pointsRow = document.getElementById('receiptPointsEarnedRow');
                const pointsSpan = document.getElementById('receiptPointsEarned');
                if (receipt.pointsEarned && receipt.pointsEarned > 0) {
                    pointsSpan.textContent = `+${receipt.pointsEarned} điểm`;
                    pointsRow.classList.remove('d-none');
                } else {
                    pointsRow.classList.add('d-none');
                }

                // Render dòng sách (DOM an toàn, tránh innerHTML với text ngoài)
                const tbody = document.getElementById('receiptItemsBody');
                tbody.innerHTML = '';

                const items = receipt.items || [];
                items.forEach(item => {
                    const tr = document.createElement('tr');

                    const tdTitle = document.createElement('td');
                    tdTitle.textContent = item.title || `Sách #${item.bookId}`;

                    if (item.lineDiscountAmount && item.lineDiscountAmount > 0) {
                        const discountBadge = document.createElement('div');
                        discountBadge.className = 'small text-success';
                        discountBadge.textContent = `(-${formatMoneyVnd(item.discountPerUnit || 0)}/cuốn)`;
                        tdTitle.appendChild(discountBadge);
                    }

                    const tdQty = document.createElement('td');
                    tdQty.className = 'text-center';
                    tdQty.textContent = (item.quantity || 1).toString();

                    const tdPrice = document.createElement('td');
                    tdPrice.className = 'text-end';
                    tdPrice.textContent = formatMoneyVnd(item.unitPrice || 0);

                    const tdTotal = document.createElement('td');
                    if (item.lineDiscountAmount && item.lineDiscountAmount > 0) {
                        tdTotal.className = 'text-end';
                        const delEl = document.createElement('del');
                        delEl.className = 'text-muted small d-block';
                        delEl.textContent = formatMoneyVnd(item.lineTotal || (item.unitPrice * item.quantity));
                        const netEl = document.createElement('span');
                        netEl.className = 'fw-bold text-success';
                        netEl.textContent = formatMoneyVnd(item.netLineTotal);
                        tdTotal.appendChild(delEl);
                        tdTotal.appendChild(netEl);
                    } else {
                        tdTotal.className = 'text-end fw-bold';
                        tdTotal.textContent = formatMoneyVnd(item.lineTotal || (item.unitPrice * item.quantity));
                    }

                    tr.appendChild(tdTitle);
                    tr.appendChild(tdQty);
                    tr.appendChild(tdPrice);
                    tr.appendChild(tdTotal);
                    tbody.appendChild(tr);
                });

                const unassignedNotice = document.getElementById('receiptUnassignedNotice');
                if (unassignedNotice) {
                    const isProductDiscount = receipt.promotionType === 2 || receipt.promotionType === 'ProductDiscount';
                    const hasAnyLineDiscount = (receipt.items || []).some(i => i.lineDiscountAmount && i.lineDiscountAmount > 0);
                    if (isProductDiscount && !hasAnyLineDiscount && receipt.discountAmount > 0) {
                        unassignedNotice.classList.remove('d-none');
                    } else {
                        unassignedNotice.classList.add('d-none');
                    }
                }

                // Totals
                document.getElementById('receiptSubTotal').textContent = formatMoneyVnd(receipt.subTotal);

                const discountRow = document.getElementById('receiptDiscountRow');
                const discountSpan = document.getElementById('receiptDiscountAmount');
                const discountLabel = document.getElementById('receiptDiscountLabel');
                if (receipt.discountAmount > 0) {
                    discountSpan.textContent = '-' + formatMoneyVnd(receipt.discountAmount);
                    let labelText = 'Giảm khuyến mãi:';
                    if (Array.isArray(receipt.appliedPromotions) && receipt.appliedPromotions.length) {
                        labelText = `KM - ${receipt.appliedPromotions.map(p => {
                            const voucher = p.voucherCode ? ` (${p.voucherCode})` : '';
                            const tier = p.appliedTierLevel ? ` (Mức ${p.appliedTierLevel})` : '';
                            return `${p.promotionName}${voucher}${tier}`;
                        }).join(' + ')}:`;
                    } else if (receipt.promotionName) {
                        let promoTypeStr = '';
                        if (receipt.promotionType === 1 || receipt.promotionType === 'OrderDiscount') {
                            promoTypeStr = ' (Hóa đơn)';
                        } else if (receipt.promotionType === 2 || receipt.promotionType === 'ProductDiscount') {
                            promoTypeStr = ' (Từng sách)';
                        } else if (receipt.promotionType === 3 || receipt.promotionType === 'VoucherDiscount') {
                            promoTypeStr = receipt.voucherCodeAtTime
                                ? ` (Voucher ${receipt.voucherCodeAtTime})`
                                : ' (Voucher)';
                        }
                        labelText = `KM - ${receipt.promotionName}${promoTypeStr}:`;
                    }
                    if (discountLabel) discountLabel.textContent = labelText;
                    discountRow.classList.remove('d-none');
                } else {
                    discountRow.classList.add('d-none');
                }

                const pointsUsedRow = document.getElementById('receiptPointsUsedRow');
                const pointsUsedSpan = document.getElementById('receiptPointsUsedAmount');
                if (receipt.pointsUsedAmount > 0) {
                    document.getElementById('receiptPointsUsedLabel').textContent =
                        `Trừ điểm thành viên (${receipt.pointsUsed} điểm):`;
                    pointsUsedSpan.textContent = '-' + formatMoneyVnd(receipt.pointsUsedAmount);
                    pointsUsedRow.classList.remove('d-none');
                } else {
                    pointsUsedRow.classList.add('d-none');
                }

                document.getElementById('receiptTotalAmount').textContent = formatMoneyVnd(receipt.totalAmount);
                document.getElementById('receiptPaymentMethod').textContent = receipt.paymentMethod === 'QR' ? 'Chuyển khoản QR' : 'Tiền mặt';
            } else {
                if (receiptArea) receiptArea.setAttribute('data-receipt-official', 'false');
                if (alertPending) alertPending.classList.remove('d-none');
                if (btnRetryReceipt) btnRetryReceipt.classList.remove('d-none');
                if (unofficialNotice) unofficialNotice.classList.remove('d-none');
                if (btnPrint) {
                    btnPrint.disabled = true;
                    btnPrint.title = 'Chưa thể in: Dữ liệu hóa đơn chính thức chưa được tải từ máy chủ.';
                }

                // CMS-POS-PRINT-01: Tuyệt đối không đổ dữ liệu đơn vào #receiptPrintArea
                clearReceiptDom();
            }
        }

        async function executeCancelOrder() {
            if (!currentOrder || isSubmitting) return;

            isSubmitting = true;
            const btn = document.getElementById('btnConfirmCancelOrder');
            if (btn) btn.disabled = true;

            if (typeof showLoading === 'function') showLoading('Đang hủy đơn hàng và nhả kho...');

            try {
                // docs 04 §3.3: POST không body
                const response = await fetch(`/Pos/CancelOrder?orderId=${currentOrder.orderId}`, {
                    method: 'POST',
                    headers: {
                        'RequestVerificationToken': getAntiForgeryToken()
                    }
                });

                const result = await response.json();

                if (result.isEndpointUnavailable) {
                    showEndpointWarning(result.message);
                    return;
                }

                if (result.success) {
                    // Đóng modal hủy
                    const modalEl = document.getElementById('cancelOrderModal');
                    const modal = bootstrap.Modal.getInstance(modalEl);
                    if (modal) modal.hide();

                    PosApp.TimerModule.stop();
                    PosApp.PollModule.stopPolling();
                    window.onbeforeunload = null;

                    // Mở lại giỏ hàng cho thu ngân sửa tiếp
                    reopenCartAfterCancellation('Đơn hàng đã được hủy thành công, kho sách đã được nhả.');
                } else {
                    if (typeof showToast === 'function') {
                        showToast(result.message || 'Hủy đơn hàng thất bại.', 'danger');
                    }
                }
            } catch (err) {
                console.error('Lỗi khi hủy đơn hàng:', err);
                if (typeof showToast === 'function') {
                    showToast('Lỗi kết nối khi hủy đơn hàng.', 'danger');
                }
            } finally {
                isSubmitting = false;
                if (btn) btn.disabled = false;
                if (typeof hideLoading === 'function') hideLoading();
            }
        }

        async function handleOrderTimeoutExpired() {
            if (!currentOrder) return;

            // 1. Khóa các thao tác thanh toán
            const btnConfirmCash = document.getElementById('btnConfirmCashPayment');
            if (btnConfirmCash) btnConfirmCash.disabled = true;

            if (typeof showToast === 'function') {
                showToast('Hết thời gian thanh toán (4:00)! Đang kiểm tra trạng thái máy chủ...', 'warning');
            }

            try {
                // 2. Thăm dò trạng thái server 1 lần cuối
                const checkResp = await fetch(`/Pos/PollStatus?orderId=${currentOrder.orderId}`, {
                    headers: { 'Accept': 'application/json' }
                });
                const checkResult = await checkResp.json();

                if (checkResult.success && checkResult.data) {
                    const st = orderStatus(checkResult.data);
                    if (st === 'paid') {
                        // Khách đã trả tiền ngay giây cuối -> sang hóa đơn
                        onOrderPaidByWebhook(currentOrder.orderId);
                        return;
                    }
                }

                // 3. Nếu vẫn Pending -> Gọi cancel (docs 04 §3.3: POST không body)
                const cancelResp = await fetch(`/Pos/CancelOrder?orderId=${currentOrder.orderId}`, {
                    method: 'POST',
                    headers: {
                        'RequestVerificationToken': getAntiForgeryToken()
                    }
                });

                const cancelResult = await cancelResp.json();

                if (cancelResult.success) {
                    PosApp.TimerModule.stop();
                    PosApp.PollModule.stopPolling();
                    window.onbeforeunload = null;

                    reopenCartAfterCancellation('Đơn hàng đã hết hạn thanh toán (4 phút), kho sách đã được mở khóa tự động.');
                }
            } catch (err) {
                console.error('Lỗi trong quy trình timeout:', err);
            }
        }

        function onOrderCancelledRemotely() {
            PosApp.TimerModule.stop();
            PosApp.PollModule.stopPolling();
            window.onbeforeunload = null;
            reopenCartAfterCancellation('Đơn hàng đã bị hủy bởi hệ thống hoặc phiên làm việc khác. Kho sách đã được nhả.');
        }

        function reopenCartAfterCancellation(msg) {
            currentOrder = null;
            PosApp.CartModule.saveDraft();

            // Mở khóa giỏ hàng
            const cartCard = document.getElementById('posCartCard');
            const scanCard = document.getElementById('posScanSearchCard');
            if (cartCard) cartCard.classList.remove('pos-cart-readonly');
            if (scanCard) scanCard.classList.remove('pos-cart-readonly');

            // Quay về Draft panel
            const draftPanel = document.getElementById('posDraftPanel');
            const pendingPanel = document.getElementById('posPendingPanel');
            if (draftPanel) draftPanel.classList.remove('d-none');
            if (pendingPanel) pendingPanel.classList.add('d-none');

            if (typeof showToast === 'function') {
                showToast(msg, 'warning');
            }
            PosApp.ScanModule.refocusScanner();
        }

        function resetToDraft() {
            currentOrder = null;
            PosApp.MemberModule.reset();
            PosApp.PromoModule.reset();
            const cashRadio = document.getElementById('draftPayCash');
            if (cashRadio) cashRadio.checked = true;
            const qrRadio = document.getElementById('draftPayQR');
            if (qrRadio) qrRadio.checked = false;
            PosApp.CartModule.clearCart();

            const cartCard = document.getElementById('posCartCard');
            const scanCard = document.getElementById('posScanSearchCard');
            if (cartCard) cartCard.classList.remove('pos-cart-readonly');
            if (scanCard) scanCard.classList.remove('pos-cart-readonly');

            const draftPanel = document.getElementById('posDraftPanel');
            const pendingPanel = document.getElementById('posPendingPanel');
            if (draftPanel) draftPanel.classList.remove('d-none');
            if (pendingPanel) pendingPanel.classList.add('d-none');

            PosApp.ScanModule.refocusScanner();
        }

        function showEndpointWarning(message) {
            const box = document.getElementById('endpointUnavailableBox');
            const msgEl = document.getElementById('endpointUnavailableMessage');
            if (box) {
                if (msgEl && message) msgEl.textContent = message;
                box.classList.remove('d-none');
                box.scrollIntoView({ behavior: 'smooth', block: 'center' });
            }
        }

        function hideEndpointWarning() {
            const box = document.getElementById('endpointUnavailableBox');
            if (box) box.classList.add('d-none');
        }

        return {
            init: init,
            createCounterOrder: createCounterOrder,
            handleOrderTimeoutExpired: handleOrderTimeoutExpired,
            onOrderPaidByWebhook: onOrderPaidByWebhook,
            onOrderCancelledRemotely: onOrderCancelledRemotely
        };
    })();

    // Tự động khởi chạy khi DOM tải xong
    PosApp.AssignmentModule = (() => {
        const get = id => document.getElementById(id);
        let shifts = [];
        let strictAssignmentRequired = null;
        let loading;

        function renderEmployees(assignmentId = '') {
            const shift = get('posActiveShift');
            const employee = get('posActiveEmployee');
            const list = shifts.find(item => String(item.workShiftId) === shift.value)?.employees ?? [];
            employee.replaceChildren(new Option('Chọn nhân viên', ''), ...list.map(item =>
                new Option([item.employeeCode, item.employeeName].filter(Boolean).join(' · '), item.assignmentId)));
            employee.value = list.some(item => String(item.assignmentId) === assignmentId) ? assignmentId : '';
            employee.disabled = !list.length;
        }

        function refresh(clear = false) {
            const shift = get('posActiveShift');
            if (!shift) return Promise.resolve();
            if (loading) return clear ? loading.then(() => refresh(true)) : loading;
            const employee = get('posActiveEmployee');
            const status = get('posAssignmentStatus');
            const retry = get('posReloadAssignments');
            const oldShift = shift.value;
            const oldEmployee = clear ? '' : employee.value;
            shift.disabled = employee.disabled = retry.disabled = true;
            status.textContent = 'Đang tải ca đang hoạt động…';
            loading = (async () => {
                try {
                    const [policyResponse, response] = await Promise.all([
                        fetch('/Pos/AssignmentPolicy', { cache: 'no-store', headers: { Accept: 'application/json' } }),
                        fetch('/Pos/ActiveShifts', { cache: 'no-store', headers: { Accept: 'application/json' } })
                    ]);
                    const [policy, result] = await Promise.all([policyResponse.json(), response.json()]);
                    if (!policyResponse.ok || policyResponse.redirected ||
                        typeof policy.data?.strictAssignmentRequired !== 'boolean' ||
                        !response.ok || response.redirected || !Array.isArray(result.data)) throw new Error();
                    strictAssignmentRequired = policy.data.strictAssignmentRequired;
                    shifts = result.data.filter(item => Number.isInteger(item?.workShiftId) &&
                        Array.isArray(item.employees) && item.employees.length &&
                        item.employees.every(person => Number.isInteger(person?.assignmentId) && person.assignmentId > 0));
                    shift.replaceChildren(new Option('Chọn ca', ''), ...shifts.map(item =>
                        new Option(item.shiftName + ' · ' + item.workDate + ' · ' + item.startTime + '–' + item.endTime, item.workShiftId)));
                    shift.value = shifts.some(item => String(item.workShiftId) === oldShift) ? oldShift : '';
                    shift.disabled = !shifts.length;
                    renderEmployees(oldEmployee);
                    status.textContent = !shifts.length ? (strictAssignmentRequired ?
                        'Không có ca và nhân viên đủ điều kiện. Không thể tạo đơn khi chế độ bắt buộc phân công đang bật.' :
                        'Chưa có ca hợp lệ. Hệ thống đang cho phép bán hàng theo chế độ tương thích, không ghi nhận nhân viên phụ trách.') :
                        (clear || (oldEmployee && !employee.value) ? 'Phân công cần xác nhận lại. Chọn nhân viên trước khi tạo đơn.' : '');
                } catch {
                    shifts = [];
                    strictAssignmentRequired = null;
                    shift.replaceChildren(new Option('Chọn ca', ''));
                    renderEmployees();
                    status.textContent = 'Không xác minh được chính sách phân công hoặc ca đang hoạt động. Hãy tải lại; hệ thống không tự chuyển sang chế độ tương thích.';
                } finally {
                    retry.disabled = false;
                    loading = null;
                }
            })();
            return loading;
        }

        return {
            init() {
                const shift = get('posActiveShift');
                if (!shift) return;
                shift.addEventListener('change', () => {
                    renderEmployees();
                    PosApp.CartModule.saveDraft();
                });
                get('posActiveEmployee').addEventListener('change', PosApp.CartModule.saveDraft);
                get('posReloadAssignments').addEventListener('click', () => refresh());
                refresh();
            },
            refresh,
            async restoreDraft(context) {
                const shift = get('posActiveShift');
                if (!shift) return true;
                await refresh();
                const shiftId = typeof context.shiftId === 'string' ? context.shiftId : '';
                const assignmentId = typeof context.assignmentId === 'string' ? context.assignmentId : '';
                if (!shiftId) return true;
                if (strictAssignmentRequired === null) return false;
                if (!shifts.some(item => String(item.workShiftId) === shiftId)) {
                    if (typeof showToast === 'function')
                        showToast('Ca làm trong đơn tạm không còn hợp lệ. Vui lòng chọn lại.', 'warning');
                    return true;
                }
                shift.value = shiftId;
                renderEmployees(assignmentId);
                if (assignmentId && get('posActiveEmployee').value !== assignmentId && typeof showToast === 'function')
                    showToast('Nhân viên trong đơn tạm không còn được phân công vào ca này. Vui lòng chọn lại.', 'warning');
                return true;
            },
            async validate() {
                await refresh();
                const employee = get('posActiveEmployee');
                if (employee.value) return Number(employee.value);
                if (strictAssignmentRequired === false) return 0;
                const status = get('posAssignmentStatus');
                if (!status.textContent) status.textContent = 'Chọn ca và nhân viên trước khi tạo đơn.';
                const shift = get('posActiveShift');
                (employee.disabled ? (shift.disabled ? get('posReloadAssignments') : shift) : employee).focus();
                return null;
            }
        };
    })();

    document.addEventListener('DOMContentLoaded', function () {
        PosApp.AssignmentModule.init();
        PosApp.ScanModule.init();
        PosApp.CartModule.init();
        PosApp.MemberModule.init();
        PosApp.PromoModule.init();
        PosApp.CheckoutModule.init();
        PosApp.CartModule.restoreDraft();
    });

    window.PosApp = PosApp;

})(window, document);
