(() => {
    'use strict';
    const forms = document.querySelectorAll('[data-supplier-form]');
    // Match .NET whitespace trimming used by SupplierContactPolicy.
    const outerWhitespace = /^[\u0009-\u000d\u0085\p{Z}]+|[\u0009-\u000d\u0085\p{Z}]+$/gu;
    function errorFor(input) {
        const value = input.value;
        const trimmed = value.replace(outerWhitespace, '');
        if (input.required && !trimmed) return 'Trường này không được để trống hoặc chỉ chứa khoảng trắng.';
        if (input.maxLength > 0 && value.length > input.maxLength) return `Tối đa ${input.maxLength} ký tự.`;
        if (input.type === 'tel') {
            const domestic = trimmed.replace(/^\+84/, '0');
            if (!/^(?:0[35789][0-9]{8}|02[0-9]{9})$/.test(domestic))
                return 'Nhập số di động VN 10 chữ số hoặc số cố định 11 chữ số. Có thể thay số 0 đầu bằng +84.';
        }
        if (input.type === 'email' && trimmed) {
            // SupplierContactPolicy uses EmailAddressAttribute and rejects control characters.
            const at = trimmed.indexOf('@');
            if (at <= 0 || at === trimmed.length - 1 || at !== trimmed.lastIndexOf('@') || /\p{Cc}/u.test(trimmed))
                return 'Email không đúng định dạng; bạn có thể để trống.';
        }
        return '';
    }
    function validate(input) {
        const message = errorFor(input);
        input.classList.toggle('is-invalid', !!message);
        input.setAttribute('aria-invalid', String(!!message));
        const target = document.getElementById(input.getAttribute('aria-describedby').split(' ')[0]);
        if (target) target.textContent = message;
        return !message;
    }
    function resetBusy(form) {
        delete form.dataset.submitting;
        form.removeAttribute('aria-busy');
        form.querySelectorAll('button').forEach(button => button.disabled = false);
        form.querySelector('[data-submit-status]').textContent = '';
    }
    forms.forEach(form => {
        // Native constraints still work without JavaScript; JS provides persistent inline errors.
        form.noValidate = true;
        const fields = form.querySelectorAll('[aria-describedby]');
        fields.forEach(input => input.addEventListener('input', () => validate(input)));
        form.addEventListener('submit', event => {
            if (form.dataset.submitting) { event.preventDefault(); return; }
            let valid = true;
            fields.forEach(input => { if (!validate(input)) valid = false; });
            if (!valid) { event.preventDefault(); form.querySelector('.is-invalid')?.focus(); return; }
            form.dataset.submitting = 'true';
            form.setAttribute('aria-busy', 'true');
            form.querySelectorAll('button').forEach(button => button.disabled = true);
            form.querySelector('[data-submit-status]').textContent = 'Đang lưu nhà cung cấp…';
        });
        const modal = form.closest('.modal');
        modal.addEventListener('hide.bs.modal', event => { if (form.dataset.submitting) event.preventDefault(); });
        modal.addEventListener('shown.bs.modal', () => {
            (form.querySelector('.is-invalid') || form.querySelector('[data-form-error]:not(.d-none)') || fields[0])?.focus();
        });
        if (modal.dataset.reopen === 'true') bootstrap.Modal.getOrCreateInstance(modal).show();
    });
    window.addEventListener('pageshow', () => forms.forEach(resetBusy));

    document.querySelectorAll('[data-supplier-edit]').forEach(button => button.addEventListener('click', () => {
        const form = document.getElementById('editSupplierForm');
        if (!form) return;
        resetBusy(form);
        form.action = button.dataset.url;
        const values = { Name: button.dataset.name, PhoneNumber: button.dataset.phone, ContactName: button.dataset.contact, Email: button.dataset.email, Address: button.dataset.address };
        Object.entries(values).forEach(([name, value]) => {
            const input = form.elements.namedItem(name);
            input.value = value || '';
            input.classList.remove('is-invalid');
            input.setAttribute('aria-invalid', 'false');
        });
        form.querySelectorAll('[data-field-error]').forEach(el => el.textContent = '');
        form.querySelector('[data-form-error]').classList.add('d-none');
        form.querySelector('input[type="checkbox"]').checked = button.dataset.active === 'true';
        bootstrap.Modal.getOrCreateInstance(form.closest('.modal')).show();
    }));
    document.querySelectorAll('[data-supplier-delete]').forEach(button => button.addEventListener('click', () => {
        showConfirmModal(button.dataset.url, `Bạn có chắc chắn muốn vô hiệu hóa nhà cung cấp "${button.dataset.name}" không?`, 'Vô hiệu hóa', 'btn-warning');
    }));
    document.getElementById('supplierSearchInput')?.addEventListener('input', event => {
        const query = event.target.value.toLowerCase().trim();
        let count = 0;
        document.querySelectorAll('.supplier-row').forEach(row => {
            const visible = ['name', 'contact', 'phone', 'email'].some(key => (row.dataset[key] || '').toLowerCase().includes(query));
            row.style.display = visible ? '' : 'none';
            if (visible) count++;
        });
        document.getElementById('supplierCountBadge').textContent = `${count} đối tác`;
    });
})();
