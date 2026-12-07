(() => {
    'use strict';

    const root = document.querySelector('[data-hr-page]');
    if (!root) return;
    const accountModal = document.getElementById('employee-account-modal');
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';
    const get = id => document.getElementById(id);
    const noticeTimers = new Map();
    const activeFieldErrors = new WeakMap();
    let activeMutation = null;

    class FieldError extends Error {
        constructor(field, message) { super(message); this.field = field; }
    }

    function set(id, value) {
        const input = get(id);
        if (!input) return;
        if (input.matches('[data-money-input]')) window.BookKioskMoneyInput?.setValue(input, value);
        else input.value = value ?? '';
        window.BookKioskDateTimePicker?.sync(input);
    }

    function value(id) { return get(id)?.value.trim() ?? ''; }

    function clearErrors(container = root) {
        container.querySelectorAll('.is-invalid').forEach(input => {
            input.classList.remove('is-invalid');
            input.removeAttribute('aria-invalid');
        });
        container.querySelectorAll('[data-error-for], [data-account-error-for]').forEach(message => { message.textContent = ''; });
    }

    function rawFieldTarget(field, account = false) {
        const attr = account ? 'data-account-error-for' : 'data-error-for';
        const scope = account ? accountModal : root;
        const message = scope?.querySelector(`[${attr}="${CSS.escape(field)}"]`);
        if (!message) return get(field);
        const wrapper = message.parentElement;
        return wrapper?.querySelector('input, select, textarea') ?? null;
    }

    function fieldTarget(field, account = false) {
        const input = rawFieldTarget(field, account);
        return window.BookKioskValidation?.visibleField(input) ?? input;
    }

    function showFieldErrors(errors, account = false) {
        let first;
        for (const [rawField, messages] of Object.entries(errors ?? {})) {
            const field = rawField ? rawField[0].toLowerCase() + rawField.slice(1) : rawField;
            const attr = account ? 'data-account-error-for' : 'data-error-for';
            const scope = account ? accountModal : root;
            const message = scope?.querySelector(`[${attr}="${CSS.escape(field)}"]`);
            const rawInput = rawFieldTarget(field, account);
            const input = fieldTarget(field, account);
            if (!input) continue;
            let display = message;
            if (!display) {
                display = document.createElement('span');
                display.className = 'invalid-feedback';
                if (account) display.dataset.accountErrorFor = field;
                else display.dataset.errorFor = field;
                input.insertAdjacentElement('afterend', display);
            }
            const text = Array.isArray(messages) ? messages[0] : String(messages);
            display.textContent = text;
            input.classList.add('is-invalid');
            input.setAttribute('aria-invalid', 'true');
            const state = { input, rawInput, display, text };
            activeFieldErrors.set(input, state);
            if (rawInput && rawInput !== input) activeFieldErrors.set(rawInput, state);
            first ??= input;
        }
        first?.focus();
        return first;
    }

    function notice(targetId, text, error = false, timeout = 5000) {
        const target = get(targetId);
        if (!target) return;
        clearTimeout(noticeTimers.get(targetId));
        target.textContent = text;
        target.hidden = !text;
        target.className = `alert ${error ? 'alert-danger' : 'alert-success'}`;
        if (text && !error && timeout > 0)
            noticeTimers.set(targetId, setTimeout(() => { target.hidden = true; noticeTimers.delete(targetId); }, timeout));
    }

    async function request(url, options = {}) {
        const init = { cache: 'no-store', headers: { Accept: 'application/json' }, signal: options.signal };
        if (options.payload !== undefined) {
            init.method = 'POST';
            init.headers['Content-Type'] = 'application/json';
            init.headers.RequestVerificationToken = token;
            init.body = JSON.stringify(options.payload);
        }
        const response = await fetch(url, init);
        if (response.redirected && new URL(response.url).pathname.startsWith('/Account/'))
            throw new Error('Phiên đăng nhập đã hết hạn hoặc bạn không có quyền.');
        const result = await response.json().catch(() => null);
        if (!response.ok || result?.data == null) {
            const error = new Error(result?.message || 'Máy chủ không trả dữ liệu hợp lệ. Hãy tải lại trước khi thử lại.');
            error.status = response.status;
            error.fieldErrors = result?.fieldErrors ?? {};
            throw error;
        }
        return result.data;
    }

    async function lookupAll(url, query = {}, options = {}) {
        const pageSize = 10;
        const records = [];
        const seen = new Set();
        let page = 1;
        let totalPages = 1;
        do {
            const params = new URLSearchParams({ ...query, page, pageSize });
            [...params.entries()].forEach(([key, item]) => {
                if (item == null || item === '') params.delete(key);
            });
            const data = await request(`${url}?${params}`, { signal: options.signal });
            const expectedPages = Math.ceil(Number(data?.totalCount) / pageSize);
            if (!Array.isArray(data?.items) || data.page !== page || data.pageSize !== pageSize ||
                !Number.isSafeInteger(data.totalCount) || data.totalCount < 0 ||
                !Number.isSafeInteger(data.totalPages) || data.totalPages !== expectedPages ||
                data.items.length !== Math.max(0, Math.min(pageSize, data.totalCount - (page - 1) * pageSize)))
                throw new Error('API nhân viên không trả metadata lookup hợp lệ.');
            for (const record of data.items) {
                const key = Number(record.employeeId ?? record.userId);
                if (!Number.isSafeInteger(key) || key <= 0 || seen.has(key)) continue;
                seen.add(key);
                records.push(record);
            }
            totalPages = data.totalPages;
            page++;
        } while (page <= totalPages);
        return records;
    }

    async function run(action, options = {}) {
        const target = options.button;
        if (target?.disabled || (options.mutation && activeMutation)) return;
        const mutation = options.mutation ? Symbol('hr-mutation') : null;
        if (mutation) activeMutation = mutation;
        if (target) target.disabled = true;
        options.setBusy?.(true);
        root.setAttribute('aria-busy', 'true');
        try { return await action(); }
        catch (error) {
            if (error?.name === 'AbortError') return;
            const errors = error instanceof FieldError ? { [error.field]: [error.message] } : error.fieldErrors;
            const focused = showFieldErrors(errors, options.account);
            notice(options.statusId ?? 'hr-form-status', error.message || 'Không thể hoàn tất thao tác.', true, 0);
            if (!focused) get(options.statusId ?? 'hr-form-status')?.focus();
        } finally {
            if (mutation && activeMutation === mutation) activeMutation = null;
            try {
                options.setBusy?.(false);
                if (target) target.disabled = options.isDisabled?.() ?? false;
            } finally {
                root.removeAttribute('aria-busy');
            }
        }
    }

    function table(target, headings, rows, cells, action, actionText = 'Xem / sửa', actionPresentation = null) {
        target.replaceChildren();
        if (!rows.length) { target.textContent = 'Không có mục phù hợp.'; return; }
        const region = document.createElement('div');
        region.className = 'table-responsive hr-list-scroll cms-table-region';
        region.tabIndex = 0;
        region.setAttribute('role', 'region');
        region.setAttribute('aria-label', 'Bảng dữ liệu nhân sự');
        const view = document.createElement('table');
        view.className = 'table table-sm align-middle mb-0';
        const head = view.createTHead().insertRow();
        [...headings, 'Thao tác'].forEach(title => { const th = document.createElement('th'); th.scope = 'col'; th.textContent = title; head.append(th); });
        const body = view.createTBody();
        rows.forEach(record => {
            const row = body.insertRow();
            cells(record).forEach(cell => { row.insertCell().textContent = cell ?? '—'; });
            const button = document.createElement('button');
            button.type = 'button';
            const text = typeof actionText === 'function' ? actionText(record) : actionText;
            const presentation = typeof actionPresentation === 'function'
                ? actionPresentation(record)
                : actionPresentation;
            button.className = presentation?.className ?? 'btn btn-sm btn-outline-primary';
            if (presentation?.icon) {
                button.classList.add('hr-action-icon');
                button.title = presentation.title ?? text;
                button.setAttribute('aria-label', presentation.ariaLabel ?? presentation.title ?? text);
                const icon = document.createElement('i');
                icon.className = presentation.icon;
                icon.setAttribute('aria-hidden', 'true');
                button.append(icon);
            } else {
                button.textContent = text;
            }
            button.addEventListener('click', () => action(record, button));
            row.insertCell().append(button);
        });
        region.append(view);
        target.append(region);
    }

    function clearChangedFieldError(event) {
        const changed = event.target.closest('input, select, textarea');
        const state = changed ? activeFieldErrors.get(changed) : null;
        if (!state) return;
        state.input.classList.remove('is-invalid');
        state.input.removeAttribute('aria-invalid');
        if (state.display.textContent === state.text) state.display.textContent = '';
        activeFieldErrors.delete(state.input);
        if (state.rawInput) activeFieldErrors.delete(state.rawInput);
    }

    root.addEventListener('input', clearChangedFieldError);
    accountModal?.addEventListener('input', clearChangedFieldError);

    window.BookKioskHR = { root, get, set, value, request, lookupAll, run, table, notice, clearErrors, showFieldErrors, FieldError };
})();
