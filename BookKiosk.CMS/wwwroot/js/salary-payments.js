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
        get('hr-editor').querySelector('fieldset').disabled = paid;
        set('salary-employee', item?.employeeId); set('salary-draft-month', item?.payMonth); set('salary-draft-year', item?.payYear);
        set('salary-allowance', item?.allowanceAmount); set('salary-deduction', item?.deductionAmount); set('salary-note', item?.note);
        ['salary-employee', 'salary-draft-month', 'salary-draft-year'].forEach(id => { get(id).disabled = !!item; });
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

    function renderSalaryPage(data) {
        table(get('hr-list'), ['Kỳ', 'Mã NV', 'Họ tên', 'Loại', 'Lương cơ bản', 'Phụ cấp', 'Khấu trừ', 'Thực nhận', 'Trạng thái'], data.items,
            item => [`${item.payMonth}/${item.payYear}`, item.employeeCode, item.employeeName, name(employmentTypes, item.employmentTypeSnapshot), vnd(item.baseSalarySnapshot), vnd(item.allowanceAmount), vnd(item.deductionAmount), vnd(item.netSalary), name(statuses, item.status)],
            item => {
                if (!admin) { salaryDetail(item); return; }
                const current = location.pathname + location.search;
                location.href = `/SalaryPayments/Edit/${item.salaryPaymentId}?returnUrl=${encodeURIComponent(current)}`;
            },
            item => admin && item.status === 1 ? 'Chỉnh sửa phiếu lương' : 'Xem phiếu lương',
            item => admin && item.status === 1
                ? { icon: 'bi bi-pencil-square', className: 'btn btn-sm btn-outline-warning', title: 'Chỉnh sửa phiếu lương' }
                : { icon: 'bi bi-eye', className: 'btn btn-sm btn-outline-primary', title: 'Xem phiếu lương' });
        notice('hr-list-status', `Đã tải ${data.items.length} phiếu lương.`, false);
    }

    if (pageMode === 'list') {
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
            if (admin) fillEmployees('salary-employee-filter', 'Tất cả', await employeeOptions(false));
            await salaryPager.reset(filters());
        }, { statusId: 'hr-list-status' });
    } else if (admin) {
        let dirty = false;
        const loadRecord = () => run(async () => {
            get('salary-load-actions').hidden = true;
            get('salary-form-fields').disabled = true;
            const record = await request(`/SalaryPayments/Data/${requestedId}`);
            if (Number(record.salaryPaymentId) !== requestedId) throw new Error('Máy chủ trả về phiếu lương không khớp yêu cầu.');
            await editSalary(record); dirty = false;
        }).then(() => { if (pageMode === 'edit' && !selected) get('salary-load-actions').hidden = false; });
        get('hr-cancel').addEventListener('click', () => { if (!dirty || window.confirm('Có thay đổi chưa lưu. Rời trang?')) location.href = returnUrl; });
        get('salary-load-retry').addEventListener('click', loadRecord);
        ['salary-allowance', 'salary-deduction', 'salary-note'].forEach(id => get(id).addEventListener('input', () => { dirty = true; detailVerified = false; get('salary-pay').disabled = true; }));
        get('salary-save').addEventListener('click', event => run(async () => {
            const payload = { allowanceAmount: money('salary-allowance', '0'), deductionAmount: money('salary-deduction', '0'), note: optional('salary-note') };
            if (!selected) {
                payload.employeeId = positiveInt('salary-employee'); payload.payMonth = positiveInt('salary-draft-month'); payload.payYear = positiveInt('salary-draft-year');
                if (payload.payMonth > 12) throw new FieldError('salary-draft-month', 'Tháng phải từ 1 đến 12.');
                if (payload.payYear < 2000 || payload.payYear > 2100) throw new FieldError('salary-draft-year', 'Năm phải từ 2000 đến 2100.');
            }
            const creating = !selected;
            const saved = await request(creating ? '/SalaryPayments/Create' : `/SalaryPayments/Edit/${selected.salaryPaymentId}`, { payload });
            dirty = false;
            if (creating) { location.replace(`/SalaryPayments/Edit/${saved.salaryPaymentId}?returnUrl=${encodeURIComponent(returnUrl)}`); return; }
            await editSalary(saved); notice('hr-form-status', 'Đã lưu phiếu nháp. Kiểm tra số thực nhận trước khi ghi nhận đã trả.');
        }, { button: event.currentTarget }));
        get('salary-pay').addEventListener('click', event => run(async () => {
            if (!selected || selected.status !== 1 || !detailVerified || dirty) return;
            if (!/^[0-9A-F]{64}$/.test(selected.confirmationRevision ?? '')) throw new Error('Phiếu thiếu phiên bản xác nhận. Hãy tải lại và kiểm tra.');
            if (!window.confirm(`Ghi nhận đã trả cho ${selected.employeeName}, kỳ ${selected.payMonth}/${selected.payYear}, số tiền ${vnd(selected.netSalary)}?`)) return;
            let saved;
            try { saved = await request(`/SalaryPayments/Pay/${selected.salaryPaymentId}`, { payload: { confirmationRevision: selected.confirmationRevision } }); }
            catch (error) { if (error.status === 409) { detailVerified = false; get('salary-pay').disabled = true; } throw error; }
            dirty = false; await editSalary(saved); notice('hr-form-status', 'Đã ghi nhận trả lương.');
        }, { button: event.currentTarget }));
        get('salary-employee-search').addEventListener('input', window.BookKioskAdvancedSearch.debounce(async event => fillEmployees('salary-employee', 'Chọn nhân viên', await employeeOptions(true, event.target.value, selected)), 300));
        window.addEventListener('beforeunload', event => { if (dirty) { event.preventDefault(); event.returnValue = ''; } });
        run(async () => {
            fillEmployees('salary-employee', 'Chọn nhân viên', await employeeOptions(true));
            if (pageMode === 'create') { await editSalary(); dirty = false; }
            else if (requestedId > 0) await loadRecord();
        });
    }
})();
