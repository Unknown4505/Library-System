(() => {
    'use strict';

    const selector = '[data-money-input]';
    const formatter = new Intl.NumberFormat('vi-VN', {
        maximumFractionDigits: 0,
        useGrouping: true
    });
    const attached = new WeakSet();

    function isExactInput(input) {
        return input?.dataset?.moneyExact === 'true';
    }

    function groupCanonical(canonical) {
        return canonical.replace(/\B(?=(\d{3})+(?!\d))/g, '.');
    }

    function parse(raw, { nullable = true, exact = false } = {}) {
        const text = String(raw ?? '').trim();
        if (!text) return { valid: nullable, value: null, message: nullable ? '' : 'Vui lòng nhập số tiền.' };
        if (/[-+eE]/.test(text) || /[^\d.,\s]/.test(text))
            return { valid: false, value: null, message: 'Số tiền chỉ được chứa chữ số và dấu phân cách hàng nghìn.' };

        const compact = text.replace(/\s/g, '');
        const plain = /^\d+$/.test(compact);
        const groupedVi = /^\d{1,3}(?:\.\d{3})+$/.test(compact);
        const groupedEn = /^\d{1,3}(?:,\d{3})+$/.test(compact);
        if (!plain && !groupedVi && !groupedEn)
            return { valid: false, value: null, message: 'Định dạng tiền không hợp lệ.' };

        const digits = compact.replace(/[.,]/g, '');
        if (!/^\d{1,18}$/.test(digits))
            return { valid: false, value: null, message: 'Số tiền tối đa 18 chữ số.' };
        const canonical = digits.replace(/^0+(?=\d)/, '') || '0';
        if (exact)
            return { valid: true, value: canonical, canonical, message: '' };

        const value = Number(canonical);
        if (!Number.isSafeInteger(value) || value < 0)
            return { valid: false, value: null, message: 'Số tiền vượt giới hạn cho phép.' };
        return { valid: true, value, canonical, message: '' };
    }

    function setValidity(input, result) {
        input.setCustomValidity(result.valid ? '' : result.message);
        input.dataset.moneyValid = result.valid ? 'true' : 'false';
        if (result.valid && result.value != null) input.dataset.moneyValue = result.canonical;
        else delete input.dataset.moneyValue;
        const canonical = input._moneyCanonicalInput;
        if (canonical) canonical.value = result.valid && result.value != null ? result.canonical : '';
        showInlineError(input, result.valid ? '' : result.message);
    }

    function setError(input, message) {
        input.setCustomValidity(message || '');
        input.dataset.moneyValid = message ? 'false' : 'true';
        showInlineError(input, message || '');
    }

    function errorElement(input) {
        const group = input.closest('.input-group');
        const anchor = group || input;
        let error = anchor.nextElementSibling;
        if (!error?.classList.contains('money-input-error')) {
            error = document.createElement('div');
            error.className = 'text-danger small money-input-error';
            error.setAttribute('role', 'alert');
            anchor.insertAdjacentElement('afterend', error);
        }
        return error;
    }

    function showInlineError(input, message) {
        const error = errorElement(input);
        error.textContent = message || '';
        error.hidden = !message;
        input.classList.toggle('is-invalid', Boolean(message));
    }

    function digitOffset(text, characterOffset) {
        return (text.slice(0, characterOffset).match(/\d/g) || []).length;
    }

    function placeCaretByDigitOffset(input, offset) {
        if (offset <= 0) { input.setSelectionRange?.(0, 0); return; }
        let digits = 0;
        for (let index = 0; index < input.value.length; index++) {
            if (/\d/.test(input.value[index])) digits++;
            if (digits >= offset) { input.setSelectionRange?.(index + 1, index + 1); return; }
        }
        input.setSelectionRange?.(input.value.length, input.value.length);
    }

    function formatInput(input) {
        const result = parse(input.value, { nullable: !input.required, exact: isExactInput(input) });
        setValidity(input, result);
        if (!result.valid || result.value == null) return result;
        const formatted = isExactInput(input) ? groupCanonical(result.canonical) : formatter.format(result.value);
        if (input.value !== formatted) {
            input.value = formatted;
            placeCaretByDigitOffset(input, result.canonical.length);
        }
        return result;
    }

    function setValue(input, value) {
        if (!input) return;
        if (value == null || value === '') {
            input.value = '';
            setValidity(input, parse('', { nullable: !input.required }));
            return;
        }
        const exact = isExactInput(input);
        // Razor renders decimal VND from existing records as "175000.00".
        // Accept only a zero fractional suffix from that source; typing and
        // pasting still go through parse(), which rejects fractional money.
        const source = String(value).trim();
        const normalized = /^\d{1,18}\.00$/.test(source) ? source.slice(0, -3) : source;
        const result = parse(normalized, { nullable: false, exact });
        if (!result.valid) {
            input.value = String(value);
            setValidity(input, result);
            return;
        }
        input.value = exact ? groupCanonical(result.canonical) : formatter.format(result.value);
        setValidity(input, result);
    }

    function getValue(input, { nullable = true, exact = isExactInput(input) } = {}) {
        const result = parse(input?.value, { nullable, exact });
        if (input) setValidity(input, result);
        return result;
    }

    function format(value) {
        if (value == null || value === '') return '';
        const numeric = Number(value);
        return Number.isFinite(numeric) ? formatter.format(numeric) : String(value);
    }

    function formatVnd(value) {
        if (value == null || value === '') return '—';
        const numeric = Number(value);
        return Number.isFinite(numeric) ? `${formatter.format(numeric)} ₫` : '—';
    }

    function attach(input) {
        if (!input || attached.has(input)) return;
        attached.add(input);
        input.type = 'text';
        input.inputMode = 'numeric';
        input.autocomplete = 'off';
        if (input.name && !input.name.endsWith('__display')) {
            const canonical = document.createElement('input');
            canonical.type = 'hidden';
            canonical.name = input.name;
            canonical.dataset.moneyCanonical = 'true';
            input.name = `${input.name}__display`;
            input.insertAdjacentElement('afterend', canonical);
            input._moneyCanonicalInput = canonical;
        }
        input.addEventListener('beforeinput', event => {
            if (event.isComposing || !event.inputType) return;
            const supported = event.inputType === 'insertText'
                || event.inputType === 'deleteContentBackward'
                || event.inputType === 'deleteContentForward';
            if (!supported) return;

            event.preventDefault();
            const current = input.value;
            let digits = current.replace(/\D/g, '');
            let start = digitOffset(current, input.selectionStart ?? current.length);
            let end = digitOffset(current, input.selectionEnd ?? current.length);

            if (event.inputType === 'insertText') {
                if (!/^\d+$/.test(event.data || '')) {
                    showInlineError(input, 'Số tiền chỉ được nhập chữ số.');
                    return;
                }
                digits = digits.slice(0, start) + event.data + digits.slice(end);
                start += event.data.length;
            } else if (start !== end) {
                digits = digits.slice(0, start) + digits.slice(end);
            } else if (event.inputType === 'deleteContentBackward' && start > 0) {
                digits = digits.slice(0, start - 1) + digits.slice(start);
                start--;
            } else if (event.inputType === 'deleteContentForward' && start < digits.length) {
                digits = digits.slice(0, start) + digits.slice(start + 1);
            }

            if (digits.length > 18) {
                showInlineError(input, 'Số tiền tối đa 18 chữ số.');
                return;
            }
            setValue(input, digits);
            placeCaretByDigitOffset(input, start);
            input.dispatchEvent(new Event('input', { bubbles: true }));
        });
        input.addEventListener('input', () => formatInput(input));
        input.addEventListener('blur', () => formatInput(input));
        input.addEventListener('paste', event => {
            const pasted = event.clipboardData?.getData('text') ?? '';
            const result = parse(pasted, { nullable: !input.required, exact: isExactInput(input) });
            event.preventDefault();
            if (!result.valid) {
                input.setCustomValidity(result.message);
                showInlineError(input, result.message);
                input.reportValidity();
                return;
            }
            const current = input.value;
            const currentDigits = current.replace(/\D/g, '');
            const start = digitOffset(current, input.selectionStart ?? current.length);
            const end = digitOffset(current, input.selectionEnd ?? current.length);
            const combined = currentDigits.slice(0, start) + result.canonical + currentDigits.slice(end);
            if (combined.length > 18) {
                showInlineError(input, 'Số tiền tối đa 18 chữ số.');
                return;
            }
            setValue(input, combined);
            placeCaretByDigitOffset(input, start + result.canonical.length);
            input.dispatchEvent(new Event('input', { bubbles: true }));
        });
        setValue(input, input.value);
    }

    function enhance(root = document) {
        if (root.matches?.(selector)) attach(root);
        root.querySelectorAll?.(selector).forEach(attach);
    }

    window.BookKioskMoneyInput = Object.freeze({
        enhance,
        attach,
        parse,
        getValue,
        setValue,
        setError,
        format: value => {
            const result = parse(value, { nullable: true });
            return result.valid && result.value != null ? formatter.format(result.value) : '';
        },
        formatVnd,
        formatExact: value => {
            const result = parse(value, { nullable: true, exact: true });
            return result.valid && result.value != null ? groupCanonical(result.canonical) : '';
        }
    });

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', () => enhance());
    else enhance();

    document.addEventListener('submit', event => {
        const invalid = Array.from(event.target.querySelectorAll?.(selector) ?? [])
            .filter(input => !input.disabled)
            .find(input => !getValue(input, { nullable: !input.required }).valid);
        if (invalid) {
            event.preventDefault();
            invalid.reportValidity();
            invalid.focus();
        }
    }, true);

    new MutationObserver(records => {
        for (const record of records)
            record.addedNodes.forEach(node => { if (node.nodeType === Node.ELEMENT_NODE) enhance(node); });
    }).observe(document.documentElement, { childList: true, subtree: true });
})();
