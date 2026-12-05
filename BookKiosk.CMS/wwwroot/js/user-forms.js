(() => {
    'use strict';

    document.querySelectorAll('[data-user-password-form]').forEach(form => {
        const password = form.querySelector('[data-password]');
        const confirmation = form.querySelector('[data-password-confirmation]');
        if (!password || !confirmation) return;

        function validate() {
            const raw = window.BookKioskValidation?.rawValue(password) ?? password.value;
            const confirmed = window.BookKioskValidation?.rawValue(confirmation) ?? confirmation.value;
            const policy = window.BookKioskValidation?.validatePassword(raw)
                ?? { valid: /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$/.test(raw), message: 'Mật khẩu cần ít nhất 8 ký tự, có chữ hoa, chữ thường và chữ số.' };
            const policyMessage = policy.valid ? '' : policy.message;
            const confirmationMessage = confirmed === raw ? '' : 'Mật khẩu xác nhận không khớp.';
            window.BookKioskValidation?.setOwnedValidity(password, 'user-password', policyMessage);
            window.BookKioskValidation?.setOwnedValidity(confirmation, 'user-password', confirmationMessage);
            password.classList.toggle('is-invalid', Boolean(policyMessage));
            confirmation.classList.toggle('is-invalid', Boolean(confirmationMessage));
            const passwordError = form.querySelector('[data-password-error]');
            const confirmationError = form.querySelector('[data-password-confirmation-error]');
            if (passwordError) passwordError.textContent = policyMessage;
            if (confirmationError) confirmationError.textContent = confirmationMessage;
            return !policyMessage && !confirmationMessage;
        }

        password.addEventListener('input', validate);
        confirmation.addEventListener('input', validate);
        form.addEventListener('submit', event => {
            if (validate()) return;
            event.preventDefault();
            window.BookKioskValidation?.focusFirstInvalid(form);
        });
    });

    const modal = document.querySelector('[data-user-modal][data-reopen="true"]');
    if (modal) bootstrap.Modal.getOrCreateInstance(modal).show();
})();
