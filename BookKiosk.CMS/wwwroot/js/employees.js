(() => {
    'use strict';
    const hr = window.BookKioskHR;
    if (!hr || hr.root.dataset.hrPage !== 'employees') return;

    const { get, set, value, request, run, table, notice, clearErrors, FieldError } = hr;
    const employmentTypes = ['Toàn thời gian', 'Bán thời gian'];
    const roleNames = { 1: 'Quản trị viên', 2: 'Nhân viên', 3: 'Quản lý', Admin: 'Quản trị viên', Staff: 'Nhân viên', Manager: 'Quản lý' };
    let selectedEmployee = null;
    let selectedAccount = null;
    let employeePage = 1;
    let accountPage = 1;
    let employeeRequest;
    let accountRequest;
    let loadVersion = 0;
    let accountVersion = 0;
    const modal = window.bootstrap?.Modal.getOrCreateInstance(get('employee-account-modal'));

    const typeIndex = text => employmentTypes.indexOf(text) + 1 || 0;
    const typeName = key => employmentTypes[Number(key) - 1] ?? 'Không xác định';
    const optional = id => value(id) || null;
    const money = id => {
        const result = window.BookKioskMoneyInput?.getValue(get(id), { nullable: true, exact: true });
        if (!result?.valid) throw new FieldError(id === 'employee-base-rate' ? 'currentBaseSalary' : 'hourlyRate', result?.message || 'Số tiền không hợp lệ.');
        return result.value;
    };
    const accountLabel = account => account
        ? `${account.username} — ${account.fullName} · ${roleNames[account.role] ?? 'Vai trò không xác định'} · ${account.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'}`
        : 'Chưa liên kết tài khoản';

    function filters() {
        const type = value('employee-type');
        const status = value('employee-status');
        return {
            keyword: value('employee-search'),
            employmentType: type === employmentTypes[0] ? 1 : type === employmentTypes[1] ? 2 : '',
            isActive: status === 'Đang hoạt động' ? true : status === 'Đã vô hiệu hóa' ? false : '',
            page: employeePage,
            pageSize: 10
        };
    }

    async function loadEmployees() {
        employeeRequest?.abort();
        employeeRequest = new AbortController();
        const version = ++loadVersion;
        const query = new URLSearchParams(Object.entries(filters()).filter(([, item]) => item !== '')).toString();
        notice('hr-list-status', 'Đang tải danh sách nhân viên…', false, 0);
        const data = await request(`/Employees/Data?${query}`, { signal: employeeRequest.signal });
        if (version !== loadVersion) return;
        if (!Array.isArray(data.items)) throw new Error('API nhân viên không trả danh sách hợp lệ.');
        get('employee-result-count').textContent = `${data.totalCount} nhân viên`;
        table(get('hr-list'), ['Mã', 'Họ tên', 'Chức vụ', 'Loại', 'Tài khoản', 'Trạng thái'], data.items,
            item => [item.employeeCode, item.fullName, item.position, typeName(item.employmentType), accountLabel(item.account), item.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'],
            (item, button) => run(() => editEmployee(item, button), { button }));
        get('hr-paging').hidden = false;
        get('hr-page-number').textContent = `Trang ${data.page} · ${data.totalCount} mục`;
        get('hr-prev').disabled = data.page <= 1;
        get('hr-next').disabled = !data.hasNextPage;
        notice('hr-list-status', `Đã tải ${data.items.length} nhân viên.`, false);
    }

    function toggleRate() {
        const type = value('employee-form-type');
        const monthly = type === employmentTypes[0];
        const hourly = type === employmentTypes[1];
        get('employee-base-rate').closest('.col-12').hidden = !monthly;
        get('employee-hourly-rate').closest('.col-12').hidden = !hourly;
        get('employee-base-rate').disabled = !monthly;
        get('employee-hourly-rate').disabled = !hourly;
    }

    function showSelectedAccount() {
        const target = get('employee-selected-account');
        target.hidden = !selectedAccount;
        target.className = 'alert alert-secondary';
        target.textContent = selectedAccount ? `Tài khoản sẽ liên kết: ${accountLabel(selectedAccount)}` : '';
    }

    function setAccountMode(mode) {
        get(`employee-account-${mode}`).checked = true;
        get('employee-account-picker').hidden = mode !== 'existing';
        if (mode === 'none') { selectedAccount = null; showSelectedAccount(); }
        if (mode === 'existing') run(loadAccounts);
        if (mode === 'create') modal?.show();
    }

    async function editEmployee(item = null, opener = null) {
        clearErrors();
        notice('hr-form-status', '');
        selectedEmployee = item;
        const fields = { 'employee-code': 'employeeCode', 'employee-name': 'fullName', 'employee-position': 'position', 'employee-phone': 'phoneNumber', 'employee-email': 'email', 'employee-base-rate': 'currentBaseSalary', 'employee-hourly-rate': 'hourlyRate' };
        Object.entries(fields).forEach(([id, property]) => set(id, item?.[property]));
        set('employee-hire-date', item?.hireDate?.slice(0, 10));
        set('employee-form-type', item ? typeName(item.employmentType) : '');
        selectedAccount = item?.account ?? null;
        const current = get('employee-current-account');
        current.hidden = !item?.account;
        current.className = item?.account?.isActive ? 'alert alert-info' : 'alert alert-warning';
        current.textContent = item?.account ? `Liên kết hiện tại: ${accountLabel(item.account)}` : '';
        setAccountMode(item?.account ? 'existing' : 'none');
        showSelectedAccount();
        toggleRate();
        get('employee-disable').disabled = !item;
        get('employee-disable').textContent = item?.isActive === false ? 'Kích hoạt lại' : 'Vô hiệu hóa';
        get('employee-editor-title').textContent = item ? 'Chỉnh sửa nhân viên' : 'Thêm nhân viên';
        get('hr-editor').hidden = false;
        get('hr-editor').dataset.opener = opener?.dataset.employeeId ?? '';
        get('hr-editor').scrollIntoView({ block: 'start', behavior: 'smooth' });
    }

    async function loadAccounts() {
        accountRequest?.abort();
        accountRequest = new AbortController();
        const version = ++accountVersion;
        const params = new URLSearchParams({ keyword: value('employee-account-search'), page: accountPage, pageSize: 10 });
        if (selectedEmployee?.employeeId) params.set('currentEmployeeId', selectedEmployee.employeeId);
        const data = await request(`/Employees/Accounts?${params}`, { signal: accountRequest.signal });
        if (version !== accountVersion) return;
        const results = get('employee-account-results');
        results.replaceChildren();
        if (!data.items?.length) results.textContent = 'Không có tài khoản đang hoạt động và chưa liên kết phù hợp.';
        for (const account of data.items ?? []) {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'list-group-item list-group-item-action';
            button.setAttribute('role', 'option');
            button.setAttribute('aria-selected', String(selectedAccount?.userId === account.userId));
            button.textContent = accountLabel(account);
            button.disabled = !account.isEligible;
            button.addEventListener('click', () => { selectedAccount = account; showSelectedAccount(); loadAccounts(); });
            results.append(button);
        }
        get('employee-account-paging').hidden = false;
        get('employee-account-page').textContent = `Trang ${data.page}`;
        get('employee-account-prev').disabled = data.page <= 1;
        get('employee-account-next').disabled = !data.hasNextPage;
    }

    function validateEmployee() {
        const employeeCode = value('employee-code');
        const fullName = value('employee-name');
        const position = value('employee-position');
        const employmentType = typeIndex(value('employee-form-type'));
        if (!employeeCode || employeeCode.length > 50) throw new FieldError('employeeCode', 'Nhập mã nhân viên, tối đa 50 ký tự.');
        if (!fullName || fullName.length > 255) throw new FieldError('fullName', 'Nhập họ tên, tối đa 255 ký tự.');
        if (!position) throw new FieldError('position', 'Nhập chức vụ.');
        if (!get('employee-email').checkValidity()) throw new FieldError('email', 'Nhập email đúng định dạng.');
        if (!employmentType) throw new FieldError('employmentType', 'Chọn loại làm việc.');
        const hireDate = optional('employee-hire-date');
        return {
            employeeCode, fullName, position, employmentType,
            userId: selectedAccount?.userId ?? null,
            email: optional('employee-email'), phoneNumber: optional('employee-phone'),
            hireDate: hireDate ? `${hireDate}T00:00:00` : null,
            currentBaseSalary: employmentType === 1 ? money('employee-base-rate') : null,
            hourlyRate: employmentType === 2 ? money('employee-hourly-rate') : null
        };
    }

    async function saveEmployee() {
        clearErrors();
        const payload = validateEmployee();
        const oldUserId = selectedEmployee?.userId ?? null;
        if (selectedEmployee && oldUserId !== payload.userId) {
            const verb = oldUserId && payload.userId ? 'thay thế' : payload.userId ? 'liên kết' : 'gỡ liên kết';
            if (!window.confirm(`Bạn sắp ${verb} tài khoản đăng nhập. Thay đổi này ảnh hưởng quyền xem phiếu lương cá nhân. Tiếp tục?`)) return;
        }
        const url = selectedEmployee ? `/Employees/Edit/${selectedEmployee.employeeId}` : '/Employees/Create';
        const saved = await request(url, { payload });
        await editEmployee(saved);
        employeePage = 1;
        await loadEmployees();
        notice('hr-form-status', 'Đã lưu hồ sơ nhân viên.');
    }

    async function createAccount() {
        const modalElement = get('employee-account-modal');
        clearErrors(modalElement);
        const payload = { username: value('account-username'), fullName: value('account-full-name'), role: value('account-role'), password: value('account-password'), confirmPassword: value('account-confirm-password') };
        if (payload.password !== payload.confirmPassword) throw new FieldError('confirmPassword', 'Mật khẩu xác nhận không khớp.');
        const account = await request('/Employees/Accounts/Create', { payload });
        selectedAccount = account;
        get('account-password').value = '';
        get('account-confirm-password').value = '';
        get('employee-account-existing').checked = true;
        get('employee-account-picker').hidden = false;
        showSelectedAccount();
        modal?.hide();
        notice('hr-form-status', 'Đã tạo và chọn tài khoản. Hãy lưu hồ sơ nhân viên để hoàn tất liên kết.');
    }

    get('employee-form-type').addEventListener('change', toggleRate);
    get('hr-new').addEventListener('click', () => run(() => editEmployee()));
    get('hr-cancel').addEventListener('click', () => { get('hr-editor').hidden = true; notice('hr-form-status', ''); });
    get('hr-load').addEventListener('click', () => run(async () => { employeePage = 1; await loadEmployees(); }, { statusId: 'hr-list-status' }));
    get('employee-filter-reset').addEventListener('click', () => { set('employee-search', ''); set('employee-type', 'Tất cả'); set('employee-status', 'Tất cả'); employeePage = 1; run(loadEmployees, { statusId: 'hr-list-status' }); });
    get('hr-prev').addEventListener('click', () => { employeePage--; run(loadEmployees, { statusId: 'hr-list-status' }); });
    get('hr-next').addEventListener('click', () => { employeePage++; run(loadEmployees, { statusId: 'hr-list-status' }); });
    get('employee-save').addEventListener('click', event => run(saveEmployee, { button: event.currentTarget }));
    get('employee-disable').addEventListener('click', event => run(async () => {
        if (!selectedEmployee) return;
        const isActive = !selectedEmployee.isActive;
        if (!window.confirm(`${isActive ? 'Kích hoạt lại' : 'Vô hiệu hóa'} ${selectedEmployee.fullName}?`)) return;
        const saved = await request(`/Employees/Status/${selectedEmployee.employeeId}`, { payload: { isActive } });
        await editEmployee(saved);
        await loadEmployees();
        notice('hr-form-status', 'Đã cập nhật trạng thái nhân viên.');
    }, { button: event.currentTarget }));
    document.querySelectorAll('[name="employee-account-mode"]').forEach(radio => radio.addEventListener('change', () => setAccountMode(radio.value)));
    get('employee-account-search-button').addEventListener('click', () => { accountPage = 1; run(loadAccounts); });
    get('employee-account-prev').addEventListener('click', () => { accountPage--; run(loadAccounts); });
    get('employee-account-next').addEventListener('click', () => { accountPage++; run(loadAccounts); });
    get('employee-account-create-submit').addEventListener('click', event => run(createAccount, { button: event.currentTarget, statusId: 'employee-account-form-status', account: true }));
    get('employee-account-modal').addEventListener('hidden.bs.modal', () => {
        if (!get('employee-account-create').checked) return;
        setAccountMode(selectedAccount ? 'existing' : 'none');
    });

    toggleRate();
    run(loadEmployees, { statusId: 'hr-list-status' });
})();
