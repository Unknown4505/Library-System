(() => {
    'use strict';
    const form = document.getElementById('promotion-v8-form');
    if (!form) return;
    const rows = document.getElementById('product-discount-rows');
    const modalElement = document.getElementById('book-search-modal');
    const modal = bootstrap.Modal.getOrCreateInstance(modalElement);
    let page = 1, totalPages = 1, controller, searchVersion = 0;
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

    async function search(targetPage = 1) {
        controller?.abort(); controller = new AbortController();
        const requestVersion = ++searchVersion;
        const keyword = document.getElementById('book-search-keyword').value.trim();
        const params = new URLSearchParams({ keyword, page: String(targetPage), pageSize: '10' });
        const category = document.getElementById('book-search-category').value;
        const area = document.getElementById('book-search-area').value;
        const priceMin = window.BookKioskMoneyInput?.getValue(document.getElementById('book-search-price-min'));
        const priceMax = window.BookKioskMoneyInput?.getValue(document.getElementById('book-search-price-max'));
        if (category) params.set('categoryId', category);
        if (area) params.set('areaId', area);
        if (priceMin?.value != null) params.set('sellingPriceMin', String(priceMin.value));
        if (priceMax?.value != null) params.set('sellingPriceMax', String(priceMax.value));
        params.set('availableOnly', String(document.getElementById('book-search-available').checked));
        let response, result;
        try {
            response = await fetch(`/Promotions/SearchBooks?${params}`, { signal: controller.signal });
            result = await response.json();
        } catch (error) {
            if (error?.name === 'AbortError') return;
            throw error;
        }
        if (requestVersion !== searchVersion) return;
        if (!response.ok || !result.success) throw new Error(result.message || 'Không tải được danh sách sách.');
        page = result.page; totalPages = result.totalPages || 1;
        const region = document.getElementById('book-search-results'); region.replaceChildren();
        for (const book of result.items || []) {
            const button = document.createElement('button'); button.type = 'button'; button.className = 'list-group-item list-group-item-action d-flex justify-content-between';
            button.append(document.createTextNode(`${book.title} — ${Number(book.sellingPrice).toLocaleString('vi-VN')} đ`));
            button.addEventListener('click', () => addBook(book)); region.append(button);
        }
        const paging = document.getElementById('book-search-paging'); paging.replaceChildren();
        for (const [label, target, disabled] of [['Trước', page - 1, page <= 1], [`Trang ${page}/${totalPages}`, page, true], ['Sau', page + 1, page >= totalPages]]) {
            const button = document.createElement('button'); button.type = 'button'; button.className = 'btn btn-sm btn-outline-secondary me-2'; button.textContent = label; button.disabled = disabled;
            if (!disabled) button.addEventListener('click', () => search(target)); paging.append(button);
        }
    }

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
        form.querySelectorAll('[data-money-input]').forEach(input => window.BookKioskMoneyInput?.setError(input, ''));
    }

    function validateBusinessRules(event) {
        clearMoneyErrors();
        let invalid = null;
        const reject = (input, message) => {
            window.BookKioskMoneyInput?.setError(input, message);
            invalid ||= input;
        };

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
            form.querySelectorAll('.product-discount').forEach(input => {
                if (money(input) <= 0) reject(input, 'Tiền giảm phải lớn hơn 0.');
            });
        } else {
            const minInput = form.querySelector('[name="VoucherMinOrderValue__display"]');
            const discountInput = form.querySelector('[name="VoucherDiscountAmount__display"]');
            const min = money(minInput), discount = money(discountInput);
            if (min <= 0) reject(minInput, 'Đơn tối thiểu phải lớn hơn 0.');
            if (discount <= 0) reject(discountInput, 'Tiền giảm phải lớn hơn 0.');
            else if (discount >= min) reject(discountInput, 'Tiền giảm phải nhỏ hơn đơn tối thiểu.');
        }

        if (invalid) {
            event.preventDefault();
            invalid.reportValidity();
            invalid.focus();
            invalid.scrollIntoView({ behavior: 'smooth', block: 'center' });
        }
    }

    form.querySelectorAll('.promotion-type').forEach(input => input.addEventListener('change', toggle));
    form.addEventListener('input', preview);
    form.addEventListener('submit', validateBusinessRules);
    rows.addEventListener('click', event => { if (event.target.closest('.remove-book')) { event.target.closest('tr').remove(); reindex(); } });
    document.getElementById('open-book-search').addEventListener('click', () => { modal.show(); search(1).catch(error => document.getElementById('book-search-results').textContent = error.message); });
    document.getElementById('book-search-run').addEventListener('click', () => search(1).catch(error => document.getElementById('book-search-results').textContent = error.message));
    toggle(); reindex();
})();
