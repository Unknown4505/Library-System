(() => {
    'use strict';
    const hr = window.BookKioskHR;
    if (!hr || hr.root.dataset.hrPage !== 'shifts') return;
    const { get, set, value, request, lookupAll, run, table, notice, clearErrors, FieldError } = hr;
    const pageMode = hr.root.dataset.hrMode ?? 'list';
    const requestedId = Number(hr.root.dataset.workShiftId || 0);
    const returnUrl = hr.root.dataset.returnUrl || '/WorkShifts';
    const statuses = ['Đang mở', 'Đã chốt', 'Đã hủy'];
    const kioskStatuses = ['Trực tuyến', 'Ngoại tuyến', 'Lỗi'];
    let selected = null, mode = 'read', assignments = [], dirty = false, shiftDirty = false, historyLocked = false;
    let mutationPending = false, requiresReload = false, editorEpoch = 0, employeeLookupEpoch = 0;
    let kiosks = new Map(), kiosksReady = false;

    const statusName = key => statuses[Number(key) - 1] ?? 'Không xác định';
    const optional = id => value(id) || null;
    const positiveInt = id => {
        const raw = value(id);
        if (!raw) return null;
        const parsed = Number(raw);
        if (!Number.isInteger(parsed) || parsed < 1) throw new FieldError(id, 'Hãy chọn một giá trị hợp lệ.');
        return parsed;
    };
    const displayDate = raw => { const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(raw ?? ''); return match ? `${match[3]}/${match[2]}/${match[1]}` : '—'; };
    const seconds = raw => { const match = /^(\d{2}):(\d{2})/.exec(raw ?? ''); return match ? Number(match[1]) * 3600 + Number(match[2]) * 60 : NaN; };
    function duration(shift) {
        const start = seconds(shift?.startTime), end = seconds(shift?.endTime);
        if (!Number.isFinite(start) || !Number.isFinite(end) || start === end) throw new Error('Thời lượng ca không hợp lệ.');
        return end - start + (end < start ? 86400 : 0);
    }
    const durationText = shift => { const minutes = Math.round(duration(shift) / 60); return `${Math.floor(minutes / 60)} giờ${minutes % 60 ? ` ${minutes % 60} phút` : ''}`; };

    async function employeeOptions(activeOnly, keyword = '', retained = []) {
        const data = await lookupAll('/Employees/Lookup', { keyword, isActive: activeOnly ? true : '' });
        const all = new Map();
        retained.forEach(item => all.set(Number(item.employeeId), { label: [item.employeeCode, item.employeeName].filter(Boolean).join(' — '), enabled: false }));
        data.forEach(item => all.set(Number(item.employeeId), { label: `${item.employeeCode} — ${item.fullName}`, enabled: true }));
        return all;
    }

    function fillEmployeeSelect(id, title, records) {
        const select = get(id);
        select.replaceChildren(new Option(title, ''));
        records.forEach((item, employeeId) => { const option = new Option(item.label, employeeId); option.disabled = !item.enabled; select.add(option); });
    }

    async function loadKiosks() {
        const status = get('shift-kiosk-status');
        const retry = get('shift-kiosk-retry');
        if (status) status.textContent = 'Đang tải danh sách Kiosk…';
        if (retry) retry.hidden = true;
        kiosksReady = false;
        try {
            const rows = await request('/WorkShifts/Kiosks');
            if (!Array.isArray(rows)) throw new Error('Danh sách Kiosk không hợp lệ.');
            kiosks = new Map(rows.map(item => [item.kioskId, [item.kioskName, item.areaName, kioskStatuses[item.status - 1]].filter(Boolean).join(' · ')]));
            kiosksReady = true;
            if (status) status.textContent = kiosks.size ? '' : 'Chưa có Kiosk; vẫn có thể phân công nhân viên.';
        }
        catch (error) {
            if (status) status.textContent = `Không tải được danh sách Kiosk. ${error.message}`;
            if (retry) retry.hidden = false;
        }
        if (get('shift-kiosk')) fillKiosks();
        if (get('assignment-save')) updateActions();
    }

    function fillKiosks(assignment = null) {
        const select = get('shift-kiosk');
        select.replaceChildren(new Option('Không phân công Kiosk', ''));
        kiosks.forEach((label, id) => select.add(new Option(label, id)));
        if (assignment?.assignedKioskId != null && !kiosks.has(assignment.assignedKioskId)) {
            const option = new Option(`${assignment.assignedKioskName ?? '#' + assignment.assignedKioskId} (đã lưu)`, assignment.assignedKioskId);
            option.disabled = true;
            select.add(option);
        }
        set('shift-kiosk', assignment?.assignedKioskId);
    }

    function updateDuration() {
        try { get('shift-duration').textContent = durationText({ startTime: value('shift-start'), endTime: value('shift-end') }); }
        catch { get('shift-duration').textContent = '—'; }
    }

    function setWorkedHours(amount) {
        if (amount == null) { set('shift-hours', ''); set('shift-minutes', ''); updateWorkedHoursSummary(); return; }
        const total = Math.round(Number(amount) * 60);
        set('shift-hours', Math.floor(total / 60));
        set('shift-minutes', total % 60);
        updateWorkedHoursSummary();
    }

    function updateWorkedHoursSummary() {
        const hours = value('shift-hours'), minutes = value('shift-minutes');
        if (!hours && !minutes) { get('shift-hours-summary').textContent = 'Chưa ghi nhận giờ thực tế.'; return; }
        get('shift-hours-summary').textContent = `Tổng thời gian: ${Number(hours || 0)} giờ ${Number(minutes || 0)} phút.`;
    }

    function readWorkedHours() {
        const hours = value('shift-hours'), minutes = value('shift-minutes');
        if (!hours && !minutes) return null;
        if (!/^\d+$/.test(hours || '0')) throw new FieldError('shift-hours', 'Giờ phải là số nguyên không âm.');
        if (!/^\d+$/.test(minutes || '0')) throw new FieldError('shift-minutes', 'Phút phải là số nguyên không âm.');
        const h = Number(hours || 0), m = Number(minutes || 0);
        if (h > 744) throw new FieldError('shift-hours', 'Giờ không được vượt quá 744.');
        if (m > 59 || m % 3 !== 0) throw new FieldError('shift-minutes', 'Phút phải từ 0 đến 59 và theo bước 3.');
        if ((h * 3600 + m * 60) > duration(selected)) throw new FieldError('shift-hours', 'Giờ thực tế không được vượt quá thời lượng ca.');
        return Number((h + m / 60).toFixed(2));
    }

    function renderAssignments() {
        table(get('hr-assignments'), ['Nhân viên', 'Kiosk phụ trách', 'Giờ thực tế', 'Trạng thái'], assignments,
            item => [[item.employeeCode, item.employeeName].filter(Boolean).join(' · ') || `#${item.employeeId}`, item.assignedKioskId == null ? 'Không phân công' : kiosks.get(item.assignedKioskId) ?? item.assignedKioskName ?? `#${item.assignedKioskId}`, item.workedHours == null ? 'Chưa nhập' : `${item.workedHours} giờ`, item.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'],
            item => {
                set('shift-employee', item.employeeId); fillKiosks(item); setWorkedHours(item.workedHours);
                set('assignment-note', item.note); get('assignment-active').checked = item.isActive;
                setAssignmentHistoryLock(!item.isActive);
            }, item => selected?.status === 1 ? 'Chọn để sửa' : 'Xem');
        updateActions();
    }

    function setAssignmentHistoryLock(locked) {
        historyLocked = locked;
        const editable = mode === 'edit' && selected?.status === 1 && !locked;
        ['shift-kiosk', 'shift-hours', 'shift-minutes', 'assignment-note', 'assignment-active', 'assignment-add', 'assignment-clear-hours']
            .forEach(id => { get(id).disabled = !editable || (id === 'shift-kiosk' && !kiosksReady); });
        get('assignment-history-status').textContent = locked
            ? 'Phân công lịch sử đã inactive được giữ nguyên và chỉ đọc. Chọn nhân viên đang hoạt động khác để cập nhật.'
            : '';
        updateActions();
    }

    function updateActions() {
        const editable = mode === 'edit' && selected?.status === 1;
        const active = assignments.filter(item => item.isActive);
        const missing = active.filter(item => item.workedHours == null).length;
        const metadataLocked = mode === 'read' || dirty || mutationPending || requiresReload;
        const assignmentsLocked = !editable || shiftDirty || mutationPending || requiresReload;
        ['shift-name', 'shift-date', 'shift-start', 'shift-end'].forEach(id => { get(id).disabled = metadataLocked; });
        ['shift-employee-search', 'shift-employee']
            .forEach(id => { get(id).disabled = assignmentsLocked; });
        ['shift-kiosk', 'shift-hours', 'shift-minutes', 'assignment-note', 'assignment-active', 'assignment-clear-hours']
            .forEach(id => { get(id).disabled = assignmentsLocked || historyLocked || (id === 'shift-kiosk' && !kiosksReady); });
        get('assignment-save').disabled = !editable || !dirty || shiftDirty || !kiosksReady || mutationPending || requiresReload;
        get('assignment-add').disabled = assignmentsLocked || historyLocked || !kiosksReady;
        get('shift-finalize').disabled = !editable || dirty || shiftDirty || !active.length || missing > 0 || mutationPending || requiresReload;
        get('shift-save').disabled = mode === 'read' || dirty || mutationPending || requiresReload;
        get('shift-discard').hidden = !shiftDirty || mutationPending;
        get('assignment-discard').hidden = !dirty || mutationPending;
        get('assignment-dirty-state').textContent = dirty ? 'Chưa lưu' : 'Đã đồng bộ';
        get('assignment-dirty-state').className = dirty ? 'badge text-bg-warning' : 'badge text-bg-light';
        get('assignment-save-reason').textContent = requiresReload ? 'Trạng thái thao tác chưa chắc chắn. Hãy tải lại ca trước khi tiếp tục.' : mutationPending ? 'Đang đồng bộ dữ liệu…' : !editable ? 'Chỉ ca đang mở mới được sửa phân công.' : shiftDirty ? 'Thông tin ca đang có thay đổi; hãy lưu hoặc hoàn tác phần này trước.' : !kiosksReady ? 'Chưa xác minh được danh sách Kiosk.' : dirty ? 'Có thay đổi chưa lưu; thông tin ca tạm khóa cho đến khi lưu hoặc hoàn tác.' : 'Chưa có thay đổi phân công.';
        get('shift-finalize-reason').textContent = requiresReload ? 'Cần tải lại dữ liệu chính thức trước khi chốt.' : !editable ? 'Chọn ca đang mở để kiểm tra điều kiện chốt.' : dirty || shiftDirty ? 'Hãy lưu hoặc hoàn tác mọi thay đổi trước.' : !active.length ? 'Chưa có phân công đang hoạt động.' : missing ? `Còn ${missing} nhân viên chưa có giờ thực tế.` : 'Đủ điều kiện chốt ca.';
    }

    async function editShift(item = null, requestedMode = item ? (item.status === 1 ? 'edit' : 'read') : 'create') {
        if ((dirty || shiftDirty) && !window.confirm('Có thay đổi chưa lưu. Bỏ các thay đổi này?')) return null;
        const epoch = ++editorEpoch;
        clearErrors(); notice('hr-form-status', '');
        selected = item; mode = requestedMode; assignments = (item?.assignments ?? []).map(row => ({ ...row })); dirty = false; shiftDirty = false; historyLocked = false; requiresReload = false;
        set('shift-name', item?.shiftName); set('shift-date', item?.workDate?.slice(0, 10)); set('shift-start', item?.startTime?.slice(0, 5)); set('shift-end', item?.endTime?.slice(0, 5));
        const locked = mode === 'read';
        get('shift-form-fields').disabled = locked;
        get('assignment-form-fields').disabled = locked;
        ['shift-name', 'shift-date', 'shift-start', 'shift-end'].forEach(id => { get(id).disabled = locked; });
        get('shift-editor-title').textContent = mode === 'create' ? 'Tạo ca mới' : locked ? 'Chi tiết ca' : 'Chỉnh sửa ca';
        get('shift-editor-mode').textContent = mode === 'create' ? 'Tạo mới' : locked ? 'Chỉ xem' : 'Đang chỉnh sửa';
        get('shift-save').textContent = mode === 'create' ? 'Tạo ca' : 'Lưu thay đổi';
        updateDuration();
        get('shift-assignment-section').hidden = mode === 'create';
        renderAssignments();
        if (item && !locked) {
            await loadKiosks();
            const options = await employeeOptions(true, '', assignments);
            if (epoch !== editorEpoch) return false;
            fillEmployeeSelect('shift-employee', 'Chọn nhân viên', options);
            get('shift-kiosk').disabled = !kiosksReady;
        }
        updateActions();
        return true;
    }

    function listFilters() {
        const status = value('shift-status');
        if (!window.BookKioskValidation?.validateDateRange(get('shift-filter-from'), get('shift-filter-to'), {
            owner: 'shift-filter-range',
            message: 'Đến ngày phải sau hoặc cùng ngày bắt đầu.'
        })) throw new FieldError('shift-filter-to', 'Đến ngày phải sau hoặc cùng ngày bắt đầu.');
        return { keyword: value('shift-search'), fromDate: value('shift-filter-from'), toDate: value('shift-filter-to'), status: statuses.indexOf(status) + 1 || '', employeeId: value('shift-employee-filter'), kioskId: value('shift-kiosk-filter') };
    }

    async function loadShiftPage(query, signal) {
        const params = new URLSearchParams(Object.entries(query).filter(([, item]) => item !== ''));
        return request(`/WorkShifts/Data?${params}`, { signal });
    }

    function renderShiftPage(data, filters) {
        const params = new URLSearchParams();
        Object.entries(filters).forEach(([key, item]) => { if (item !== '' && item != null) params.set(key, item); });
        if (data.page > 1) params.set('page', String(data.page));
        history.replaceState(null, '', `${location.pathname}${params.size ? '?' + params : ''}`);
        const createLink = get('shift-create-link');
        if (createLink) createLink.href = `/WorkShifts/Create?returnUrl=${encodeURIComponent(location.pathname + location.search)}`;
        const items = data.items;
        get('shift-total-count').textContent = data.totalCount;
        get('shift-open-count').textContent = items.filter(item => item.status === 1).length;
        get('shift-final-count').textContent = items.filter(item => item.status === 2).length;
        get('shift-incomplete-count').textContent = items.filter(item => item.status === 1 && item.assignments?.some(row => row.isActive && row.workedHours == null)).length;
        table(get('hr-list'), ['Ca', 'Ngày', 'Thời gian', 'Thời lượng', 'Nhân viên', 'Trạng thái'], items,
            item => [item.shiftName, displayDate(item.workDate), `${item.startTime?.slice(0, 5)} – ${item.endTime?.slice(0, 5)}`, durationText(item), String(item.assignments?.filter(row => row.isActive).length ?? 0), statusName(item.status)],
            item => {
                const current = location.pathname + location.search;
                location.href = `/WorkShifts/Edit/${item.workShiftId}?returnUrl=${encodeURIComponent(current)}`;
            },
            item => item.status === 1 ? 'Chỉnh sửa ca' : 'Xem ca',
            item => item.status === 1
                ? { icon: 'fas fa-edit', className: 'btn btn-sm btn-outline-warning', title: 'Chỉnh sửa ca làm' }
                : { icon: 'fas fa-eye', className: 'btn btn-sm btn-outline-primary', title: 'Xem ca làm' });
        notice('hr-list-status', `Đã tải ${items.length} ca.`, false);
    }

    if (pageMode === 'list') {
        const initial = new URLSearchParams(location.search);
        set('shift-search', initial.get('keyword'));
        set('shift-filter-from', initial.get('fromDate'));
        set('shift-filter-to', initial.get('toDate'));
        set('shift-status', statuses[Number(initial.get('status')) - 1] ?? 'Tất cả');
        const initialPage = Math.max(1, Number.parseInt(initial.get('page') ?? '1', 10) || 1);
        const shiftPager = window.CmsPagination.create(get('hr-paging'), {
            loadPage: loadShiftPage, render: renderShiftPage,
            loading: active => { if (active) notice('hr-list-status', 'Đang tải danh sách ca…', false, 0); },
            message: error => notice('hr-list-status', error.message || 'Không tải được danh sách ca.', true, 0)
        });
        get('hr-load').addEventListener('click', event => run(async () => {
            const ok = await shiftPager.reset(listFilters());
            if (ok) document.querySelector('[data-advanced-search-container]')?.dispatchEvent(new CustomEvent('bookkiosk:advanced-search-applied'));
        }, { button: event.currentTarget, statusId: 'hr-list-status' }));
        get('shift-filter-clear').addEventListener('click', event => run(async () => {
            ['shift-search', 'shift-filter-from', 'shift-filter-to', 'shift-employee-filter', 'shift-kiosk-filter', 'shift-employee-filter-search'].forEach(id => set(id, ''));
            set('shift-status', 'Tất cả');
            const ok = await shiftPager.reset(listFilters());
            if (ok) document.querySelector('[data-advanced-search-container]')?.dispatchEvent(new CustomEvent('bookkiosk:advanced-search-applied'));
        }, { button: event.currentTarget, statusId: 'hr-list-status' }));
        ['shift-filter-from', 'shift-filter-to'].forEach(id => get(id).addEventListener('change', () =>
            window.BookKioskValidation?.validateDateRange(get('shift-filter-from'), get('shift-filter-to'), { owner: 'shift-filter-range', message: 'Đến ngày phải sau hoặc cùng ngày bắt đầu.' })));
        get('shift-employee-filter-search').addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => fillEmployeeSelect('shift-employee-filter', 'Tất cả', await employeeOptions(false, event.target.value)), 300));
        run(async () => {
            fillEmployeeSelect('shift-employee-filter', 'Tất cả', await employeeOptions(false));
            set('shift-employee-filter', initial.get('employeeId'));
            await loadKiosks();
            const filter = get('shift-kiosk-filter'); filter.replaceChildren(new Option('Tất cả', '')); kiosks.forEach((label, id) => filter.add(new Option(label, id)));
            set('shift-kiosk-filter', initial.get('kioskId'));
            await shiftPager.go(initialPage, listFilters());
        }, { statusId: 'hr-list-status' });
    } else {
        const navigateBack = () => { if (!(dirty || shiftDirty) || window.confirm('Có thay đổi chưa lưu. Rời trang?')) location.href = returnUrl; };
        const actionOptions = event => {
            const button = event.currentTarget;
            return {
                button,
                mutation: true,
                setBusy: active => { mutationPending = active; updateActions(); },
                isDisabled: () => { updateActions(); return button.disabled; }
            };
        };
        const markUncertain = (error, force = false) => {
            if (!force && error?.status && error.status < 500) return;
            requiresReload = true;
            get('shift-load-actions').hidden = false;
            get('shift-load-retry').textContent = pageMode === 'create' ? 'Kiểm tra danh sách ca' : 'Tải lại ca';
            notice('hr-form-status', pageMode === 'create'
                ? 'Không xác định được ca đã được tạo hay chưa. Hãy kiểm tra danh sách ca trước khi thực hiện lại.'
                : 'Không xác định được thao tác đã được máy chủ ghi nhận hay chưa. Hãy tải lại ca trước khi thử lại.', true, 0);
            updateActions();
        };
        const mutate = async action => {
            let requestAttempted = false;
            let mutationSucceeded = false;
            const mutationRequest = async (url, options) => {
                requestAttempted = true;
                const result = await request(url, options);
                mutationSucceeded = true;
                return result;
            };
            try { return await action(mutationRequest); }
            catch (error) {
                if (mutationSucceeded) markUncertain(error, true);
                else if (requestAttempted) markUncertain(error);
                throw error;
            }
        };
        const authoritativeRecord = async id => {
            const record = await request(`/WorkShifts/Data/${id}`);
            if (Number(record.workShiftId) !== Number(id)) throw new Error('Máy chủ trả về ca làm không khớp yêu cầu.');
            return record;
        };
        const loadRecord = async () => {
            let loaded = false, cancelled = false;
            await run(async () => {
            get('shift-load-actions').hidden = true;
            get('shift-form-fields').disabled = true;
            get('assignment-form-fields').disabled = true;
            const record = await authoritativeRecord(requestedId);
            const applied = await editShift(record);
            cancelled = applied === null;
            loaded = applied === true;
            }, { statusId: 'hr-form-status' });
            if (cancelled) {
                get('shift-load-actions').hidden = !requiresReload;
                updateActions();
                return;
            }
            if (!loaded) {
                selected = null; mode = 'read';
                get('shift-form-fields').disabled = true;
                get('assignment-form-fields').disabled = true;
                get('shift-load-actions').hidden = false;
                updateActions();
            }
        };

        get('hr-cancel').addEventListener('click', navigateBack);
        get('shift-load-retry').addEventListener('click', () => {
            if (pageMode === 'create' && requiresReload) location.href = returnUrl;
            else loadRecord();
        });
        get('shift-discard').addEventListener('click', () => {
            if (!shiftDirty || mutationPending || !window.confirm('Hoàn tác thay đổi thông tin ca chưa lưu?')) return;
            set('shift-name', selected?.shiftName); set('shift-date', selected?.workDate?.slice(0, 10));
            set('shift-start', selected?.startTime?.slice(0, 5)); set('shift-end', selected?.endTime?.slice(0, 5));
            shiftDirty = false; updateDuration(); clearErrors(); updateActions();
        });
        get('assignment-discard').addEventListener('click', () => {
            if (!dirty || mutationPending || !window.confirm('Hoàn tác toàn bộ thay đổi phân công chưa lưu?')) return;
            assignments = (selected?.assignments ?? []).map(row => ({ ...row }));
            dirty = false; historyLocked = false; renderAssignments(); clearErrors(); updateActions();
        });
        ['shift-start', 'shift-end'].forEach(id => get(id).addEventListener('input', updateDuration));
        ['shift-name', 'shift-date', 'shift-start', 'shift-end'].forEach(id =>
            ['input', 'change'].forEach(type => get(id).addEventListener(type, () => {
                shiftDirty = true; updateActions();
            })));
        ['shift-hours', 'shift-minutes'].forEach(id => get(id).addEventListener('input', updateWorkedHoursSummary));
        get('assignment-clear-hours').addEventListener('click', () => setWorkedHours(null));
        get('shift-employee').addEventListener('change', () => {
            const existing = assignments.find(item => item.employeeId === Number(value('shift-employee')));
            setAssignmentHistoryLock(!!existing && !existing.isActive);
        });
        get('shift-kiosk-retry').addEventListener('click', () => run(loadKiosks));
        get('shift-save').addEventListener('click', event => run(() => mutate(async mutationRequest => {
            const shiftName = value('shift-name'), workDate = value('shift-date'), start = value('shift-start'), end = value('shift-end');
            if (!shiftName) throw new FieldError('shift-name', 'Nhập tên ca.'); if (!workDate) throw new FieldError('shift-date', 'Chọn ngày làm việc.'); if (!start) throw new FieldError('shift-start', 'Nhập giờ bắt đầu.'); if (!end || start === end) throw new FieldError('shift-end', 'Giờ kết thúc phải khác giờ bắt đầu.');
            const creating = mode === 'create';
            const saved = await mutationRequest(creating ? '/WorkShifts/Create' : `/WorkShifts/Edit/${selected.workShiftId}`, { payload: { shiftName, workDate, startTime: `${start}:00`, endTime: `${end}:00` } });
            if (creating) {
                if (!Number.isSafeInteger(Number(saved?.workShiftId)) || Number(saved.workShiftId) <= 0)
                    throw new Error('Máy chủ không trả về mã ca vừa tạo hợp lệ. Hãy kiểm tra danh sách ca.');
                location.replace(`/WorkShifts/Edit/${saved.workShiftId}?returnUrl=${encodeURIComponent(returnUrl)}`); return;
            }
            shiftDirty = false;
            const official = await authoritativeRecord(selected.workShiftId);
            await editShift(official, official.status === 1 ? 'edit' : 'read'); notice('hr-form-status', 'Đã lưu ca.');
        }), actionOptions(event)));
        get('assignment-add').addEventListener('click', event => run(() => {
            const employeeId = positiveInt('shift-employee'); if (!employeeId) throw new FieldError('shift-employee', 'Chọn nhân viên.');
            const assignedKioskId = positiveInt('shift-kiosk'); const workedHours = readWorkedHours();
            if (assignedKioskId != null && !kiosks.has(assignedKioskId)) throw new FieldError('shift-kiosk', 'Kiosk không còn hợp lệ.');
            const row = { employeeId, assignedKioskId, workedHours, isActive: get('assignment-active').checked, note: optional('assignment-note'), employeeName: get('shift-employee').selectedOptions[0]?.textContent };
            if (row.isActive && row.assignedKioskId && assignments.some(item => item.employeeId !== employeeId && item.isActive && item.assignedKioskId === row.assignedKioskId)) throw new FieldError('shift-kiosk', 'Kiosk đã có người phụ trách trong ca.');
            const index = assignments.findIndex(item => item.employeeId === employeeId); if (index < 0) assignments.push(row); else assignments[index] = { ...assignments[index], ...row };
            dirty = true; renderAssignments(); notice('hr-form-status', 'Đã đưa nhân viên vào danh sách chưa lưu.');
        }, actionOptions(event)));
        get('assignment-save').addEventListener('click', event => run(() => mutate(async mutationRequest => {
            if (assignments.some(item => item.isActive && item.assignedKioskId != null && !kiosks.has(item.assignedKioskId))) throw new Error('Có phân công dùng Kiosk không còn hợp lệ.');
            await mutationRequest(`/WorkShifts/Assignments/${selected.workShiftId}`, { payload: { assignments: assignments.map(({ employeeId, assignedKioskId, workedHours, isActive, note }) => ({ employeeId, assignedKioskId, workedHours, isActive, note })) } });
            dirty = false;
            const official = await authoritativeRecord(selected.workShiftId);
            await editShift(official, 'edit'); notice('hr-form-status', 'Đã lưu phân công vào ca.');
        }), actionOptions(event)));
        get('shift-finalize').addEventListener('click', event => run(() => mutate(async mutationRequest => {
            if (!window.confirm(`Chốt ca ${selected.shiftName}? Dữ liệu giờ công sẽ chuyển sang chỉ đọc.`)) return;
            await mutationRequest(`/WorkShifts/Finalize/${selected.workShiftId}`, { payload: {} });
            const official = await authoritativeRecord(selected.workShiftId);
            if (official.status !== 2) throw new Error('Máy chủ chưa xác nhận trạng thái Đã chốt. Hãy tải lại ca.');
            await editShift(official, 'read'); notice('hr-form-status', 'Đã chốt ca.');
        }), actionOptions(event)));
        get('shift-employee-search').addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => {
            const epoch = ++employeeLookupEpoch;
            const options = await employeeOptions(true, event.target.value, assignments);
            if (epoch === employeeLookupEpoch && !mutationPending) fillEmployeeSelect('shift-employee', 'Chọn nhân viên', options);
        }, 300));
        window.addEventListener('beforeunload', event => { if (dirty || shiftDirty || mutationPending) { event.preventDefault(); event.returnValue = ''; } });
        if (pageMode === 'create') editShift(null, 'create'); else if (requestedId > 0) loadRecord();
    }
})();
