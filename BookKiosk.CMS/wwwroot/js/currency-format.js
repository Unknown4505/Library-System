// Display values use vi-VN; transport values are invariant decimal strings.
(() => {
    'use strict';
    const selector = 'input[data-currency="vnd"]';
    const bound = new WeakSet();
    const displayed = new WeakMap();
    const forms = new WeakSet();
    const decimalMax = '79228162514264337593543950335';

    function canonical(value) {
        let text = String(value ?? '').trim();
        if (!text) return '';
        if (typeof value === 'number') {
            if (!Number.isFinite(value)) return null;
            // Expand scientific notation without rounding small fractional amounts.
            const scientific = /^(-?)(\d+)(?:\.(\d+))?e([+-]?\d+)$/i.exec(text);
            if (scientific) {
                const digits = scientific[2] + (scientific[3] || '');
                const point = scientific[2].length + Number(scientific[4]);
                text = scientific[1] + (point <= 0 ? '0.' + '0'.repeat(-point) + digits :
                    point >= digits.length ? digits + '0'.repeat(point - digits.length) :
                        digits.slice(0, point) + '.' + digits.slice(point));
            }
        }
        if (!/^-?\d+(?:\.\d+)?$/.test(text)) return null;
        const negative = text.startsWith('-');
        const [integer, fraction] = text.replace(/^-/, '').split('.');
        const digits = integer.replace(/^0+(?=\d)/, '');
        return (negative && /[1-9]/.test(digits + (fraction || '')) ? '-' : '') + digits + (fraction != null ? '.' + fraction : '');
    }

    function parseVnd(value) {
        const text = String(value ?? '').trim();
        if (!text) return '';
        if (!/^-?(?:\d+|\d{1,3}(?:\.\d{3})+)(?:,\d+)?$/.test(text)) return null;
        return canonical(text.replace(/\./g, '').replace(',', '.'));
    }

    function grouped(raw) {
        const [integer, fraction] = raw.split('.');
        return integer.replace(/\B(?=(\d{3})+(?!\d))/g, '.') + (fraction != null ? ',' + fraction : '');
    }

    function formatVndInput(value) {
        const raw = parseVnd(value);
        return raw == null ? String(value ?? '') : grouped(raw);
    }

    function formatVnd(value) {
        const raw = canonical(value);
        if (raw == null || raw === '') return '—';
        // Trim insignificant fractional zeroes only; never round the amount.
        return grouped(raw.includes('.') ? raw.replace(/0+$/, '').replace(/\.$/, '') : raw) + ' ₫';
    }

    function compare(a, b) {
        const parts = value => {
            const negative = value.startsWith('-');
            const [integer, fraction = ''] = value.replace(/^-/, '').split('.');
            return { negative, integer, fraction };
        };
        const left = parts(a), right = parts(b);
        const scale = Math.max(left.fraction.length, right.fraction.length);
        const number = x => BigInt(x.integer + x.fraction.padEnd(scale, '0')) * (x.negative ? -1n : 1n);
        const x = number(left), y = number(right);
        return x < y ? -1 : x > y ? 1 : 0;
    }

    function errorFor(input, raw) {
        if (raw === '') return input.required ? 'Vui lòng nhập số tiền.' : '';
        if (raw == null) return 'Nhập số tiền hợp lệ, dùng dấu chấm phân cách hàng nghìn và dấu phẩy cho phần thập phân.';
        if (raw.startsWith('-') && input.dataset.currencyNegative !== 'true') return 'Số tiền không được âm.';
        const fraction = raw.split('.')[1] || '';
        const scale = Number(input.dataset.currencyScale ?? 28);
        if (fraction.length > scale) return scale === 0 ? 'Vui lòng nhập số tiền VNĐ nguyên.' : `Số tiền chỉ được có tối đa ${scale} chữ số thập phân.`;
        const min = canonical(input.getAttribute('min'));
        const max = canonical(input.getAttribute('max')) || decimalMax;
        if (min && compare(raw, min) < 0) return `Số tiền phải từ ${formatVnd(min)}.`;
        if (compare(raw, max) > 0 || compare(raw, '-' + decimalMax) < 0) return 'Số tiền vượt giới hạn cho phép.';
        return '';
    }

    function validate(input) {
        const raw = parseVnd(input.value);
        const error = errorFor(input, raw);
        input.setCustomValidity(error);
        if (error) input.setAttribute('aria-invalid', 'true');
        else input.removeAttribute('aria-invalid');
        return error ? null : raw;
    }

    function rawValue(input) {
        if (!input) return '';
        bindCurrencyInput(input);
        return validate(input);
    }

    function setValue(input, value) {
        if (!input) return;
        let raw = canonical(value);
        if (raw && input.dataset.currencyScale === '0') raw = raw.replace(/\.0+$/, '');
        input.value = raw == null ? String(value ?? '') : grouped(raw);
        displayed.set(input, input.value);
        if (bound.has(input)) validate(input);
        else bindCurrencyInput(input, true);
    }

    function reformat(input, event) {
        const original = input.value;
        const previous = displayed.get(input) || '';
        const editingDigits = event?.inputType?.startsWith('delete') ||
            (event?.inputType === 'insertText' && /^\d+$/.test(event.data || ''));
        // Existing separators move while typing/deleting digits. Pasted malformed
        // grouping is still rejected instead of silently changing its amount.
        const candidate = editingDigits && previous.includes('.') && parseVnd(previous) != null
            ? original.replace(/\./g, '') : original;
        const caret = input.selectionStart;
        const tokens = text => (text.match(/[\d,-]/g) || []).length;
        const prefix = caret == null ? 0 : tokens(original.slice(0, caret));
        // A trailing comma is an unfinished decimal; preserve it while typing.
        const trailingComma = candidate.endsWith(',') && parseVnd(candidate.slice(0, -1)) != null;
        input.value = trailingComma ? formatVndInput(candidate.slice(0, -1)) + ',' : formatVndInput(candidate);
        if (caret != null && input.value !== original) {
            const target = Math.max(0, prefix - Math.max(0, tokens(original) - tokens(input.value)));
            let position = 0, seen = 0;
            while (position < input.value.length && seen < target) {
                if (/[\d,-]/.test(input.value[position])) seen++;
                position++;
            }
            input.setSelectionRange(position, position);
        }
        displayed.set(input, input.value);
        validate(input);
    }

    function bindCurrencyInput(input, alreadyFormatted = false) {
        if (!input?.matches(selector) || bound.has(input)) return;
        bound.add(input);
        input.type = 'text';
        input.inputMode = input.dataset.currencyScale === '0' ? 'numeric' : 'decimal';
        if (!alreadyFormatted) {
            let raw = canonical(input.value) ?? parseVnd(input.value);
            if (raw && input.dataset.currencyScale === '0') raw = raw.replace(/\.0+$/, '');
            if (raw != null) input.value = grouped(raw);
        }
        displayed.set(input, input.value);
        validate(input);
        input.addEventListener('input', event => reformat(input, event));
        input.addEventListener('blur', () => reformat(input));
        input.addEventListener('beforeinput', event => {
            const at = input.selectionStart;
            if (at == null || at !== input.selectionEnd) return;
            const backward = event.inputType === 'deleteContentBackward' && input.value[at - 1] === '.';
            const forward = event.inputType === 'deleteContentForward' && input.value[at] === '.';
            if (!backward && !forward) return;
            event.preventDefault();
            const start = backward ? at - 2 : at;
            input.value = input.value.slice(0, start) + input.value.slice(start + 2);
            input.setSelectionRange(start, start);
            input.dispatchEvent(new Event('input', { bubbles: true }));
        });
        const form = input.form;
        if (form && !forms.has(form)) {
            forms.add(form);
            form.addEventListener('formdata', event => {
                for (const field of form.querySelectorAll(selector)) {
                    if (field.disabled || !field.name) continue;
                    const raw = rawValue(field);
                    // Invalid input stays invalid for MVC binding; never turn it into 0/null.
                    event.formData.set(field.name, raw == null ? field.value : raw);
                }
            });
            form.addEventListener('submit', event => {
                for (const field of form.querySelectorAll(selector)) {
                    if (!field.disabled && rawValue(field) == null) {
                        event.preventDefault();
                        field.reportValidity();
                        break;
                    }
                }
            });
        }
    }

    function scan(root = document) {
        if (root.matches?.(selector)) bindCurrencyInput(root);
        root.querySelectorAll?.(selector).forEach(input => bindCurrencyInput(input));
    }

    function installValidation() {
        const validator = window.jQuery?.validator;
        if (!validator) return;
        for (const rule of ['number', 'min', 'max', 'range']) {
            const original = validator.methods[rule];
            validator.methods[rule] = function (value, element, parameter) {
                if (!element.matches(selector)) return original.call(this, value, element, parameter);
                if (this.optional(element)) return true;
                const raw = rawValue(element);
                if (raw == null || raw === '') return false;
                if (rule === 'number') return true;
                const minimum = canonical(rule === 'range' ? parameter[0] : parameter) || '-' + decimalMax;
                const maximum = canonical(rule === 'range' ? parameter[1] : parameter) || decimalMax;
                return rule === 'min' ? compare(raw, minimum) >= 0 : rule === 'max' ? compare(raw, maximum) <= 0 :
                    compare(raw, minimum) >= 0 && compare(raw, maximum) <= 0;
            };
        }
    }

    window.CmsCurrency = { formatVnd, formatVndInput, parseVnd, bindCurrencyInput, rawValue, setValue, scan };
    document.addEventListener('DOMContentLoaded', () => {
        scan();
        installValidation();
        new MutationObserver(records => records.forEach(record => record.addedNodes.forEach(node => {
            if (node.nodeType === 1) scan(node);
        }))).observe(document.body, { childList: true, subtree: true });
    });
})();
