(() => {
    'use strict';

    const root = document.querySelector('[data-mini-hr-page]');
    const resource = root.dataset.miniHrPage;
    const admin = root.dataset.miniHrAdmin !== 'false';
    const get = id => document.getElementById(id);
    const set = (id, value) => { get(id).value = value ?? ''; };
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
    let selected, page = 1, busy = false, mustReload = false, salaryDetailReady = false;
    let snapshot = [];
    let markedField, editorOpener;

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
        resetEditor(selected);
        if (resource === 'salary' && mustReload) {
            salaryDetailReady = false;
            get('salary-pay').disabled = true;
        }
        editor.open = false;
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
        }
    }

    async function request(url, payload) {
        const write = payload !== undefined;
        const response = await fetch(url, write ? {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', RequestVerificationToken: token },
            body: JSON.stringify(payload)
        } : { headers: { Accept: 'application/json' }, cache: 'no-store' });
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

    const read = (name, query = {}, id = '') => {
        const params = new URLSearchParams(Object.entries(query).filter(([, item]) => item !== '' && item != null));
        return request('/MiniHr/Data/' + name + (id ? '/' + id : '') + (params.size ? '?' + params : ''));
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
        const raw = value(id);
        if (!raw) return empty;
        if (!/^\d{1,18}$/.test(raw)) throw new FieldError(id, 'Số tiền phải là số nguyên không âm, tối đa 18 chữ số.');
        return raw;
    };
    const vnd = amount => amount == null ? '—' : String(amount).replace(/\B(?=(\d{3})+(?!\d))/g, '.') + ' ₫';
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
            if (target === list && cancel) button.dataset.editRecord = String(record.salaryPaymentId ?? record.employeeId);
            button.addEventListener('click', () => run(() => action(record, button)));
            row.insertCell().append(button);
        }
        region.append(view);
        target.append(region);
    }

    async function employeeOptions(onlyActive) {
        const records = [];
        let cursor = 1, result;
        do {
            result = await read('employees', { isActive: onlyActive ? true : '', page: cursor++, pageSize: 100 });
            if (!Array.isArray(result.items)) throw new Error('API nhân viên không trả danh sách hợp lệ.');
            records.push(...result.items);
        } while (result.hasNextPage);
        return records;
    }

    function options(id, title, employees, retained = []) {
        const all = new Map(retained.map(item => [item.employeeId, item.employeeName]));
        const selectable = new Set(employees.map(item => item.employeeId));
        for (const item of employees) all.set(item.employeeId, item.fullName);
        get(id).replaceChildren(new Option(title, ''), ...Array.from(all, ([key, label]) => {
            const option = new Option(label || ('#' + key), key);
            option.disabled = !selectable.has(key);
            return option;
        }));
    }

    function toggleRate() {
        get('employee-base-rate').parentElement.hidden = value('employee-form-type') !== types[0];
        get('employee-hourly-rate').parentElement.hidden = value('employee-form-type') !== types[1];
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
        editor.open = true;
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
            await load();
            feedback('Đã lưu hồ sơ nhân viên.');
        });
        on('employee-disable', async () => {
            if (!selected) return;
            const isActive = !selected.isActive;
            if (!window.confirm((isActive ? 'Kích hoạt lại ' : 'Vô hiệu hóa ') + selected.fullName + '?')) return;
            const item = await write('status', selected.employeeId, { isActive });
            editEmployee(item);
            await load();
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
        status.textContent = 'Đang tải danh sách Kiosk…';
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
        }
    }

    function validateWorkedHours(hours, shift, fieldId) {
        if (hours === null) return;
        const hoursError = message => fieldId ? new FieldError(fieldId, message) : new Error(message);
        // A hundredth of an hour is exactly 36 seconds.
        const amount = String(hours).match(/^(\d+)(?:\.(\d{1,2}))?$/);
        if (!amount || Number(hours) > 744)
            throw hoursError('Giờ thực tế phải từ 0 đến 744, tối đa hai chữ số thập phân. Để trống nếu chưa nhập.');

        const seconds = time => {
            const parts = time?.match(/^([01]\d|2[0-3]):([0-5]\d)(?::([0-5]\d(?:\.\d{1,7})?))?$/);
            return parts ? Number(parts[1]) * 3600 + Number(parts[2]) * 60 + Number(parts[3] ?? 0) : NaN;
        };
        const start = seconds(shift.startTime), end = seconds(shift.endTime);
        if (!Number.isFinite(start) || !Number.isFinite(end) || start === end)
            throw new Error('Không xác định được thời lượng ca. Hãy tải lại ca trước khi lưu phân công.');

        const duration = end - start + (end < start ? 86400 : 0);
        const hundredths = Number(amount[1]) * 100 + Number((amount[2] ?? '').padEnd(2, '0'));
        if (hundredths * 36 > duration)
            throw hoursError('Giờ thực tế không được vượt quá thời lượng ca (' + shift.startTime + ' – ' + shift.endTime + ').');
    }

    function renderAssignments() {
        table(get('mini-hr-assignments'), ['Nhân viên', 'Kiosk', 'Giờ', 'Trạng thái'], assignments,
            item => [[item.employeeCode, item.employeeName].filter(Boolean).join(' · ') || ('#' + item.employeeId),
                item.assignedKioskId == null ? null : (kiosks.get(item.assignedKioskId) ??
                    ((item.assignedKioskName || '#' + item.assignedKioskId) +
                        (kiosksReady ? ' (không còn trong danh sách)' : ''))), item.workedHours,
                item.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'], item => {
                set('shift-employee', item.employeeId);
                showKioskOptions(item);
                set('shift-hours', item.workedHours);
                set('assignment-note', item.note);
                get('assignment-active').checked = item.isActive;
                setAssignmentHistoryLock(!item.isActive);
            }, () => selected?.status === 1 ? 'Chọn để sửa' : 'Xem');
        get('assignment-save').disabled = selected?.status !== 1 || !dirtyAssignments || !kiosksReady;
        get('shift-finalize').disabled = selected?.status !== 1 || dirtyAssignments;
    }

    function setAssignmentHistoryLock(locked) {
        const editable = selected?.status === 1 && !locked;
        for (const id of ['shift-kiosk', 'shift-hours', 'assignment-note', 'assignment-active', 'assignment-add'])
            get(id).disabled = !editable || (id === 'shift-kiosk' && !kiosksReady);
        get('assignment-history-status').textContent = locked
            ? 'Phân công lịch sử đã inactive được giữ nguyên và chỉ đọc. Chọn nhân viên đang hoạt động khác để cập nhật.'
            : '';
    }

    async function editShift(item = null) {
        selected = item;
        assignments = (item?.assignments ?? []).map(row => ({ ...row }));
        dirtyAssignments = false;
        kiosks = new Map();
        kiosksReady = false;
        get('shift-kiosk-status').textContent = '';
        set('shift-name', item?.shiftName);
        set('shift-date', item?.workDate);
        set('shift-start', item?.startTime);
        set('shift-end', item?.endTime);
        set('shift-hours', '');
        showKioskOptions();
        set('assignment-note', '');
        get('assignment-active').checked = true;
        get('assignment-history-status').textContent = '';
        const locked = !!item && item.status !== 1;
        for (const id of ['shift-name', 'shift-date', 'shift-start', 'shift-end', 'shift-save']) get(id).disabled = locked;
        for (const id of ['shift-employee', 'shift-kiosk', 'shift-hours', 'assignment-note', 'assignment-active', 'assignment-add'])
            get(id).disabled = !item || locked;
        get('shift-kiosk').disabled = true;
        get('assignment-add').disabled = true;
        options('shift-employee', 'Chọn nhân viên', [], assignments);
        renderAssignments();
        editor.open = true;
        if (item && !locked) {
            await loadKiosks();
            const employees = await employeeOptions(true);
            options('shift-employee', 'Chọn nhân viên', employees, assignments);
            get('shift-kiosk').disabled = !kiosksReady;
            get('assignment-add').disabled = !kiosksReady;
            renderAssignments();
        }
    }

    function shifts() {
        on('mini-hr-new', () => editShift());
        on('shift-save', async () => {
            const shiftName = value('shift-name'), workDate = value('shift-date');
            const start = value('shift-start'), end = value('shift-end');
            if (!shiftName || shiftName.length > 100) throw new FieldError('shift-name', 'Nhập tên ca, tối đa 100 ký tự.');
            if (!workDate) throw new FieldError('shift-date', 'Chọn ngày bắt đầu ca.');
            if (!start) throw new FieldError('shift-start', 'Nhập giờ bắt đầu.');
            if (!end || start === end) throw new FieldError('shift-end', 'Nhập giờ kết thúc khác giờ bắt đầu.');
            if (dirtyAssignments) throw new Error('Lưu phân công trước khi cập nhật ca.');
            const item = await write(selected ? 'edit' : 'create', selected?.workShiftId,
                { shiftName, workDate, startTime: start.length === 5 ? start + ':00' : start, endTime: end.length === 5 ? end + ':00' : end });
            await editShift(item);
            await load();
            feedback('Đã lưu ca.');
        });
        get('assignment-add').textContent = 'Thêm / cập nhật dòng';
        get('shift-employee').addEventListener('change', () => {
            const employeeId = int('shift-employee');
            const existing = assignments.find(item => item.employeeId === employeeId);
            setAssignmentHistoryLock(!!existing && !existing.isActive);
        });
        on('assignment-add', () => {
            if (selected?.status !== 1 || !kiosksReady) return;
            const employeeId = int('shift-employee'), raw = value('shift-hours').replace(',', '.');
            if (!employeeId || get('shift-employee').selectedOptions[0]?.disabled)
                throw new FieldError('shift-employee', 'Chọn nhân viên đang hoạt động để phân công.');
            const assignedKioskId = int('shift-kiosk');
            if (assignedKioskId != null && !kiosks.has(assignedKioskId))
                throw new FieldError('shift-kiosk', 'Kiosk đã lưu không còn trong danh sách. Chọn Kiosk khác hoặc bỏ phân công Kiosk.');
            validateWorkedHours(raw || null, selected, 'shift-hours');
            const row = {
                employeeId, assignedKioskId, workedHours: raw ? Number(raw) : null,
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
            feedback('Đã cập nhật dòng. Bấm Lưu phân công để gửi toàn bộ danh sách.');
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
            await editShift(item);
            await load();
            feedback('Đã lưu phân công.');
        });
        on('shift-finalize', async () => {
            if (selected?.status !== 1 || dirtyAssignments) return;
            const active = assignments.filter(item => item.isActive);
            if (!active.length || active.some(item => item.workedHours == null))
                throw new Error('Mọi phân công đang hoạt động phải có giờ thực tế trước khi chốt.');
            if (!window.confirm('Chốt ca ' + selected.shiftName + '?')) return;
            const item = await write('finalize', selected.workShiftId, {});
            await editShift(item);
            await load();
            feedback('Đã chốt ca.');
        });
        for (const id of ['shift-employee', 'shift-kiosk', 'shift-hours', 'assignment-note', 'assignment-active', 'assignment-add', 'assignment-save', 'shift-finalize'])
            get(id).disabled = true;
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
        editor.open = true;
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
            await load();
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
            await load();
            feedback('Đã ghi nhận trả lương.');
        });
    }

    async function load() {
        feedback('Đang tải dữ liệu nhân sự…');
        list.replaceChildren();
        get('mini-hr-paging').hidden = true;
        const query = { page };
        if (resource === 'employees') {
            const active = value('employee-status');
            Object.assign(query, { keyword: value('employee-search'), employmentType: index(types, value('employee-type')),
                isActive: active === 'Tất cả' ? '' : active === 'Đang hoạt động' });
        } else if (resource === 'shifts') {
            Object.assign(query, { fromDate: value('shift-filter-date'), toDate: value('shift-filter-date'),
                status: index(shiftStatuses, value('shift-status')) });
        } else {
            Object.assign(query, filterPeriod());
            if (admin) Object.assign(query, { employeeId: value('salary-employee-filter'), status: index(salaryStatuses, value('salary-status')) });
        }
        const data = await read(resource, query);
        const items = resource === 'salary' && !admin ? data.filter(item => item.status === 2 &&
            (!query.payMonth || item.payMonth === Number(query.payMonth)) && (!query.payYear || item.payYear === Number(query.payYear))) : data.items;
        if (!Array.isArray(items)) throw new Error('API nhân sự không trả danh sách hợp lệ.');
        snapshot = items;
        if (resource === 'employees') table(list, ['Mã', 'Họ tên', 'Chức vụ', 'Loại', 'Trạng thái'], items,
            item => [item.employeeCode, item.fullName, item.position, name(types, item.employmentType), item.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'],
            async (item, button) => {
                const record = await read(resource, {}, item.employeeId);
                editorOpener = button;
                editEmployee(record);
            });
        else if (resource === 'shifts') table(list, ['Ca', 'Ngày', 'Giờ', 'Trạng thái'], items,
            item => [item.shiftName, item.workDate, item.startTime + ' – ' + item.endTime, name(shiftStatuses, item.status)], editShift);
        else table(list, ['Kỳ', 'Nhân viên', 'Thực nhận', 'Trạng thái'], items,
            item => [item.payMonth + '/' + item.payYear, item.employeeName, vnd(item.netSalary), name(salaryStatuses, item.status)],
            async (item, button) => {
                if (!admin) { salaryDetail(item); return; }
                const record = await read(resource, {}, item.salaryPaymentId);
                editorOpener = button;
                editSalary(record);
            },
            item => admin && item.status === 1 ? 'Xem / sửa' : 'Xem');
        if (!Array.isArray(data)) {
            get('mini-hr-paging').hidden = false;
            get('mini-hr-page-number').textContent = 'Trang ' + data.page + ' · ' + data.totalCount + ' mục';
            get('mini-hr-prev').disabled = data.page <= 1;
            get('mini-hr-next').disabled = !data.hasNextPage;
        }
        feedback('');
    }

    async function reload() {
        const recovering = mustReload;
        const previous = selected;
        await load();
        if (!recovering) return;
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

    on('mini-hr-load', async () => { page = 1; await reload(); });
    on('mini-hr-prev', async () => { page--; await reload(); });
    on('mini-hr-next', async () => { page++; await reload(); });
    run(async () => {
        await ({ employees, shifts, salary })[resource]();
        if (resource === 'salary' && admin) {
            const [active, all] = await Promise.all([employeeOptions(true), employeeOptions(false)]);
            options('salary-employee', 'Chọn nhân viên', active);
            options('salary-employee-filter', 'Tất cả', all);
        }
        await load();
    });
})();
