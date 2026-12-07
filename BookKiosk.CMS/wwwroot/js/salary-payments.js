(() => {
    'use strict';
    const hr = window.BookKioskHR;
    if (!hr || hr.root.dataset.hrPage !== 'salary') return;
    const { get, set, value, request, lookupAll, run, table, notice, clearErrors, FieldError } = hr;
    const admin = hr.root.dataset.hrAdmin !== 'false';
    const pageMode = hr.root.dataset.hrMode ?? 'list';
    const requestedId = Number(hr.root.dataset.salaryPaymentId || 0);
    const returnUrl = hr.root.dataset.returnUrl || '/SalaryPayments';
    const employmentTypes = ['Toàn thời gian', 'Bán thời gian'];
    const statuses = ['Nháp', 'Đã trả'];
    let selected = null, detailVerified = false;
    let employeeLookupEpoch = 0;

    const name = (choices, key) => choices[Number(key) - 1] ?? 'Không xác định';
    const optional = id => value(id) || null;
    const positiveInt = id => { const raw = value(id), number = Number(raw); if (!raw || !Number.isInteger(number) || number < 1) throw new FieldError(id, 'Nhập số nguyên dương hợp lệ.'); return number; };
    const money = (id, fallback = null) => {
        const result = window.BookKioskMoneyInput?.getValue(get(id), { nullable: fallback == null, exact: true });
        if (!result?.valid) throw new FieldError(id, result?.message || 'Số tiền không hợp lệ.');
        return result.value ?? fallback;
    };
    const vnd = amount => {
        if (amount == null || amount === '') return '—';
        const formatted = window.BookKioskMoneyInput?.formatExact(amount);
        return formatted ? `${formatted} đ` : '—';
    };

    async function employeeOptions(activeOnly, keyword = '', retained = null) {
        const data = await lookupAll('/Employees/Lookup', { keyword, isActive: activeOnly ? true : '' });
        const options = new Map();
        if (retained?.employeeId) options.set(retained.employeeId, `${retained.employeeCode} — ${retained.employeeName}`);
        data.forEach(item => options.set(item.employeeId, `${item.employeeCode} — ${item.fullName}`));
        return options;
    }

    function fillEmployees(id, title, records) {
        const select = get(id); select.replaceChildren(new Option(title, ''));
        records.forEach((label, employeeId) => select.add(new Option(label, employeeId)));
    }

    function salaryDetail(item) {
        const panel = get('salary-detail'); panel.replaceChildren(); if (!item) return;
        const list = document.createElement('dl'); list.className = 'row mb-0';
        [
            ['Nhân viên / kỳ', `${item.employeeCode} – ${item.employeeName} – ${item.payMonth}/${item.payYear}`],
            ['Trạng thái', name(statuses, item.status)],
            ['Lương cơ bản đã ghi nhận', vnd(item.baseSalarySnapshot)],
            ['Giờ thực tế / đơn giá', `${item.workedHoursSnapshot ?? '—'} / ${vnd(item.hourlyRateSnapshot)}`],
            ['Phụ cấp', vnd(item.allowanceAmount)], ['Khấu trừ', vnd(item.deductionAmount)],
            ['Thực nhận', vnd(item.netSalary)], ['Thời điểm ghi nhận (UTC)', item.paidAt ?? '—'], ['Ghi chú', item.note ?? '—']
        ].forEach(([term, info]) => { const dt = document.createElement('dt'), dd = document.createElement('dd'); dt.className = 'col-sm-5'; dd.className = 'col-sm-7'; dt.textContent = term; dd.textContent = info; list.append(dt, dd); });
        panel.append(list);
    }

    async function editSalary(item = null) {
        clearErrors(); notice('hr-form-status', ''); selected = item; detailVerified = !!item; salaryDetail(item);
        const paid = !!item && item.status !== 1;
        get('salary-form-fields').classList.toggle('d-none', paid);
        get('salary-form-fields').disabled = paid;
        if (pageMode === 'create') {
            set('salary-employee', item?.employeeId); set('salary-draft-month', item?.payMonth); set('salary-draft-year', item?.payYear);
        }
        set('salary-allowance', item?.allowanceAmount); set('salary-deduction', item?.deductionAmount); set('salary-note', item?.note);
        get('salary-pay').disabled = !detailVerified || paid;
        get('salary-editor-title').textContent = item ? 'Chi tiết phiếu lương' : 'Tạo phiếu lương nháp';
        get('hr-editor').hidden = false;
    }

    function filters() {
        const month = value('salary-month'), year = value('salary-year');
        if (month && (!/^\d+$/.test(month) || Number(month) < 1 || Number(month) > 12)) throw new FieldError('salary-month', 'Tháng phải là số nguyên từ 1 đến 12.');
        if (year && (!/^\d+$/.test(year) || Number(year) < 2000 || Number(year) > 2100)) throw new FieldError('salary-year', 'Năm phải là số nguyên từ 2000 đến 2100.');
        if (!window.BookKioskValidation?.validateDateRange(get('salary-paid-from'), get('salary-paid-to'), {
            owner: 'salary-paid-range',
            message: 'Ngày trả đến phải sau hoặc cùng ngày trả từ.'
        })) throw new FieldError('salary-paid-to', 'Ngày trả đến phải sau hoặc cùng ngày trả từ.');
        const netSalaryMin = money('salary-net-min');
        const netSalaryMax = money('salary-net-max');
        if (netSalaryMin != null && netSalaryMax != null
            && window.BookKioskValidation?.compareCanonicalIntegers(netSalaryMin, netSalaryMax) > 0)
            throw new FieldError('salary-net-max', 'Thực nhận đến phải lớn hơn hoặc bằng thực nhận từ.');
        const data = { keyword: value('salary-search'), payMonth: month, payYear: year, netSalaryMin, netSalaryMax, paidFrom: value('salary-paid-from'), paidTo: value('salary-paid-to') };
        if (admin) Object.assign(data, { employeeId: value('salary-employee-filter'), employmentType: employmentTypes.indexOf(value('salary-employment-type')) + 1 || '', status: statuses.indexOf(value('salary-status')) + 1 || '' });
        return data;
    }

    async function loadSalaryPage(query, signal) {
        const params = new URLSearchParams(Object.entries(query).filter(([, item]) => item !== '' && item !== null && item !== undefined));
        return request(`/SalaryPayments/Data?${params}`, { signal });
    }

    function renderSalaryPage(data, filters) {
        const params = new URLSearchParams();
        Object.entries(filters).forEach(([key, item]) => { if (item !== '' && item != null) params.set(key, item); });
        if (data.page > 1) params.set('page', String(data.page));
        history.replaceState(null, '', `${location.pathname}${params.size ? '?' + params : ''}`);
        const createLink = get('salary-create-link');
        if (createLink) createLink.href = `/SalaryPayments/Create?returnUrl=${encodeURIComponent(location.pathname + location.search)}`;
        table(get('hr-list'), ['Kỳ', 'Mã NV', 'Họ tên', 'Loại', 'Lương cơ bản', 'Phụ cấp', 'Khấu trừ', 'Thực nhận', 'Trạng thái'], data.items,
            item => [`${item.payMonth}/${item.payYear}`, item.employeeCode, item.employeeName, name(employmentTypes, item.employmentTypeSnapshot), vnd(item.baseSalarySnapshot), vnd(item.allowanceAmount), vnd(item.deductionAmount), vnd(item.netSalary), name(statuses, item.status)],
            item => {
                if (!admin) { salaryDetail(item); return; }
                const current = location.pathname + location.search;
                location.href = `/SalaryPayments/Edit/${item.salaryPaymentId}?returnUrl=${encodeURIComponent(current)}`;
            },
            item => admin && item.status === 1 ? 'Chỉnh sửa phiếu lương' : 'Xem phiếu lương',
            item => admin && item.status === 1
                ? { icon: 'fas fa-edit', className: 'btn btn-sm btn-outline-warning', title: 'Chỉnh sửa phiếu lương' }
                : { icon: 'fas fa-eye', className: 'btn btn-sm btn-outline-primary', title: 'Xem phiếu lương' });
        notice('hr-list-status', `Đã tải ${data.items.length} phiếu lương.`, false);
    }

    if (pageMode === 'list') {
        const initial = new URLSearchParams(location.search);
        set('salary-search', initial.get('keyword'));
        set('salary-month', initial.get('payMonth'));
        set('salary-year', initial.get('payYear'));
        set('salary-net-min', initial.get('netSalaryMin'));
        set('salary-net-max', initial.get('netSalaryMax'));
        set('salary-paid-from', initial.get('paidFrom'));
        set('salary-paid-to', initial.get('paidTo'));
        if (admin) {
            set('salary-status', statuses[Number(initial.get('status')) - 1] ?? 'Tất cả');
            set('salary-employment-type', employmentTypes[Number(initial.get('employmentType')) - 1] ?? 'Tất cả');
        }
        const initialPage = Math.max(1, Number.parseInt(initial.get('page') ?? '1', 10) || 1);
        const salaryPager = window.CmsPagination.create(get('hr-paging'), {
            loadPage: loadSalaryPage, render: renderSalaryPage,
            loading: active => { if (active) notice('hr-list-status', 'Đang tải danh sách phiếu lương…', false, 0); },
            message: error => notice('hr-list-status', error.message || 'Không tải được danh sách phiếu lương.', true, 0)
        });
        const applyFilters = async () => {
            const ok = await salaryPager.reset(filters());
            if (ok) document.querySelector('[data-advanced-search-container]')?.dispatchEvent(new CustomEvent('bookkiosk:advanced-search-applied'));
        };
        get('hr-load').addEventListener('click', event => run(applyFilters, { button: event.currentTarget, statusId: 'hr-list-status' }));
        get('salary-filter-reset').addEventListener('click', event => run(async () => {
            ['salary-search', 'salary-month', 'salary-year', 'salary-net-min', 'salary-net-max', 'salary-paid-from', 'salary-paid-to'].forEach(id => set(id, ''));
            if (admin) {
                ['salary-employee-filter', 'salary-employee-filter-search'].forEach(id => set(id, ''));
                set('salary-status', 'Tất cả'); set('salary-employment-type', 'Tất cả');
            }
            await applyFilters();
        }, { button: event.currentTarget, statusId: 'hr-list-status' }));
        ['salary-paid-from', 'salary-paid-to'].forEach(id => get(id).addEventListener('change', () =>
            window.BookKioskValidation?.validateDateRange(get('salary-paid-from'), get('salary-paid-to'), { owner: 'salary-paid-range', message: 'Ngày trả đến phải sau hoặc cùng ngày trả từ.' })));
        if (admin) get('salary-employee-filter-search').addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => fillEmployees('salary-employee-filter', 'Tất cả', await employeeOptions(false, event.target.value)), 300));
        run(async () => {
            if (admin) {
                fillEmployees('salary-employee-filter', 'Tất cả', await employeeOptions(false));
                set('salary-employee-filter', initial.get('employeeId'));
            }
            await salaryPager.go(initialPage, filters());
        }, { statusId: 'hr-list-status' });
    } else if (admin) {
        const isCreatePage = pageMode === 'create';
        const isEditPage = pageMode === 'edit';
        let dirty = false, mutationPending = false, requiresReload = false, detailLoaded = isCreatePage;
        const updateActions = () => {
            const paid = !!selected && selected.status !== 1;
            const editorUnavailable = mutationPending || requiresReload || !detailLoaded ||
                (isEditPage && (!selected || Number(selected.salaryPaymentId) !== requestedId));
            get('salary-form-fields').disabled = paid || editorUnavailable;
            get('salary-save').disabled = paid || editorUnavailable;
            get('salary-pay').disabled = paid || editorUnavailable || !detailVerified || dirty;
        };
        const mutationOptions = event => {
            const button = event.currentTarget;
            return {
                button,
                mutation: true,
                setBusy: active => { mutationPending = active; updateActions(); },
                isDisabled: () => { updateActions(); return button.disabled; }
            };
        };
        const authoritativeRecord = async id => {
            const record = await request(`/SalaryPayments/Data/${id}`);
            if (Number(record.salaryPaymentId) !== Number(id)) throw new Error('Máy chủ trả về phiếu lương không khớp yêu cầu.');
            return record;
        };
        const requireReload = (message, error = null) => {
            requiresReload = true; detailVerified = false;
            get('salary-conflict-message').textContent = message;
            get('salary-conflict-reload').textContent = isCreatePage ? 'Kiểm tra danh sách phiếu lương' : 'Tải lại phiếu lương';
            get('salary-conflict-actions').hidden = false;
            updateActions();
            if (error) error.message = message;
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
                const recoveryMessage = isCreatePage
                        ? 'Không xác định được phiếu lương đã được tạo hay chưa. Hãy kiểm tra danh sách phiếu lương trước khi thực hiện lại.'
                        : 'Không xác định được thao tác đã được máy chủ ghi nhận hay chưa. Hãy tải lại phiếu lương trước khi thử lại.';
                if (mutationSucceeded) requireReload(recoveryMessage, error);
                else if (requestAttempted && (!error?.status || error.status >= 500)) requireReload(recoveryMessage, error);
                throw error;
            }
        };
        const loadRecord = async () => {
            let loaded = false;
            detailLoaded = false;
            updateActions();
            await run(async () => {
                get('salary-load-actions').hidden = true;
                get('salary-form-fields').disabled = true;
                get('salary-pay').disabled = true;
                const record = await authoritativeRecord(requestedId);
                requiresReload = false; get('salary-conflict-actions').hidden = true;
                await editSalary(record); dirty = false; detailLoaded = true; loaded = true; updateActions();
            }, { statusId: 'hr-form-status' });
            if (!loaded) {
                selected = null; detailVerified = false; detailLoaded = false;
                salaryDetail(null);
                get('salary-pay').disabled = true;
                get('salary-form-fields').disabled = true;
                get('salary-load-actions').hidden = false;
                updateActions();
            }
        };
        const loadCreate = async () => {
            let loaded = false;
            detailLoaded = false;
            updateActions();
            await run(async () => {
                get('salary-load-actions').hidden = true;
                get('salary-form-fields').disabled = true;
                fillEmployees('salary-employee', 'Chọn nhân viên', await employeeOptions(true));
                await editSalary(); dirty = false; detailLoaded = true; loaded = true; updateActions();
            }, { statusId: 'hr-form-status' });
            if (!loaded) { detailLoaded = false; get('salary-load-actions').hidden = false; updateActions(); }
        };
        get('hr-cancel').addEventListener('click', () => { if (!dirty || window.confirm('Có thay đổi chưa lưu. Rời trang?')) location.href = returnUrl; });
        get('salary-load-retry').addEventListener('click', pageMode === 'create' ? loadCreate : loadRecord);
        get('salary-conflict-reload').addEventListener('click', async event => {
            if (isCreatePage) { location.href = returnUrl; return; }
            if (!isEditPage) return;
            if (dirty && !window.confirm('Tải lại sẽ bỏ các thay đổi phiếu lương chưa lưu. Tiếp tục?')) return;
            await run(async () => {
                const record = await authoritativeRecord(requestedId);
                requiresReload = false; dirty = false; get('salary-conflict-actions').hidden = true;
                await editSalary(record); detailLoaded = true; updateActions();
                notice('hr-form-status', record.status === 1
                    ? 'Đã tải dữ liệu mới nhất. Vui lòng kiểm tra lại số tiền thực nhận trước khi xác nhận.'
                    : 'Phiếu lương đã được ghi nhận Đã trả và chuyển sang chỉ đọc.', false, 0);
            }, { button: event.currentTarget, mutation: true, setBusy: active => { mutationPending = active; updateActions(); }, isDisabled: () => mutationPending });
        });
        [...(pageMode === 'create' ? ['salary-employee', 'salary-draft-month', 'salary-draft-year'] : []), 'salary-allowance', 'salary-deduction', 'salary-note'].forEach(id =>
            ['input', 'change'].forEach(type => get(id).addEventListener(type, () => {
                dirty = true; detailVerified = false; updateActions();
            })));
        get('salary-save').addEventListener('click', event => run(() => mutate(async mutationRequest => {
            if (isEditPage && (!detailLoaded || !selected || Number(selected.salaryPaymentId) !== requestedId))
                throw new Error('Chưa tải được phiếu lương cần chỉnh sửa. Hãy tải lại dữ liệu trước.');
            const payload = { allowanceAmount: money('salary-allowance', '0'), deductionAmount: money('salary-deduction', '0'), note: optional('salary-note') };
            if (isCreatePage) {
                payload.employeeId = positiveInt('salary-employee'); payload.payMonth = positiveInt('salary-draft-month'); payload.payYear = positiveInt('salary-draft-year');
                if (payload.payMonth > 12) throw new FieldError('salary-draft-month', 'Tháng phải từ 1 đến 12.');
                if (payload.payYear < 2000 || payload.payYear > 2100) throw new FieldError('salary-draft-year', 'Năm phải từ 2000 đến 2100.');
            }
            const creating = isCreatePage;
            const saved = await mutationRequest(creating ? '/SalaryPayments/Create' : `/SalaryPayments/Edit/${selected.salaryPaymentId}`, { payload });
            if (creating) {
                if (!Number.isSafeInteger(Number(saved?.salaryPaymentId)) || Number(saved.salaryPaymentId) <= 0)
                    throw new Error('Máy chủ không trả về mã phiếu lương vừa tạo hợp lệ. Hãy kiểm tra danh sách phiếu lương.');
                location.replace(`/SalaryPayments/Edit/${saved.salaryPaymentId}?returnUrl=${encodeURIComponent(returnUrl)}`); return;
            }
            const official = await authoritativeRecord(selected.salaryPaymentId);
            dirty = false; requiresReload = false; await editSalary(official); updateActions();
            notice('hr-form-status', 'Đã lưu phiếu nháp. Kiểm tra số thực nhận trước khi ghi nhận đã trả.');
        }), mutationOptions(event)));
        get('salary-pay').addEventListener('click', event => run(() => mutate(async mutationRequest => {
            if (!selected || selected.status !== 1 || !detailVerified || dirty) return;
            if (!/^[0-9A-F]{64}$/.test(selected.confirmationRevision ?? '')) throw new Error('Phiếu thiếu phiên bản xác nhận. Hãy tải lại và kiểm tra.');
            if (!window.confirm(`Ghi nhận đã trả cho ${selected.employeeName}, kỳ ${selected.payMonth}/${selected.payYear}, số tiền ${vnd(selected.netSalary)}?`)) return;
            let saved;
            try { saved = await mutationRequest(`/SalaryPayments/Pay/${selected.salaryPaymentId}`, { payload: { confirmationRevision: selected.confirmationRevision } }); }
            catch (error) {
                if (error.status === 409) requireReload('Phiếu lương đã được thay đổi. Vui lòng tải lại dữ liệu và kiểm tra số tiền thực nhận trước khi xác nhận trả lương.', error);
                throw error;
            }
            if (!Number.isSafeInteger(Number(saved?.salaryPaymentId)) || Number(saved.salaryPaymentId) <= 0)
                throw new Error('Máy chủ không trả về mã phiếu lương hợp lệ. Hãy tải lại phiếu lương.');
            const official = await authoritativeRecord(saved.salaryPaymentId);
            dirty = false; requiresReload = false; await editSalary(official); updateActions(); notice('hr-form-status', 'Đã ghi nhận trả lương.');
        }), mutationOptions(event)));
        if (pageMode === 'create') get('salary-employee-search').addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => {
            const epoch = ++employeeLookupEpoch;
            const options = await employeeOptions(true, event.target.value);
            if (epoch === employeeLookupEpoch && !mutationPending) fillEmployees('salary-employee', 'Chọn nhân viên', options);
        }, 300));
        window.addEventListener('beforeunload', event => { if (dirty || mutationPending) { event.preventDefault(); event.returnValue = ''; } });
        if (pageMode === 'create') loadCreate();
        else if (requestedId > 0) loadRecord();
    }
})();
