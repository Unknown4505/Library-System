(function () {
    "use strict";

    const ownedMessages = new WeakMap();

    function rawValue(target) {
        const field = typeof target === "string" ? document.getElementById(target) : target;
        return field?.value ?? "";
    }

    function trimmedValue(target) {
        return rawValue(target).trim();
    }

    function normalizeInteger(value, { allowNegative = false } = {}) {
        const text = String(value ?? "").trim();
        const pattern = allowNegative ? /^-?\d+$/ : /^\d+$/;
        if (!pattern.test(text)) return null;

        const negative = text.startsWith("-");
        const digits = (negative ? text.slice(1) : text).replace(/^0+(?=\d)/, "") || "0";
        return negative && digits !== "0" ? `-${digits}` : digits;
    }

    function compareCanonicalIntegers(left, right) {
        const leftValue = normalizeInteger(left, { allowNegative: true });
        const rightValue = normalizeInteger(right, { allowNegative: true });
        if (leftValue == null || rightValue == null) return null;
        if (leftValue === rightValue) return 0;

        const leftNegative = leftValue.startsWith("-");
        const rightNegative = rightValue.startsWith("-");
        if (leftNegative !== rightNegative) return leftNegative ? -1 : 1;

        const leftDigits = leftNegative ? leftValue.slice(1) : leftValue;
        const rightDigits = rightNegative ? rightValue.slice(1) : rightValue;
        let comparison = leftDigits.length === rightDigits.length
            ? (leftDigits < rightDigits ? -1 : 1)
            : (leftDigits.length < rightDigits.length ? -1 : 1);
        return leftNegative ? -comparison : comparison;
    }

    function setOwnedValidity(field, owner, message) {
        if (!field || !owner) return;
        const current = ownedMessages.get(field);
        if (message) {
            field.setCustomValidity(message);
            ownedMessages.set(field, { owner, message });
            return;
        }

        if (current?.owner === owner && field.validationMessage === current.message) {
            field.setCustomValidity("");
            ownedMessages.delete(field);
        }
    }

    function visibleField(field) {
        return field?._flatpickr?.altInput ?? field;
    }

    function setOwnedFieldValidity(field, owner, message) {
        const target = visibleField(field);
        if (!target) return;
        setOwnedValidity(target, owner, message);
        const invalid = Boolean(target.validationMessage);
        target.classList?.toggle?.("is-invalid", invalid);
        if (invalid) target.setAttribute?.("aria-invalid", "true");
        else target.removeAttribute?.("aria-invalid");
    }

    function focusField(field) {
        const target = visibleField(field);
        target?.reportValidity?.();
        target?.focus?.();
        return target ?? null;
    }

    function validateDateRange(from, to, options = {}) {
        if (!from || !to) return true;
        const invalid = Boolean(from.value && to.value && from.value > to.value);
        setOwnedFieldValidity(
            to,
            options.owner ?? "date-range",
            invalid ? options.message ?? "Ngày đến phải sau hoặc cùng ngày bắt đầu." : ""
        );
        return !invalid;
    }

    function validatePassword(rawValue, options = {}) {
        const raw = String(rawValue ?? "");
        const maxUtf8Bytes = options.maxUtf8Bytes ?? null;
        const valid = raw.length >= 8
            && /[A-Z]/.test(raw)
            && /[a-z]/.test(raw)
            && /\d/.test(raw)
            && (!options.disallowControl || !/[\u0000-\u001F\u007F]/.test(raw))
            && (maxUtf8Bytes == null || new TextEncoder().encode(raw).length <= maxUtf8Bytes);
        return {
            valid,
            message: valid ? "" : options.message
                ?? "Mật khẩu cần ít nhất 8 ký tự, có chữ hoa, chữ thường và chữ số."
        };
    }

    function normalizeMemberPhone(value) {
        return String(value ?? "").replace(/\s+/g, "");
    }

    function isMemberPhone(value) {
        return /^(03|05|07|08|09)\d{8}$/.test(normalizeMemberPhone(value));
    }

    function focusFirstInvalid(container) {
        const invalid = Array.from(container?.querySelectorAll?.("input, select, textarea") ?? [])
            .find(field => !field.disabled && !field.hidden && field.willValidate !== false && !field.checkValidity());
        invalid?.reportValidity?.();
        invalid?.focus?.();
        return invalid ?? null;
    }

    window.BookKioskValidation = Object.freeze({
        rawValue,
        trimmedValue,
        normalizeInteger,
        compareCanonicalIntegers,
        setOwnedValidity,
        visibleField,
        setOwnedFieldValidity,
        focusField,
        validateDateRange,
        validatePassword,
        normalizeMemberPhone,
        isMemberPhone,
        focusFirstInvalid
    });
})();
