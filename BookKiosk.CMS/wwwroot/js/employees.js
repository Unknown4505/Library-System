(() => {
    'use strict';
    const hr = window.BookKioskHR;
    if (!hr || hr.root.dataset.hrPage !== 'employees') return;

    const { get, set, value, request, run, table, notice, clearErrors, FieldError } = hr;
    let mode = hr.root.dataset.hrMode || 'list';
    const employmentTypes = ['Toàn thời gian', 'Bán thời gian'];
    const roleNames = { 1: 'Quản trị viên', 2: 'Nhân viên', 3: 'Quản lý', Admin: 'Quản trị viên', Staff: 'Nhân viên', Manager: 'Quản lý' };
    const typeName = key => employmentTypes[Number(key) - 1] ?? 'Không xác định';
    const accountLabel = account => account
        ? `${account.username} — ${account.fullName} · ${roleNames[account.role] ?? 'Vai trò không xác định'} · ${account.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'}`
        : 'Chưa liên kết tài khoản';

    function initList() {
        const params = new URLSearchParams(location.search);
        set('employee-search', params.get('keyword'));
        const initialType = params.get('employmentType');
        set('employee-type', initialType === '1' ? employmentTypes[0] : initialType === '2' ? employmentTypes[1] : 'Tất cả');
        const initialStatus = params.get('isActive');
        set('employee-status', initialStatus === 'true' ? 'Đang hoạt động' : initialStatus === 'false' ? 'Đã vô hiệu hóa' : 'Tất cả');

        const filters = () => {
            const type = value('employee-type');
            const status = value('employee-status');
            return {
                keyword: value('employee-search'),
                employmentType: type === employmentTypes[0] ? 1 : type === employmentTypes[1] ? 2 : '',
                isActive: status === 'Đang hoạt động' ? true : status === 'Đã vô hiệu hóa' ? false : ''
            };
        };
        const setStatus = (text, state = '') => {
            const target = get('hr-list-status');
            target.textContent = text;
            target.className = `hr-compact-status ${state}`.trim();
        };
        const pager = window.CmsPagination.create(get('hr-paging'), {
            async loadPage(query, signal) {
                const queryString = new URLSearchParams(Object.entries(query).filter(([, item]) => item !== '')).toString();
                return request(`/Employees/Data?${queryString}`, { signal });
            },
            render(data, appliedFilters) {
                get('employee-result-count').textContent = `${data.totalCount} nhân viên`;
                const url = new URL(location.href);
                ['keyword', 'employmentType', 'isActive'].forEach(key => {
                    const item = appliedFilters[key];
                    if (item === '' || item == null) url.searchParams.delete(key); else url.searchParams.set(key, item);
                });
                history.replaceState(null, '', url);
                const returnUrl = url.pathname + url.search;
                table(get('hr-list'), ['Mã', 'Họ tên', 'Chức vụ', 'Loại', 'Tài khoản', 'Trạng thái'], data.items,
                    item => [item.employeeCode, item.fullName, item.position, typeName(item.employmentType), accountLabel(item.account), item.isActive ? 'Đang hoạt động' : 'Đã vô hiệu hóa'],
                    item => { location.href = `/Employees/Edit/${item.employeeId}?returnUrl=${encodeURIComponent(returnUrl)}`; },
                    'Chỉnh sửa', { icon: 'bi bi-pencil-square', className: 'btn btn-sm btn-outline-warning', title: 'Chỉnh sửa nhân viên' });
                setStatus(`Đã tải ${data.items.length} nhân viên.`, 'text-success');
            },
            loading(active) { if (active) setStatus('Đang tải danh sách nhân viên…', 'text-muted'); },
            message(error) { setStatus(error.message || 'Không tải được danh sách nhân viên.', 'text-danger'); }
        });

        get('hr-load').addEventListener('click', () => pager.reset(filters()));
        get('employee-search').addEventListener('keydown', event => {
            if (event.key === 'Enter') { event.preventDefault(); pager.reset(filters()); }
        });
        get('employee-filter-reset').addEventListener('click', () => {
            set('employee-search', ''); set('employee-type', 'Tất cả'); set('employee-status', 'Tất cả');
            pager.reset(filters());
        });
        pager.reset(filters());
    }

    function initForm() {
        let selectedEmployee = null;
        let selectedAccount = null;
        let accountPage = 1;
        let accountRequest;
        let accountVersion = 0;
        let requestedEmployeeId = mode === 'edit' ? Number(hr.root.dataset.employeeId) : null;
        let editReady = mode !== 'edit';
        const modalElement = get('employee-account-modal');
        const modal = window.bootstrap?.Modal.getOrCreateInstance(modalElement);
        const fieldset = get('employee-form-fields');
        const loadActions = get('employee-load-actions');
        const isLive = !fieldset.disabled;
        const optional = id => value(id) || null;
        const typeIndex = text => employmentTypes.indexOf(text) + 1 || 0;
        const money = id => {
            const result = window.BookKioskMoneyInput?.getValue(get(id), { nullable: true, exact: true });
            if (!result?.valid) throw new FieldError(id === 'employee-base-rate' ? 'currentBaseSalary' : 'hourlyRate', result?.message || 'Số tiền không hợp lệ.');
            return result.value;
        };

        function setEditorReady(ready) {
            editReady = mode !== 'edit' || ready;
            fieldset.disabled = !isLive || !editReady;
            loadActions.hidden = editReady;
        }

        function ensureFormReady() {
            if (mode === 'edit' && (!editReady || !Number.isSafeInteger(requestedEmployeeId) || requestedEmployeeId <= 0))
                throw new Error('Hồ sơ nhân viên chưa được tải. Hãy thử lại trước khi thao tác.');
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

        function setAccountMode(nextMode) {
            get(`employee-account-${nextMode}`).checked = true;
            get('employee-account-picker').hidden = nextMode !== 'existing';
            if (nextMode === 'none') { selectedAccount = null; showSelectedAccount(); }
            if (nextMode === 'existing') run(loadAccounts);
            if (nextMode === 'create') modal?.show();
        }

        function populate(item) {
            clearErrors();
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
            get('employee-disable').hidden = !item;
            get('employee-disable').textContent = item?.isActive === false ? 'Kích hoạt lại' : 'Vô hiệu hóa';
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
                button.type = 'button'; button.className = 'list-group-item list-group-item-action'; button.setAttribute('role', 'option');
                button.setAttribute('aria-selected', String(selectedAccount?.userId === account.userId));
                button.textContent = accountLabel(account); button.disabled = !account.isEligible;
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
            ensureFormReady();
            clearErrors();
            const payload = validateEmployee();
            const oldUserId = selectedEmployee?.userId ?? null;
            if (selectedEmployee && oldUserId !== payload.userId) {
                const verb = oldUserId && payload.userId ? 'thay thế' : payload.userId ? 'liên kết' : 'gỡ liên kết';
                if (!window.confirm(`Bạn sắp ${verb} tài khoản đăng nhập. Thay đổi này ảnh hưởng quyền xem phiếu lương cá nhân. Tiếp tục?`)) return;
            }
            const url = mode === 'edit' ? `/Employees/Edit/${requestedEmployeeId}` : '/Employees/Create';
            const saved = await request(url, { payload });
            if (!Number.isSafeInteger(Number(saved?.employeeId)) || Number(saved.employeeId) <= 0)
                throw new Error('Máy chủ không trả hồ sơ nhân viên hợp lệ. Hãy tải lại trước khi tiếp tục.');
            selectedEmployee = saved;
            if (mode === 'create') {
                mode = 'edit';
                requestedEmployeeId = Number(saved.employeeId);
                editReady = true;
                const returnUrl = encodeURIComponent(hr.root.dataset.returnUrl || '/Employees');
                history.replaceState(null, '', `/Employees/Edit/${saved.employeeId}?returnUrl=${returnUrl}`);
            }
            populate(saved);
            notice('hr-form-status', 'Đã lưu hồ sơ nhân viên.');
        }

        async function loadEmployee() {
            setEditorReady(false);
            loadActions.hidden = true;
            selectedEmployee = null;
            clearErrors();
            notice('hr-form-status', 'Đang tải hồ sơ nhân viên…', false, 0);
            hr.root.setAttribute('aria-busy', 'true');
            try {
                if (!Number.isSafeInteger(requestedEmployeeId) || requestedEmployeeId <= 0)
                    throw new Error('Mã nhân viên trên đường dẫn không hợp lệ.');
                const item = await request(`/Employees/Data/${requestedEmployeeId}`);
                if (Number(item?.employeeId) !== requestedEmployeeId)
                    throw new Error('Máy chủ trả hồ sơ nhân viên không đúng yêu cầu.');
                setEditorReady(true);
                populate(item);
                notice('hr-form-status', '', false, 0);
            } catch (error) {
                setEditorReady(false);
                notice('hr-form-status', error.message || 'Không tải được hồ sơ nhân viên.', true, 0);
                get('hr-form-status')?.focus();
            } finally {
                hr.root.removeAttribute('aria-busy');
            }
        }

        async function createAccount() {
            ensureFormReady();
            clearErrors(modalElement);
            const rawValue = window.BookKioskValidation?.rawValue ?? (id => get(id)?.value ?? '');
            const payload = { username: value('account-username'), fullName: value('account-full-name'), role: value('account-role'), password: rawValue('account-password'), confirmPassword: rawValue('account-confirm-password') };
            const passwordResult = window.BookKioskValidation?.validatePassword(payload.password)
                ?? { valid: /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$/.test(payload.password), message: 'Mật khẩu cần ít nhất 8 ký tự, có chữ hoa, chữ thường và chữ số.' };
            if (!passwordResult.valid) throw new FieldError('password', passwordResult.message);
            if (payload.password !== payload.confirmPassword) throw new FieldError('confirmPassword', 'Mật khẩu xác nhận không khớp.');
            const account = await request('/Employees/Accounts/Create', { payload });
            selectedAccount = account;
            get('account-password').value = ''; get('account-confirm-password').value = '';
            get('employee-account-existing').checked = true; get('employee-account-picker').hidden = false;
            showSelectedAccount(); modal?.hide();
            notice('hr-form-status', 'Đã tạo và chọn tài khoản. Hãy lưu hồ sơ nhân viên để hoàn tất liên kết.');
        }

        get('employee-form-type').addEventListener('change', toggleRate);
        get('employee-save').addEventListener('click', event => run(saveEmployee, { button: event.currentTarget }));
        get('employee-disable').addEventListener('click', event => run(async () => {
            ensureFormReady();
            if (!selectedEmployee) throw new Error('Hồ sơ nhân viên chưa được tải.');
            const isActive = !selectedEmployee.isActive;
            if (!window.confirm(`${isActive ? 'Kích hoạt lại' : 'Vô hiệu hóa'} ${selectedEmployee.fullName}?`)) return;
            populate(await request(`/Employees/Status/${selectedEmployee.employeeId}`, { payload: { isActive } }));
            notice('hr-form-status', 'Đã cập nhật trạng thái nhân viên.');
        }, { button: event.currentTarget }));
        document.querySelectorAll('[name="employee-account-mode"]').forEach(radio => radio.addEventListener('change', () => setAccountMode(radio.value)));
        get('employee-account-search-button').addEventListener('click', () => { accountPage = 1; run(loadAccounts); });
        get('employee-account-prev').addEventListener('click', () => { accountPage--; run(loadAccounts); });
        get('employee-account-next').addEventListener('click', () => { accountPage++; run(loadAccounts); });
        get('employee-account-create-submit').addEventListener('click', event => run(createAccount, { button: event.currentTarget, statusId: 'employee-account-form-status', account: true }));
        get('employee-load-retry').addEventListener('click', loadEmployee);
        modalElement.addEventListener('hidden.bs.modal', () => {
            if (get('employee-account-create').checked) setAccountMode(selectedAccount ? 'existing' : 'none');
        });

        if (mode === 'edit') loadEmployee();
        else populate(null);
    }

    if (mode === 'list') initList(); else initForm();
})();
