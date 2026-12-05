(() => {
    'use strict';

    const owner = 'catalog-form';
    document.querySelectorAll('[data-catalog-form]').forEach(form => {
        const name = form.elements.namedItem('Name');
        const description = form.elements.namedItem('Description');

        function show(field, message) {
            if (!field) return true;
            window.BookKioskValidation?.setOwnedValidity(field, owner, message);
            field.classList.toggle('is-invalid', Boolean(message));
            field.setAttribute('aria-invalid', String(Boolean(message)));
            const target = form.querySelector(`[data-field-error="${field.name}"]`);
            if (target) target.textContent = message;
            return !message;
        }

        function validateName() {
            const value = window.BookKioskValidation?.trimmedValue(name) ?? name.value.trim();
            if (!value) return show(name, 'Tên không được để trống hoặc chỉ chứa khoảng trắng.');
            if (name.maxLength > 0 && name.value.length > name.maxLength)
                return show(name, `Tên tối đa ${name.maxLength} ký tự.`);
            return show(name, '');
        }

        function validateDescription() {
            if (!description) return true;
            return show(description, description.maxLength > 0 && description.value.length > description.maxLength
                ? `Mô tả tối đa ${description.maxLength} ký tự.`
                : '');
        }

        name?.addEventListener('input', validateName);
        description?.addEventListener('input', validateDescription);
        form.addEventListener('submit', event => {
            const valid = validateName() && validateDescription();
            if (valid) return;
            event.preventDefault();
            window.BookKioskValidation?.focusFirstInvalid(form);
        });
    });

    const reopen = document.querySelector('[data-catalog-modal][data-reopen="true"]');
    if (reopen) bootstrap.Modal.getOrCreateInstance(reopen).show();
})();
