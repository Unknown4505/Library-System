(() => {
    'use strict';

    const root = document.querySelector('[data-mini-hr-page]');
    const resource = root.dataset.miniHrPage;
    const admin = root.dataset.miniHrAdmin !== 'false';
    const get = id => document.getElementById(id);
    const set = (id, value) => {
        const input = get(id);
        if (input.matches('[data-money-input]')) window.BookKioskMoneyInput?.setValue(input, value);
        else input.value = value ?? '';
        window.BookKioskDateTimePicker?.sync(input);
    };
    const value = id => get(id).value.trim();
    const on = (id, handler) => get(id)?.addEventListener('click', event => {
        const button = event.currentTarget;
        return run(() => handler(button));
    });
    const list = get('mini-hr-list');
    const editor = get('mini-hr-editor');
    const status = get('mini-hr-feedback');
    const cancel = get('mini-hr-cancel');
    const token = root.querySelector('input[name="__RequestVerificationToken"]').value;
    const types = ['Toàn thời gian', 'Bán thời gian'];
    const shiftStatuses = ['Đang mở', 'Đã chốt', 'Đã hủy'];
    const salaryStatuses = ['Nháp', 'Đã trả'];
    let selected, busy = false, mustReload = false, salaryDetailReady = false;
    let snapshot = [];
    let markedField, editorOpener;
    let shiftMode = 'read', legacyWorkedHours = null;

    const showEditor = () => { editor.hidden = false; editor.scrollIntoView({ block: 'start', behavior: 'smooth' }); };
    const hideEditor = () => { editor.hidden = true; };

    class FieldError extends Error {
        constructor(fieldId, message) {
            super(message);
            this.fieldId = fieldId;
        }
    }

    function clearFieldError() {
        if (!markedField) return;
        markedField.removeAttribute('aria-invalid');
        const descriptions = (markedField.getAttribute('aria-describedby') ?? '').split(/\s+/)
            .filter(id => id && id !== status.id);
        if (descriptions.length) markedField.setAttribute('aria-describedby', descriptions.join(' '));
        else markedField.removeAttribute('aria-describedby');
        markedField = null;
    }

    function showError(error) {
        feedback(error.message || 'Không thể tải dữ liệu nhân sự.', true);
        const input = error instanceof FieldError ? get(error.fieldId) : null;
        if (input && !input.matches(':disabled') && input.getClientRects().length &&
            getComputedStyle(input).visibility === 'visible') {
            markedField = input;
            input.setAttribute('aria-invalid', 'true');
            const descriptions = new Set((input.getAttribute('aria-describedby') ?? '').split(/\s+/).filter(Boolean));
            descriptions.add(status.id);
            input.setAttribute('aria-describedby', [...descriptions].join(' '));
            input.focus();
        } else {
            status.focus();
        }
    }

    function cancelEdit(resetEditor) {
        if (resource === 'shifts' && dirtyAssignments &&
            !window.confirm('Có thay đổi phân công chưa lưu. Đóng và bỏ các thay đổi này?')) return;
        resetEditor(selected);
        if (resource === 'salary' && mustReload) {
            salaryDetailReady = false;
            get('salary-pay').disabled = true;
        }
        hideEditor();
        feedback('');
        const opener = editorOpener?.isConnected ? editorOpener :
            Array.from(list.querySelectorAll('[data-edit-record]')).find(button =>
                button.dataset.editRecord === editorOpener?.dataset.editRecord);
        (opener ?? get('mini-hr-new')).focus();
        editorOpener = null;
    }

    function feedback(text, error = false) {
        status.textContent = text;
        status.className = error ? 'alert alert-danger' : 'small text-muted mb-3';
    }

    async function run(action) {
        if (busy) return;
        busy = true;
        clearFieldError();
        if (cancel) cancel.disabled = true;
        root.setAttribute('aria-busy', 'true');
        try { await action(); }
        catch (error) {
            root.removeAttribute('aria-busy');
            showError(error);
        }
        finally {
            busy = false;
            if (cancel) cancel.disabled = false;
            root.removeAttribute('aria-busy');
            if (resource === 'shifts') updateShiftActions();
        }
    }

    async function request(url, payload, signal) {
        const write = payload !== undefined;
        const response = await fetch(url, write ? {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', RequestVerificationToken: token },
            body: JSON.stringify(payload)
        } : { headers: { Accept: 'application/json' }, cache: 'no-store', signal });
        if (response.redirected && new URL(response.url).pathname.startsWith('/Account/'))
            throw new Error('Phiên đăng nhập đã hết hạn hoặc bạn không có quyền.');
        const result = await response.json().catch(() => null);
        if (!response.ok || result?.data == null) {
            const error = new Error(result?.message || 'API nhân sự không trả dữ liệu hợp lệ. Hãy tải lại dữ liệu để kiểm tra.');
            error.status = response.status;
            throw error;
        }
        return result.data;
    }

    const read = (name, query = {}, id = '', signal) => {
        const params = new URLSearchParams(Object.entries(query).filter(([, item]) => item !== '' && item != null));
        return request('/MiniHr/Data/' + name + (id ? '/' + id : '') + (params.size ? '?' + params : ''), undefined, signal);
    };

    async function write(operation, id, payload) {
        if (mustReload) throw new Error('Hãy áp dụng lại bộ lọc để tải dữ liệu mới trước khi gửi thao tác khác.');
        feedback('Đang gửi yêu cầu…');
        try {
            return await request('/MiniHr/Write/' + resource + '/' + operation + (id ? '/' + id : ''), payload);
        } catch (error) {
            // Avoid blind resubmission after conflicts, a timeout or an invalid response.
            mustReload = error.status !== 400;
            throw error;
        }
    }

    const index = (choices, text) => (choices.indexOf(text) + 1) || '';
    const name = (choices, key) => choices[key - 1] ?? 'Không xác định';
    const optional = id => value(id) || null;
    const int = id => {
        const raw = value(id);
        if (!raw) return null;
        const n = Number(raw);
        if (!Number.isInteger(n) || n < 1 || n > 2147483647) throw new FieldError(id, 'Nhập một số nguyên dương hợp lệ.');
        return n;
    };
    const money = (id, empty = null) => {
        const input = get(id);
        const result = window.BookKioskMoneyInput?.getValue(input, { nullable: empty == null });
        if (!result?.valid) throw new FieldError(id, result?.message || 'Số tiền không hợp lệ.');
        if (result.value == null) return empty;
        return result.value;
    };
    const vnd = amount => amount == null ? '—' :
        new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 0 }).format(Number(amount)) + ' đ';
    const displayDate = raw => {
        const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(raw ?? '');
        return match ? [match[3], match[2], match[1]].join('/') : (raw ?? '—');
    };
    const displayTime = raw => (raw ?? '').slice(0, 5) || '—';
    const filterPeriod = () => {
        const month = value('salary-month'), year = value('salary-year');
        if (month && (!/^\d+$/.test(month) || Number(month) < 1 || Number(month) > 12))
            throw new FieldError('salary-month', 'Tháng phải từ 1 đến 12.');
        if (year && (!/^\d+$/.test(year) || Number(year) < 2000 || Number(year) > 2100))
            throw new FieldError('salary-year', 'Năm phải từ 2000 đến 2100.');
        return { payMonth: month, payYear: year };
    };

    function table(target, headings, rows, cells, action, actionText = () => 'Xem / sửa') {
        target.replaceChildren();
        if (!rows.length) { target.textContent = 'Không có mục phù hợp.'; return; }
        const region = document.createElement('div');
        region.className = 'table-responsive';
        region.tabIndex = 0;
        region.setAttribute('role', 'region');
        region.setAttribute('aria-label', 'Danh sách ' + headings[0].toLowerCase());
        const view = document.createElement('table');
        view.className = 'table table-sm align-middle mb-0';
        const head = view.createTHead().insertRow();
        for (const title of [...headings, 'Thao tác']) {
            const th = document.createElement('th');
            th.scope = 'col';
            th.textContent = title;
            head.append(th);
        }
        const body = view.createTBody();
        for (const record of rows) {
            const row = body.insertRow();
            for (const cell of cells(record)) row.insertCell().textContent = cell ?? '—';
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn btn-sm btn-outline-primary';
            button.textContent = actionText(record);
            if (target === list && cancel) button.dataset.editRecord = String(record.salaryPaymentId ?? record.employeeId ?? record.workShiftId);
            button.addEventListener('click', () => run(() => action(record, button)));
            row.insertCell().append(button);
        }
        region.append(view);
        target.append(region);
    }

    async function employeeOptions(onlyActive, keyword = '') {
        const records = [];
        let cursor = 1, result;
        do {
            result = await read('employee-options', { keyword, isActive: onlyActive ? true : '', page: cursor++, pageSize: 100 });
            if (!Array.isArray(result.items)) throw new Error('API nhân viên không trả danh sách hợp lệ.');
            records.push(...result.items);
        } while (result.hasNextPage);
        return records;
    }

    function options(id, title, employees, retained = []) {
        const all = new Map();
        for (const item of retained) {
            const employeeId = Number(item.employeeId);
            if (Number.isInteger(employeeId) && employeeId > 0)
                all.set(employeeId, { label: [item.employeeCode, item.employeeName].filter(Boolean).join(' — ') || ('#' + employeeId), enabled: false });
        }
        for (const item of employees) {
            const employeeId = Number(item.employeeId);
            if (!Number.isInteger(employeeId) || employeeId < 1)
                throw new Error('API nhân viên trả dữ liệu thiếu EmployeeId hợp lệ. Hãy tải lại trang hoặc kiểm tra Backend.');
            all.set(employeeId, {
                label: [item.employeeCode, item.fullName].filter(Boolean).join(' — ') || ('#' + employeeId),
                enabled: true
            });
        }
        const select = get(id);
        select.replaceChildren(new Option(title, ''));
        for (const [employeeId, item] of all) {
            const option = document.createElement('option');
            option.value = String(employeeId);
            option.textContent = item.label;
            option.disabled = !item.enabled;
            select.append(option);
        }
    }

    function toggleRate() {
        const monthly = value('employee-form-type') === types[0];
        const hourly = value('employee-form-type') === types[1];
        get('employee-base-rate').closest('.col-12').hidden = !monthly;
        get('employee-hourly-rate').closest('.col-12').hidden = !hourly;
        get('employee-base-rate').disabled = !monthly;
        get('employee-hourly-rate').disabled = !hourly;
        if (monthly) window.BookKioskMoneyInput?.setValue(get('employee-hourly-rate'), null);
        if (hourly) window.BookKioskMoneyInput?.setValue(get('employee-base-rate'), null);
    }

    function editEmployee(item = null) {
        feedback('');
        selected = item;
        for (const [field, prop] of Object.entries({
            code: 'employeeCode', name: 'fullName', account: 'userId', position: 'position', phone: 'phoneNumber',
            email: 'email', 'base-rate': 'currentBaseSalary', 'hourly-rate': 'hourlyRate'
        })) set('employee-' + field, item?.[prop]);
        set('employee-hire-date', item?.hireDate?.slice(0, 10));
        set('employee-form-type', name(types, item?.employmentType));
        get('employee-disable').disabled = !item;
        get('employee-disable').textContent = item?.isActive === false ? 'Kích hoạt lại' : 'Vô hiệu hóa';
        toggleRate();
        get('employee-editor-title').textContent = item ? 'Chỉnh sửa nhân viên' : 'Thêm nhân viên';
        showEditor();
    }

    function employees() {
        get('employee-form-type').addEventListener('change', toggleRate);
        on('mini-hr-new', button => { editorOpener = button; editEmployee(); });
        on('mini-hr-cancel', () => cancelEdit(editEmployee));
        on('employee-save', async () => {
            const employmentType = index(types, value('employee-form-type'));
            const employeeCode = value('employee-code'), fullName = value('employee-name'), position = value('employee-position');
            if (!employeeCode || employeeCode.length > 50)
                throw new FieldError('employee-code', 'Nhập mã nhân viên, tối đa 50 ký tự.');
            if (!fullName || fullName.length > 255)
                throw new FieldError('employee-name', 'Nhập họ tên, tối đa 255 ký tự.');
            const userId = int('employee-account');
            if (!position) throw new FieldError('employee-position', 'Nhập chức vụ.');
            if (!get('employee-email').checkValidity()) throw new FieldError('employee-email', 'Nhập email đúng định dạng.');
            if (!employmentType) throw new FieldError('employee-form-type', 'Chọn loại làm việc.');
            const hireDate = optional('employee-hire-date');
            const item = await write(selected ? 'edit' : 'create', selected?.employeeId, {
                employeeCode, fullName, position, employmentType, userId,
                email: optional('employee-email'), phoneNumber: optional('employee-phone'),
                hireDate: hireDate ? hireDate + 'T00:00:00' : null,
                currentBaseSalary: employmentType === 1 ? money('employee-base-rate') : null,
                hourlyRate: employmentType === 2 ? money('employee-hourly-rate') : null
            });
            editEmployee(item);
            if (!await load()) return;
            feedback('Đã lưu hồ sơ nhân viên.');
        });
        on('employee-disable', async () => {
            if (!selected) return;
            const isActive = !selected.isActive;
            if (!window.confirm((isActive ? 'Kích hoạt lại ' : 'Vô hiệu hóa ') + selected.fullName + '?')) return;
            const item = await write('status', selected.employeeId, { isActive });
            editEmployee(item);
            if (!await load()) return;
            feedback('Đã cập nhật trạng thái nhân viên.');
        });
        get('employee-disable').disabled = true;
        toggleRate();
    }

    let assignments = [], dirtyAssignments = false, kiosksReady = false;
    let kiosks = new Map();
    const kioskStatuses = ['Trực tuyến', 'Ngoại tuyến', 'Lỗi'];

    function showKioskOptions(assignment = null) {
        const select = get('shift-kiosk');
        select.replaceChildren(new Option('Không phân công Kiosk', ''),
            ...Array.from(kiosks, ([id, label]) => new Option(label, id)));
        const id = assignment?.assignedKioskId;
        if (id != null && !kiosks.has(id)) {
            const option = new Option((assignment.assignedKioskName || '#' + id) +
                (kiosksReady ? ' (không còn trong danh sách)' : ' (đã lưu)'), id);
            option.disabled = true;
            select.append(option);
        }
        set('shift-kiosk', id);
    }

    async function loadKiosks() {
        const status = get('shift-kiosk-status');
        const retry = get('shift-kiosk-retry');
        status.textContent = 'Đang tải danh sách Kiosk…';
        retry.hidden = true;
        kiosksReady = false;
        updateShiftActions();
        try {
            const records = await read('kiosks');
            if (!Array.isArray(records) || records.some(item =>
                !Number.isInteger(item?.kioskId) || item.kioskId < 1 || typeof item.kioskName !== 'string'))
                throw new Error('Danh sách Kiosk không hợp lệ.');
            kiosks = new Map(records.map(item => [item.kioskId,
                [item.kioskName, item.areaName, kioskStatuses[item.status - 1]].filter(Boolean).join(' · ')]));
            kiosksReady = true;
            showKioskOptions();
            status.textContent = kiosks.size ? '' : 'Chưa có Kiosk. Bạn vẫn có thể phân công nhân viên mà không chọn máy.';
        } catch (error) {
            status.textContent = 'Không tải được danh sách Kiosk. Mở lại ca để thử lại. ' + error.message;
            retry.hidden = false;
        } finally {
            updateShiftActions();
        }
    }

    const timeSeconds = time => {
        const parts = time?.match(/^([01]\d|2[0-3]):([0-5]\d)(?::([0-5]\d(?:\.\d{1,7})?))?$/);
        return parts ? Number(parts[1]) * 3600 + Number(parts[2]) * 60 + Number(parts[3] ?? 0) : NaN;
    };

    function durationSeconds(shift) {
        const start = timeSeconds(shift?.startTime), end = timeSeconds(shift?.endTime);
        if (!Number.isFinite(start) || !Number.isFinite(end) || start === end)
            throw new Error('Không xác định được thời lượng ca. Hãy tải lại ca trước khi lưu phân công.');
        return end - start + (end < start ? 86400 : 0);
    }

    function validateWorkedHours(hours, shift, fieldId) {
        if (hours === null) return;
        const hoursError = message => fieldId ? new FieldError(fieldId, message) : new Error(message);
        // A hundredth of an hour is exactly 36 seconds.
        const amount = String(hours).match(/^(\d+)(?:\.(\d{1,2}))?$/);
        if (!amount || Number(hours) > 744)
            throw hoursError('Giờ thực tế phải từ 0 đến 744, tối đa hai chữ số thập phân. Để trống nếu chưa nhập.');

        const duration = durationSeconds(shift);
        const hundredths = Number(amount[1]) * 100 + Number((amount[2] ?? '').padEnd(2, '0'));
        if (hundredths * 36 > duration)
            throw hoursError('Giờ thực tế không được vượt quá thời lượng ca (' + shift.startTime + ' – ' + shift.endTime + ').');
    }

    function humanDuration(totalMinutes) {
        const hours = Math.floor(totalMinutes / 60), minutes = totalMinutes % 60;
        return hours + ' giờ' + (minutes ? ' ' + minutes + ' phút' : '');
    }

    function updateShiftDuration() {
        const start = value('shift-start'), end = value('shift-end');
        if (!start || !end || start === end) { get('shift-duration').textContent = '—'; return; }
        try { get('shift-duration').textContent = humanDuration(Math.round(durationSeconds({ startTime: start, endTime: end }) / 60)); }
        catch { get('shift-duration').textContent = 'Không hợp lệ'; }
    }

    function setWorkedHoursInput(workedHours) {
        legacyWorkedHours = null;
        set('shift-hours', '');
        set('shift-minutes', '');
        if (workedHours == null) { updateWorkedHoursSummary(); return; }
        const totalMinutes = Number(workedHours) * 60;
        if (Number.isSafeInteger(totalMinutes)) {
            set('shift-hours', Math.floor(totalMinutes / 60));
            set('shift-minutes', totalMinutes % 60);
        } else {
            legacyWorkedHours = workedHours;
            get('shift-hours-summary').textContent = 'Dữ liệu lịch sử: ' + workedHours + ' giờ. Giá trị được giữ nguyên nếu bạn không nhập thời lượng mới.';
            return;
        }
        updateWorkedHoursSummary();
    }

    function updateWorkedHoursSummary() {
        const hours = value('shift-hours'), minutes = value('shift-minutes');
        if (legacyWorkedHours != null && !hours && !minutes) return;
        if (!hours && !minutes) { get('shift-hours-summary').textContent = 'Chưa ghi nhận giờ thực tế.'; return; }
        if (!/^\d*$/.test(hours) || !/^\d*$/.test(minutes)) { get('shift-hours-summary').textContent = 'Chỉ nhập số nguyên không âm.'; return; }
        const total = Number(hours || 0) * 60 + Number(minutes || 0);
        get('shift-hours-summary').textContent = 'Tổng thời gian: ' + humanDuration(total) + '.';
    }

    function readWorkedHours() {
        const hours = value('shift-hours'), minutes = value('shift-minutes');
        if (legacyWorkedHours != null && !hours && !minutes) return legacyWorkedHours;
        if (!hours && !minutes) return null;
        if (!/^\d+$/.test(hours || '0')) throw new FieldError('shift-hours', 'Giờ phải là số nguyên không âm.');
        if (!/^\d+$/.test(minutes || '0')) throw new FieldError('shift-minutes', 'Phút phải là số nguyên không âm.');
        const hourValue = Number(hours || 0), minuteValue = Number(minutes || 0);
        if (hourValue > 744) throw new FieldError('shift-hours', 'Giờ thực tế không được vượt quá 744 giờ.');
        if (minuteValue > 59) throw new FieldError('shift-minutes', 'Phút phải từ 0 đến 59.');
        if (minuteValue % 3 !== 0) throw new FieldError('shift-minutes', 'Phút phải theo bước 3 để biểu diễn chính xác đến 0,01 giờ.');
        const totalMinutes = hourValue * 60 + minuteValue;
        if (totalMinutes * 60 > durationSeconds(selected))
            throw new FieldError('shift-hours', 'Thời lượng thực tế không được vượt quá thời lượng ca.');
        return Number((totalMinutes / 60).toFixed(2));
    }

    function renderAssignments() {
        table(get('mini-hr-assignments'), ['Nhân viên', 'Kiosk phụ trách', 'Giờ thực tế', 'Trạng thái'], assignments,
            item => [[item.employeeCode, item.employeeName].filter(Boolean).join(' · ') || ('#' + item.employeeId),
                item.assignedKioskId == null ? null : (kiosks.get(item.assignedKioskId) ??
                    ((item.assignedKioskName || '#' + item.assignedKioskId) +
                        (kiosksReady ? ' (không còn trong danh sách)' : ''))),
                item.workedHours == null ? 'Chưa nhập' : item.workedHours + ' giờ',
                item.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'], item => {
                set('shift-employee', item.employeeId);
                showKioskOptions(item);
                setWorkedHoursInput(item.workedHours);
                set('assignment-note', item.note);
                get('assignment-active').checked = item.isActive;
                setAssignmentHistoryLock(!item.isActive);
            }, () => selected?.status === 1 ? 'Chọn để sửa' : 'Xem');
        updateShiftActions();
    }

    function updateShiftActions() {
        if (resource !== 'shifts') return;
        const open = selected?.status === 1 && shiftMode === 'edit';
        const active = assignments.filter(item => item.isActive);
        const missingHours = active.filter(item => item.workedHours == null).length;
        get('assignment-save').disabled = busy || !open || !dirtyAssignments || !kiosksReady || mustReload;
        get('assignment-save-reason').textContent = !open ? 'Chỉ ca đang mở mới được sửa phân công.' :
            !kiosksReady ? 'Chưa xác minh được danh sách Kiosk. Tải lại để bảo vệ dữ liệu đã lưu.' :
            !dirtyAssignments ? 'Chưa có thay đổi phân công.' : mustReload ?
                'Dữ liệu có thể đã thay đổi. Áp dụng lại bộ lọc trước khi lưu.' : 'Có thay đổi chưa lưu.';
        get('assignment-dirty-state').textContent = dirtyAssignments ? 'Chưa lưu' : 'Đã đồng bộ';
        get('assignment-dirty-state').className = dirtyAssignments ? 'badge text-bg-warning' : 'badge text-bg-light';

        let finalizeReason;
        if (!open) finalizeReason = selected ? 'Ca đã chốt hoặc đang ở chế độ chỉ xem.' : 'Hãy tạo hoặc chọn một ca đang mở.';
        else if (dirtyAssignments) finalizeReason = 'Có thay đổi phân công chưa lưu.';
        else if (!active.length) finalizeReason = 'Chưa phân công nhân viên đang hoạt động.';
        else if (missingHours) finalizeReason = 'Còn ' + missingHours + ' nhân viên chưa ghi nhận giờ thực tế.';
        else if (mustReload) finalizeReason = 'Cần tải lại dữ liệu do request trước chưa xác định kết quả.';
        else finalizeReason = 'Đủ điều kiện chốt ca. Dữ liệu giờ công sẽ được khóa theo nghiệp vụ.';
        get('shift-finalize').disabled = busy || !open || dirtyAssignments || !active.length || missingHours > 0 || mustReload;
        get('shift-finalize-reason').textContent = finalizeReason;
        get('assignment-add').disabled = busy || !open || !kiosksReady;
        get('shift-save').disabled = busy || shiftMode === 'read' || (shiftMode === 'edit' && selected?.status !== 1) || dirtyAssignments || mustReload;
    }

    function setAssignmentHistoryLock(locked) {
        const editable = selected?.status === 1 && !locked;
        for (const id of ['shift-kiosk', 'shift-hours', 'shift-minutes', 'assignment-note', 'assignment-active', 'assignment-add', 'assignment-clear-hours'])
            get(id).disabled = !editable || (id === 'shift-kiosk' && !kiosksReady);
        get('assignment-history-status').textContent = locked
            ? 'Phân công lịch sử đã inactive được giữ nguyên và chỉ đọc. Chọn nhân viên đang hoạt động khác để cập nhật.'
            : '';
    }

    async function editShift(item = null, mode = item ? (item.status === 1 ? 'edit' : 'read') : 'create') {
        if (dirtyAssignments && item?.workShiftId !== selected?.workShiftId &&
            !window.confirm('Có thay đổi phân công chưa lưu. Chuyển ca và bỏ các thay đổi này?')) return;
        shiftMode = mode;
        selected = item;
        assignments = (item?.assignments ?? []).map(row => ({ ...row }));
        dirtyAssignments = false;
        kiosks = new Map();
        kiosksReady = false;
        get('shift-kiosk-status').textContent = '';
        get('shift-kiosk-retry').hidden = true;
        set('shift-name', item?.shiftName);
        set('shift-date', item?.workDate);
        set('shift-start', item?.startTime);
        set('shift-end', item?.endTime);
        setWorkedHoursInput(null);
        showKioskOptions();
        set('assignment-note', '');
        get('assignment-active').checked = true;
        get('assignment-history-status').textContent = '';
        const locked = mode === 'read' || (!!item && item.status !== 1);
        for (const id of ['shift-name', 'shift-date', 'shift-start', 'shift-end', 'shift-save']) {
            const input = get(id);
            if (input?.dataset.datetimePickerType) window.BookKioskDateTimePicker?.setDisabled(input, locked);
            else input.disabled = locked;
        }
        for (const id of ['shift-employee', 'shift-kiosk', 'shift-hours', 'shift-minutes', 'assignment-note', 'assignment-active', 'assignment-add', 'assignment-clear-hours'])
            get(id).disabled = !item || locked;
        get('shift-kiosk').disabled = true;
        get('assignment-add').disabled = true;
        options('shift-employee', 'Chọn nhân viên', [], assignments);
        get('shift-editor-title').textContent = mode === 'create' ? 'Tạo ca mới' : (locked ? 'Chi tiết ca' : 'Chỉnh sửa ca');
        get('shift-editor-mode').textContent = mode === 'create' ? 'Tạo mới' : (locked ? 'Chỉ xem' : 'Đang chỉnh sửa');
        get('shift-editor-mode').className = mode === 'create' ? 'badge text-bg-primary' : (locked ? 'badge text-bg-secondary' : 'badge text-bg-success');
        get('shift-save').textContent = mode === 'create' ? 'Tạo ca' : 'Lưu thay đổi';
        get('shift-editor-subtitle').textContent = item ? item.workDate + ' · ' + item.startTime + ' – ' + item.endTime :
            'Form trống, không chứa WorkShiftId của ca đã chọn trước đó.';
        updateShiftDuration();
        renderAssignments();
        showEditor();
        if (item && !locked) {
            await loadKiosks();
            const employees = await employeeOptions(true);
            options('shift-employee', 'Chọn nhân viên', employees, assignments);
            get('shift-kiosk').disabled = !kiosksReady;
            renderAssignments();
        }
        updateShiftActions();
    }

    function shifts() {
        on('mini-hr-new', button => { editorOpener = button; return editShift(null, 'create'); });
        on('mini-hr-cancel', () => {
            if (dirtyAssignments && !window.confirm('Có thay đổi phân công chưa lưu. Đóng và bỏ các thay đổi này?')) return;
            selected = null; assignments = []; dirtyAssignments = false; shiftMode = 'read'; hideEditor(); feedback('');
        });
        on('shift-save', async () => {
            const shiftName = value('shift-name'), workDate = value('shift-date');
            const start = value('shift-start'), end = value('shift-end');
            if (!shiftName || shiftName.length > 100) throw new FieldError('shift-name', 'Nhập tên ca, tối đa 100 ký tự.');
            if (!workDate) throw new FieldError('shift-date', 'Chọn ngày bắt đầu ca.');
            if (!start) throw new FieldError('shift-start', 'Nhập giờ bắt đầu.');
            if (!end || start === end) throw new FieldError('shift-end', 'Nhập giờ kết thúc khác giờ bắt đầu.');
            if (dirtyAssignments) throw new Error('Lưu phân công trước khi cập nhật ca.');
            if (shiftMode === 'read') return;
            if (shiftMode === 'edit' && !selected?.workShiftId) throw new Error('Không xác định được ca cần cập nhật. Hãy tải lại danh sách.');
            const operation = shiftMode === 'create' ? 'create' : 'edit';
            const item = await write(operation, shiftMode === 'edit' ? selected.workShiftId : null,
                { shiftName, workDate, startTime: start.length === 5 ? start + ':00' : start, endTime: end.length === 5 ? end + ':00' : end });
            await editShift(item, 'edit');
            if (!await load()) return;
            const hiddenByFilter = !snapshot.some(row => row.workShiftId === item.workShiftId);
            feedback(operation === 'create' ? ('Đã tạo ca #' + item.workShiftId + (hiddenByFilter ? '. Ca đang bị ẩn bởi bộ lọc hiện tại.' : '.')) : 'Đã lưu thay đổi ca #' + item.workShiftId + '.');
        });
        for (const id of ['shift-start', 'shift-end']) get(id).addEventListener('input', updateShiftDuration);
        for (const id of ['shift-hours', 'shift-minutes']) get(id).addEventListener('input', () => { legacyWorkedHours = null; updateWorkedHoursSummary(); });
        on('assignment-clear-hours', () => { legacyWorkedHours = null; set('shift-hours', ''); set('shift-minutes', ''); updateWorkedHoursSummary(); });
        on('shift-kiosk-retry', async () => { await loadKiosks(); });
        on('shift-filter-clear', async () => {
            for (const id of ['shift-search', 'shift-filter-from', 'shift-filter-to', 'shift-employee-filter', 'shift-kiosk-filter']) set(id, '');
            set('shift-status', 'Tất cả'); await reload();
        });
        get('assignment-add').textContent = 'Đưa vào danh sách chưa lưu';
        get('shift-employee').addEventListener('change', () => {
            const raw = value('shift-employee');
            const employeeId = /^\d+$/.test(raw) ? Number(raw) : null;
            const existing = assignments.find(item => item.employeeId === employeeId);
            setAssignmentHistoryLock(!!existing && !existing.isActive);
        });
        on('assignment-add', () => {
            if (selected?.status !== 1 || !kiosksReady) return;
            const rawEmployeeId = value('shift-employee');
            if (!/^\d+$/.test(rawEmployeeId) || Number(rawEmployeeId) < 1 ||
                get('shift-employee').selectedOptions[0]?.disabled)
                throw new FieldError('shift-employee', 'Hãy chọn một nhân viên hợp lệ trong danh sách để phân công vào ca.');
            const employeeId = Number(rawEmployeeId);
            const assignedKioskId = int('shift-kiosk');
            if (assignedKioskId != null && !kiosks.has(assignedKioskId))
                throw new FieldError('shift-kiosk', 'Kiosk đã lưu không còn trong danh sách. Chọn Kiosk khác hoặc bỏ phân công Kiosk.');
            const workedHours = readWorkedHours();
            validateWorkedHours(workedHours, selected, 'shift-hours');
            const row = {
                employeeId, assignedKioskId, workedHours,
                isActive: get('assignment-active').checked, note: optional('assignment-note'),
                employeeName: get('shift-employee').selectedOptions[0].textContent
            };
            const i = assignments.findIndex(item => item.employeeId === employeeId);
            if (i >= 0) row.employeeCode = assignments[i].employeeCode;
            if (row.isActive && row.assignedKioskId && assignments.some(item =>
                item.employeeId !== employeeId && item.isActive && item.assignedKioskId === row.assignedKioskId))
                throw new FieldError('shift-kiosk', 'Kiosk đã có người phụ trách trong ca.');
            if (i < 0) assignments.push(row); else assignments[i] = row;
            dirtyAssignments = true;
            renderAssignments();
            feedback('Đã đưa nhân viên vào danh sách chưa lưu. Kiểm tra bảng rồi bấm “Lưu phân công vào ca” để ghi dữ liệu.');
        });
        on('assignment-save', async () => {
            if (!dirtyAssignments || selected?.status !== 1 || !kiosksReady) return;
            for (const item of assignments) {
                validateWorkedHours(item.workedHours, selected);
                if (item.isActive && item.assignedKioskId != null && !kiosks.has(item.assignedKioskId))
                    throw new Error('Kiosk của ' + (item.employeeName || '#' + item.employeeId) +
                        ' không còn trong danh sách. Chọn dòng đó để cập nhật Kiosk trước khi lưu phân công.');
            }
            const item = await write('assignments', selected.workShiftId, { assignments: assignments.map(
                ({ employeeId, assignedKioskId, workedHours, isActive, note }) => ({ employeeId, assignedKioskId, workedHours, isActive, note })
            ) });
            await editShift(item, 'edit');
            if (!await load()) return;
            feedback('Đã lưu danh sách phân công vào ca.');
        });
        on('shift-finalize', async () => {
            if (selected?.status !== 1 || dirtyAssignments) return;
            const active = assignments.filter(item => item.isActive);
            if (!active.length || active.some(item => item.workedHours == null))
                throw new Error('Mọi phân công đang hoạt động phải có giờ thực tế trước khi chốt.');
            const total = active.reduce((sum, item) => sum + Number(item.workedHours), 0);
            const message = 'Chốt ca ' + selected.shiftName + ' ngày ' + selected.workDate + ', ' + selected.startTime + ' – ' + selected.endTime + '?\n' +
                active.length + ' nhân viên · tổng ' + total.toFixed(2) + ' giờ. Dữ liệu giờ công sẽ được khóa theo nghiệp vụ.';
            if (!window.confirm(message)) return;
            const item = await write('finalize', selected.workShiftId, {});
            await editShift(item, 'read');
            if (!await load()) return;
            feedback('Đã chốt ca. Dữ liệu chuyển sang chỉ đọc.');
        });
        for (const id of ['shift-employee', 'shift-kiosk', 'shift-hours', 'shift-minutes', 'assignment-note', 'assignment-active', 'assignment-add', 'assignment-clear-hours', 'assignment-save', 'shift-finalize'])
            get(id).disabled = true;
        window.addEventListener('beforeunload', event => { if (!dirtyAssignments) return; event.preventDefault(); event.returnValue = ''; });
    }

    function salaryDetail(item) {
        const panel = get('salary-detail');
        panel.replaceChildren();
        if (!item) return;
        const fields = document.createElement('dl');
        fields.className = 'row mb-0';
        for (const [term, info] of [
            ['Nhân viên / kỳ', [item.employeeCode, item.employeeName, item.payMonth + '/' + item.payYear].join(' – ')],
            ['Trạng thái', name(salaryStatuses, item.status)],
            ['Lương cơ bản đã ghi nhận', vnd(item.baseSalarySnapshot)],
            ['Giờ thực tế / đơn giá', (item.workedHoursSnapshot ?? '—') + ' / ' + vnd(item.hourlyRateSnapshot)],
            ['Phụ cấp', vnd(item.allowanceAmount)], ['Khấu trừ', vnd(item.deductionAmount)],
            ['Thực nhận', vnd(item.netSalary)], ['Thời điểm ghi nhận (UTC)', item.paidAt ?? '—'],
            ['Ghi chú', item.note ?? '—']
        ]) {
            const dt = document.createElement('dt'), dd = document.createElement('dd');
            dt.className = 'col-sm-5'; dd.className = 'col-sm-7';
            dt.textContent = term; dd.textContent = info;
            fields.append(dt, dd);
        }
        panel.append(fields);
    }

    const draftsRequiringUpdate = new Set();

    function editSalary(item = null) {
        feedback('');
        selected = item;
        const requiresUpdate = draftsRequiringUpdate.has(item?.salaryPaymentId);
        salaryDetailReady = !!item && !requiresUpdate;
        salaryDetail(item);
        const paid = !!item && item.status !== 1;
        editor.querySelector('fieldset').disabled = paid;
        set('salary-employee', item?.employeeId);
        set('salary-draft-month', item?.payMonth);
        set('salary-draft-year', item?.payYear);
        set('salary-allowance', item?.allowanceAmount);
        set('salary-deduction', item?.deductionAmount);
        set('salary-note', item?.note);
        for (const id of ['salary-employee', 'salary-draft-month', 'salary-draft-year']) get(id).disabled = !!item;
        get('salary-pay').disabled = !salaryDetailReady || paid;
        if (requiresUpdate && !paid)
            feedback('Lưu lại phiếu nháp để Backend tính lại, rồi kiểm tra số thực nhận trước khi ghi nhận đã trả.');
        get('salary-editor-title').textContent = item ? 'Chi tiết phiếu lương' : 'Tạo phiếu lương nháp';
        showEditor();
    }

    async function salary() {
        if (!admin) return;
        get('salary-pay').disabled = true;
        for (const id of ['salary-allowance', 'salary-deduction', 'salary-note'])
            get(id).addEventListener('input', () => { salaryDetailReady = false; get('salary-pay').disabled = true; });
        on('mini-hr-new', button => { editorOpener = button; editSalary(); });
        on('mini-hr-cancel', () => cancelEdit(editSalary));
        on('salary-save', async () => {
            const payload = {};
            if (!selected) {
                const employeeId = int('salary-employee');
                if (!employeeId) throw new FieldError('salary-employee', 'Chọn nhân viên.');
                const payMonth = int('salary-draft-month');
                if (!payMonth || payMonth > 12) throw new FieldError('salary-draft-month', 'Nhập tháng từ 1 đến 12.');
                const payYear = int('salary-draft-year');
                if (!payYear || payYear < 2000 || payYear > 2100)
                    throw new FieldError('salary-draft-year', 'Nhập năm từ 2000 đến 2100.');
                Object.assign(payload, { employeeId, payMonth, payYear });
            }
            Object.assign(payload, { allowanceAmount: money('salary-allowance', '0'),
                deductionAmount: money('salary-deduction', '0'), note: optional('salary-note') });
            const item = await write(selected ? 'edit' : 'create', selected?.salaryPaymentId, payload);
            if (selected) draftsRequiringUpdate.delete(selected.salaryPaymentId);
            editSalary(item);
            if (!await load()) return;
            feedback('Đã lưu phiếu nháp. Kiểm tra số thực nhận trước khi ghi nhận đã trả.');
        });
        on('salary-pay', async () => {
            if (selected?.status !== 1 || !salaryDetailReady) return;
            if (typeof selected.confirmationRevision !== 'string' || !/^[0-9A-F]{64}$/.test(selected.confirmationRevision)) {
                salaryDetailReady = false;
                get('salary-pay').disabled = true;
                throw new Error('Phiếu nháp thiếu phiên bản xác nhận. Tải lại dữ liệu và rà soát trước khi ghi nhận đã trả.');
            }
            if (!window.confirm('Ghi nhận đã trả cho ' + selected.employeeName + ', kỳ ' +
                selected.payMonth + '/' + selected.payYear + ', số tiền ' + vnd(selected.netSalary) + '?')) return;
            let item;
            try {
                item = await write('pay', selected.salaryPaymentId, { confirmationRevision: selected.confirmationRevision });
            } catch (error) {
                if (error.status === 409) {
                    draftsRequiringUpdate.add(selected.salaryPaymentId);
                    salaryDetailReady = false;
                    get('salary-pay').disabled = true;
                }
                throw error;
            }
            editSalary(item);
            if (!await load()) return;
            feedback('Đã ghi nhận trả lương.');
        });
    }

    function listQuery() {
        const query = {};
        if (resource === 'employees') {
            const active = value('employee-status');
            Object.assign(query, { keyword: value('employee-search'), employmentType: index(types, value('employee-type')),
                isActive: active === 'Tất cả' ? '' : active === 'Đang hoạt động' });
        } else if (resource === 'shifts') {
            Object.assign(query, { keyword: value('shift-search'), fromDate: value('shift-filter-from'),
                toDate: value('shift-filter-to'), status: index(shiftStatuses, value('shift-status')),
                employeeId: value('shift-employee-filter'), kioskId: value('shift-kiosk-filter') });
        } else {
            Object.assign(query, filterPeriod());
            Object.assign(query, { keyword: value('salary-search'), netSalaryMin: money('salary-net-min'),
                netSalaryMax: money('salary-net-max'), paidFrom: value('salary-paid-from'), paidTo: value('salary-paid-to') });
            if (admin) Object.assign(query, { employeeId: value('salary-employee-filter'),
                employmentType: index(types, value('salary-employment-type')), status: index(salaryStatuses, value('salary-status')) });
        }
        return query;
    }

    function renderList(data, query) {
        const items = resource === 'salary' && !admin ? data.filter(item => item.status === 2 &&
            (!query.payMonth || item.payMonth === Number(query.payMonth)) && (!query.payYear || item.payYear === Number(query.payYear))) : data.items;
        if (!Array.isArray(items)) throw new Error('API nhân sự không trả danh sách hợp lệ.');
        snapshot = items;
        if (resource === 'employees') {
            get('employee-result-count').textContent = (data.totalCount ?? items.length) + ' nhân viên';
            table(list, ['Mã', 'Họ tên', 'Chức vụ', 'Loại', 'Tài khoản', 'Trạng thái'], items,
                item => [item.employeeCode, item.fullName, item.position, name(types, item.employmentType),
                    item.userId == null ? 'Chưa liên kết' : ('#' + item.userId), item.isActive ? 'Đang hoạt động' : 'Ngừng hoạt động'],
                async (item, button) => {
                    const record = await read(resource, {}, item.employeeId);
                    editorOpener = button;
                    editEmployee(record);
                });
        }
        else if (resource === 'shifts') {
            get('shift-total-count').textContent = data.totalCount;
            get('shift-open-count').textContent = items.filter(item => item.status === 1).length;
            get('shift-final-count').textContent = items.filter(item => item.status === 2).length;
            get('shift-incomplete-count').textContent = items.filter(item => item.status === 1 &&
                item.assignments?.some(assignment => assignment.isActive && assignment.workedHours == null)).length;
            table(list, ['Ca', 'Ngày', 'Thời gian', 'Thời lượng', 'Nhân viên', 'Trạng thái'], items,
                item => [item.shiftName, displayDate(item.workDate), displayTime(item.startTime) + ' – ' + displayTime(item.endTime),
                    humanDuration(Math.round(durationSeconds(item) / 60)),
                    String(item.assignments?.filter(assignment => assignment.isActive).length ?? 0), name(shiftStatuses, item.status)],
                async (item, button) => {
                    editorOpener = button;
                    await editShift(item, item.status === 1 ? 'edit' : 'read');
                }, item => item.status === 1 ? 'Xem / sửa' : 'Xem');
        }
        else table(list, ['Kỳ', 'Mã NV', 'Họ tên', 'Loại', 'Lương cơ bản', 'Phụ cấp', 'Khấu trừ', 'Thực nhận', 'Trạng thái'], items,
            item => [item.payMonth + '/' + item.payYear, item.employeeCode, item.employeeName,
                name(types, item.employmentTypeSnapshot), vnd(item.baseSalarySnapshot), vnd(item.allowanceAmount),
                vnd(item.deductionAmount), vnd(item.netSalary), name(salaryStatuses, item.status)],
            async (item, button) => {
                if (!admin) { salaryDetail(item); return; }
                const record = await read(resource, {}, item.salaryPaymentId);
                editorOpener = button;
                editSalary(record);
            },
            item => admin && item.status === 1 ? 'Xem / sửa' : 'Xem');
        feedback('');
    }

    const paging = resource === 'salary' && !admin ? null :
        window.CmsPagination.create(get('mini-hr-paging'), {
            loadPage: (query, signal) => read(resource, query, '', signal),
            render: renderList,
            loading(active) {
                list.setAttribute('aria-busy', String(active));
                if (active) list.replaceChildren();
            },
            message(error) {
                list.replaceChildren();
                showError(error);
            },
            navigate: (action, retry) => run(() => retry ? reload(action) : action())
        });

    async function load(reset = false) {
        if (paging) return reset ? paging.reset(listQuery()) : paging.go();
        const query = listQuery();
        feedback('Đang tải dữ liệu nhân sự…');
        renderList(await read(resource, query), query);
        return true;
    }

    async function reload(loadPage = () => load(true)) {
        const recovering = mustReload;
        const previous = selected;
        if (!(await loadPage()) || !recovering) return;
        if (resource === 'employees') editEmployee(previous ? await read(resource, {}, previous.employeeId) : null);
        if (resource === 'shifts') await editShift(snapshot.find(item => item.workShiftId === previous?.workShiftId));
        if (resource === 'salary' && admin) {
            editSalary(previous ? await read(resource, {}, previous.salaryPaymentId) : null);
            salaryDetailReady = false;
            get('salary-pay').disabled = true;
            if (previous && selected?.status === 1) feedback('Lưu lại phiếu nháp để Backend tính lại, rồi kiểm tra số thực nhận trước khi ghi nhận đã trả.');
        }
        mustReload = false;
    }

    on('mini-hr-load', async () => { await reload(); });
    on('employee-filter-reset', async () => {
        set('employee-search', ''); set('employee-type', 'Tất cả'); set('employee-status', 'Tất cả');
        await reload();
    });
    run(async () => {
        await ({ employees, shifts, salary })[resource]();
        if (resource === 'salary' && admin) {
            const [active, all] = await Promise.all([employeeOptions(true), employeeOptions(false)]);
            options('salary-employee', 'Chọn nhân viên', active);
            options('salary-employee-filter', 'Tất cả', all);
            get('salary-employee-filter-search')?.addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => {
                options('salary-employee-filter', 'Tất cả', await employeeOptions(false, event.target.value));
            }, 300));
            get('salary-employee-search')?.addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => {
                options('salary-employee', 'Chọn nhân viên', await employeeOptions(true, event.target.value), selected ? [selected] : []);
            }, 300));
        }
        if (resource === 'shifts') {
            options('shift-employee-filter', 'Tất cả', await employeeOptions(false));
            await loadKiosks();
            const kioskFilter = get('shift-kiosk-filter');
            kioskFilter.replaceChildren(new Option('Tất cả', ''), ...Array.from(kiosks, ([id, label]) => new Option(label, id)));
            get('shift-employee-filter-search')?.addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => {
                options('shift-employee-filter', 'Tất cả', await employeeOptions(false, event.target.value));
            }, 300));
            get('shift-employee-search')?.addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => {
                options('shift-employee', 'Chọn nhân viên', await employeeOptions(true, event.target.value), assignments);
            }, 300));
        }
        await load(true);
    });
})();
