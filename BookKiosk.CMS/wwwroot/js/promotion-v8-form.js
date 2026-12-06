(() => {
    'use strict';
    const form = document.getElementById('promotion-v8-form');
    if (!form) return;
    const rows = document.getElementById('product-discount-rows');
    const modalElement = document.getElementById('book-search-modal');
    const modal = bootstrap.Modal.getOrCreateInstance(modalElement);
    const searchResults = document.getElementById('book-search-results');
    const searchPaging = document.getElementById('book-search-paging');
    const validation = window.BookKioskValidation;
    const businessMoneyErrors = new WeakMap();
    const type = () => Number(form.querySelector('[name="PromotionType"]:checked')?.value || 1);
    const money = input => window.BookKioskMoneyInput?.getValue(input)?.value ?? 0;
    const esc = value => String(value ?? '').replace(/[&<>'"]/g, c => ({ '&':'&amp;', '<':'&lt;', '>':'&gt;', "'":'&#39;', '"':'&quot;' }[c]));

    function toggle() {
        form.querySelectorAll('[data-promotion-section]').forEach(section => {
            const active = Number(section.dataset.promotionSection) === type();
            section.hidden = !active;
            section.querySelectorAll('input,select,textarea,button').forEach(input => input.disabled = !active);
        });
        preview();
    }

    function reindex() {
        [...rows.querySelectorAll('tr')].forEach((row, index) => row.querySelectorAll('[name]').forEach(input =>
            input.name = input.name.replace(/ProductDiscounts\[\d+\]/, `ProductDiscounts[${index}]`)));
        document.getElementById('product-empty').hidden = rows.children.length > 0;
        preview();
    }

    function addBook(book) {
        if (rows.querySelector(`[data-book-id="${book.bookId}"]`)) return;
        const row = document.createElement('tr'); row.dataset.bookId = book.bookId;
        row.innerHTML = `<td>${esc(book.title)}<input type="hidden" class="book-id" name="ProductDiscounts[0].BookId" value="${book.bookId}"><input type="hidden" class="book-title" name="ProductDiscounts[0].BookTitle" value="${esc(book.title)}"></td><td>${Number(book.sellingPrice).toLocaleString('vi-VN')} đ<input type="hidden" class="book-price" name="ProductDiscounts[0].SellingPrice" value="${Number(book.sellingPrice)}"></td><td><div class="input-group"><input class="form-control product-discount" data-money-input required name="ProductDiscounts[0].DiscountAmount" value="10000"><span class="input-group-text">đ</span></div></td><td><button type="button" class="btn btn-sm btn-outline-danger remove-book">Xóa</button></td>`;
        rows.append(row); window.BookKioskMoneyInput?.enhance(row); reindex();
    }

    const bookPagination = window.CmsPagination.create(searchPaging, {
        async loadPage(query, signal) {
            const params = new URLSearchParams(Object.entries(query).filter(([, value]) => value !== ''));
            const response = await fetch('/Promotions/SearchBooks?' + params, {
                signal,
                headers: { Accept: 'application/json' }
            });
            if (response.redirected || response.status === 401 || response.status === 403)
                throw new Error('Phiên đăng nhập đã hết hạn hoặc bạn không có quyền tìm sách.');
            const result = await response.json();
            if (!response.ok || !result.success)
                throw new Error(result.message || 'Không tải được danh sách sách.');
            return result;
        },
        render(data) {
            modalElement.querySelector('[data-advanced-search-container]')
                ?.dispatchEvent(new CustomEvent('bookkiosk:advanced-search-applied'));
            searchResults.replaceChildren();
            if (!data.items.length) {
                searchResults.className = 'text-muted py-3';
                searchResults.textContent = 'Không tìm thấy sách phù hợp.';
                return;
            }
            searchResults.className = 'list-group';
            for (const book of data.items) {
                const selected = rows.querySelector(`[data-book-id="${book.bookId}"]`) != null;
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'list-group-item list-group-item-action d-flex justify-content-between';
                button.disabled = selected;
                button.append(document.createTextNode(
                    `${book.title} — ${Number(book.sellingPrice).toLocaleString('vi-VN')} đ${selected ? ' — Đã chọn' : ''}`));
                button.addEventListener('click', () => {
                    addBook(book);
                    button.disabled = true;
                    button.textContent += ' — Đã chọn';
                });
                searchResults.append(button);
            }
        },
        loading(active) {
            searchResults.setAttribute('aria-busy', String(active));
            if (active) {
                searchResults.className = 'text-muted py-3';
                searchResults.textContent = 'Đang tải danh sách sách…';
            }
        },
        message(error) {
            searchResults.className = 'text-danger py-3';
            searchResults.textContent = error.message || 'Không tải được danh sách sách.';
        }
    });

    const searchBooks = () => {
        const priceMinInput = document.getElementById('book-search-price-min');
        const priceMaxInput = document.getElementById('book-search-price-max');
        const priceMin = window.BookKioskMoneyInput?.getValue(priceMinInput);
        const priceMax = window.BookKioskMoneyInput?.getValue(priceMaxInput);
        if (priceMin && !priceMin.valid) return priceMinInput.reportValidity();
        if (priceMax && !priceMax.valid) return priceMaxInput.reportValidity();
        const comparison = priceMin?.value != null && priceMax?.value != null
            ? validation?.compareCanonicalIntegers(priceMin.value, priceMax.value)
            : null;
        validation?.setOwnedValidity(priceMaxInput, 'promotion-book-search-range', comparison > 0
            ? 'Giá đến phải lớn hơn hoặc bằng giá từ.'
            : '');
        if (comparison > 0) {
            priceMaxInput.reportValidity();
            priceMaxInput.focus();
            return;
        }
        return bookPagination.reset({
            keyword: document.getElementById('book-search-keyword').value.trim(),
            categoryId: document.getElementById('book-search-category').value,
            areaId: document.getElementById('book-search-area').value,
            sellingPriceMin: priceMin?.value ?? '',
            sellingPriceMax: priceMax?.value ?? '',
            availableOnly: document.getElementById('book-search-available').checked
        });
    };

    function preview() {
        document.getElementById('promotion-preview-name').textContent = form.querySelector('[name="Name"]').value.trim() || 'Tên chương trình';
        const target = document.getElementById('promotion-preview-benefit'); target.replaceChildren();
        if (type() === 1) form.querySelectorAll('[data-promotion-section="1"] tbody tr').forEach((row, index) => {
            const line = document.createElement('div'); line.textContent = `Mức ${index + 1}: từ ${money(row.querySelector('.tier-min')).toLocaleString('vi-VN')} đ, giảm ${money(row.querySelector('.tier-discount')).toLocaleString('vi-VN')} đ`; target.append(line);
        });
        else if (type() === 2) target.textContent = `${rows.children.length} sách đã chọn`;
        else target.textContent = `${form.querySelector('[name="VoucherCode"]').value.trim().toUpperCase() || 'MÃ'} — giảm ${money(form.querySelector('[name="VoucherDiscountAmount"]')).toLocaleString('vi-VN')} đ`;
    }

    function clearMoneyErrors() {
        form.querySelectorAll('[data-money-input]').forEach(input => {
            const ownedMessage = businessMoneyErrors.get(input);
            if (ownedMessage && input.validationMessage === ownedMessage)
                window.BookKioskMoneyInput?.setError(input, '');
            businessMoneyErrors.delete(input);
        });
    }

    function validateBusinessRules(event) {
        clearMoneyErrors();
        let invalid = null;
        const reject = (input, message) => {
            window.BookKioskMoneyInput?.setError(input, message);
            businessMoneyErrors.set(input, message);
            invalid ||= input;
        };
        const rejectField = (input, message) => {
            if (!input) return;
            const visibleInput = validation?.visibleField(input) ?? input;
            validation?.setOwnedFieldValidity(input, 'promotion-form', message);
            const target = form.querySelector(`[data-valmsg-for="${CSS.escape(input.name)}"]`);
            if (target) {
                target.textContent = message;
                target.dataset.clientValidationOwner = message ? 'promotion-form' : '';
            }
            if (message) invalid ||= visibleInput;
        };

        const nameInput = form.querySelector('[name="Name"]');
        const name = nameInput.value.trim();
        rejectField(nameInput, !name ? 'Tên chương trình không được để trống hoặc chỉ chứa khoảng trắng.'
            : nameInput.value.length > 255 ? 'Tên chương trình tối đa 255 ký tự.' : '');

        const startInput = form.querySelector('[name="StartDate"]');
        const endInput = form.querySelector('[name="EndDate"]');
        rejectField(startInput, startInput.value ? '' : 'Vui lòng chọn ngày bắt đầu.');
        rejectField(endInput, !endInput.value ? 'Vui lòng chọn ngày kết thúc.'
            : startInput.value && endInput.value < startInput.value
                ? 'Ngày kết thúc phải sau hoặc cùng ngày bắt đầu.' : '');

        if (type() === 1) {
            const tierRows = [...form.querySelectorAll('[data-promotion-section="1"] tbody tr')];
            const tiers = tierRows.map(row => ({ row, min: money(row.querySelector('.tier-min')), discount: money(row.querySelector('.tier-discount')) }));
            tiers.forEach(({ row, min, discount }) => {
                if (min <= 0) reject(row.querySelector('.tier-min'), 'Đơn tối thiểu phải lớn hơn 0.');
                if (discount <= 0) reject(row.querySelector('.tier-discount'), 'Tiền giảm phải lớn hơn 0.');
                else if (discount >= min) reject(row.querySelector('.tier-discount'), 'Tiền giảm phải nhỏ hơn đơn tối thiểu.');
            });
            for (let index = 1; index < tiers.length; index++) {
                if (tiers[index].min <= tiers[index - 1].min) reject(tiers[index].row.querySelector('.tier-min'), 'Đơn tối thiểu phải tăng dần theo mức.');
                if (tiers[index].discount <= tiers[index - 1].discount) reject(tiers[index].row.querySelector('.tier-discount'), 'Tiền giảm phải tăng dần theo mức.');
            }
        } else if (type() === 2) {
            if (!rows.children.length) {
                const empty = document.getElementById('product-empty');
                empty.hidden = false;
                empty.classList.add('text-danger');
                empty.textContent = 'Vui lòng chọn ít nhất một sách.';
                invalid ||= document.getElementById('open-book-search');
            }
            form.querySelectorAll('.product-discount').forEach(input => {
                if (money(input) <= 0) reject(input, 'Tiền giảm phải lớn hơn 0.');
            });
        } else {
            const codeInput = form.querySelector('[name="VoucherCode"]');
            const code = codeInput.value.trim().toUpperCase();
            rejectField(codeInput, /^[A-Z0-9_-]{4,32}$/.test(code) ? ''
                : 'Mã voucher dài 4–32 ký tự, chỉ gồm A-Z, 0-9, - hoặc _.');
            const minInput = form.querySelector('[name="VoucherMinOrderValue__display"]');
            const discountInput = form.querySelector('[name="VoucherDiscountAmount__display"]');
            const min = money(minInput), discount = money(discountInput);
            if (min <= 0) reject(minInput, 'Đơn tối thiểu phải lớn hơn 0.');
            if (discount <= 0) reject(discountInput, 'Tiền giảm phải lớn hơn 0.');
            else if (discount >= min) reject(discountInput, 'Tiền giảm phải nhỏ hơn đơn tối thiểu.');

            const usageInput = form.querySelector('[name="VoucherUsageLimit"]');
            const memberLimitInput = form.querySelector('[name="VoucherPerMemberLimit"]');
            const memberOnlyInput = form.querySelector('[name="VoucherMemberOnly"]');
            const positiveIntegerOrEmpty = input => input.value === '' || /^\d+$/.test(input.value) && Number(input.value) >= 1;
            rejectField(usageInput, positiveIntegerOrEmpty(usageInput) ? '' : 'Tổng lượt nếu nhập phải là số nguyên từ 1 trở lên.');
            rejectField(memberLimitInput, positiveIntegerOrEmpty(memberLimitInput) ? '' : 'Lượt/thành viên nếu nhập phải là số nguyên từ 1 trở lên.');
            rejectField(memberOnlyInput, memberLimitInput.value !== '' && !memberOnlyInput.checked
                ? 'Giới hạn theo thành viên yêu cầu bật Chỉ dành cho thành viên.' : '');
        }

        if (invalid) {
            event.preventDefault();
            invalid.reportValidity?.();
            invalid.focus();
            invalid.scrollIntoView?.({ behavior: 'smooth', block: 'center' });
        }
    }

    form.querySelectorAll('.promotion-type').forEach(input => input.addEventListener('change', toggle));
    const clearEditedFieldError = event => {
        const input = event.target.closest('input, textarea, select');
        if (input) {
            validation?.setOwnedFieldValidity(input, 'promotion-form', '');
            const visibleInput = validation?.visibleField(input) ?? input;
            if (visibleInput.validationMessage === '') visibleInput.classList.remove('is-invalid');
            const target = input.name ? form.querySelector(`[data-valmsg-for="${CSS.escape(input.name)}"]`) : null;
            if (target?.dataset.clientValidationOwner === 'promotion-form') {
                target.textContent = '';
                delete target.dataset.clientValidationOwner;
            }
        }
        preview();
    };
    form.addEventListener('input', clearEditedFieldError);
    form.addEventListener('change', clearEditedFieldError);
    form.addEventListener('submit', validateBusinessRules);
    rows.addEventListener('click', event => { if (event.target.closest('.remove-book')) { event.target.closest('tr').remove(); reindex(); } });
    document.getElementById('open-book-search').addEventListener('click', () => {
        modal.show();
        searchBooks();
    });
    document.getElementById('book-search-run').addEventListener('click', searchBooks);
    modalElement.addEventListener('hide.bs.modal', () => bookPagination.cancel());
    toggle(); reindex();
})();
