(() => {
    'use strict';

    const root = document.querySelector('[data-analytics-page]');
    if (!root) return;

    const metricRegistry = {
        'revenue.net': { label: 'Doanh thu thực thu', unit: 'vnd', color: '#2563eb' },
        'sales.gross': { label: 'Doanh số gộp', unit: 'vnd', color: '#3b82f6' },
        'discount.promotion': { label: 'Giảm giá khuyến mãi', unit: 'vnd', color: '#f59e0b' },
        'points.used_value': { label: 'Giá trị điểm sử dụng', unit: 'vnd', color: '#f97316' },
        'orders.paid': { label: 'Đơn Paid', unit: 'count', color: '#0f766e' },
        'books.sold': { label: 'Sách bán', unit: 'book', color: '#16a34a' },
        'orders.average_value': { label: 'Trung bình mỗi đơn', unit: 'vnd', color: '#0ea5e9' },
        'growth.revenue.percent': { label: 'Tăng trưởng doanh thu', unit: 'percent', color: '#7c3aed' },
        'product.discount': { label: 'Giảm trực tiếp sản phẩm', unit: 'vnd', color: '#f59e0b' },
        'orders.with_product': { label: 'Đơn chứa sản phẩm', unit: 'count', color: '#0284c7' },
        'product.channel.pos': { label: 'Sách bán tại POS', unit: 'book', color: '#0ea5e9' },
        'product.channel.kiosk': { label: 'Sách bán tại Kiosk', unit: 'book', color: '#14b8a6' },
        'books.imported': { label: 'Sách nhập', unit: 'book', color: '#7c3aed' },
        'inventory.import_value': { label: 'Giá trị nhập', unit: 'vnd', color: '#7c3aed' },
        'inventory.receipts': { label: 'Phiếu nhập', unit: 'count', color: '#8b5cf6' },
        'inventory.stock': { label: 'Tồn kho hiện tại', unit: 'book', color: '#2563eb' },
        'inventory.available': { label: 'Tồn khả dụng', unit: 'book', color: '#16a34a' },
        'inventory.out_of_stock': { label: 'Hết hàng', unit: 'count', color: '#dc2626' },
        'inventory.low_stock': { label: 'Tồn thấp', unit: 'count', color: '#f97316' },
        'inventory.estimated_value': { label: 'Giá trị tồn ước tính', unit: 'vnd', color: '#0f766e' },
        'members.new': { label: 'Thành viên mới', unit: 'count', color: '#2563eb' },
        'members.transacting': { label: 'Thành viên có giao dịch', unit: 'count', color: '#16a34a' },
        'members.orders': { label: 'Đơn thành viên', unit: 'count', color: '#0f766e' },
        'members.revenue': { label: 'Doanh thu thành viên', unit: 'vnd', color: '#2563eb' },
        'points.earned': { label: 'Điểm tích lũy', unit: 'point', color: '#16a34a' },
        'points.redeemed': { label: 'Điểm sử dụng', unit: 'point', color: '#f97316' },
        'promotions.orders': { label: 'Đơn dùng khuyến mãi', unit: 'count', color: '#f59e0b' },
        'promotions.discount': { label: 'Tổng tiền giảm', unit: 'vnd', color: '#f97316' },
        'promotions.revenue': { label: 'Doanh thu đơn khuyến mãi', unit: 'vnd', color: '#2563eb' },
        'promotions.usage_rate': { label: 'Tỷ lệ sử dụng', unit: 'percent', color: '#7c3aed' },
        'promotions.voucher.reserved': { label: 'Voucher đang giữ', unit: 'count', color: '#f59e0b' },
        'promotions.voucher.redeemed': { label: 'Voucher đã dùng', unit: 'count', color: '#16a34a' },
        'promotions.voucher.released': { label: 'Voucher đã nhả', unit: 'count', color: '#64748b' },
        'hr.new_employees': { label: 'Nhân viên mới', unit: 'count', color: '#2563eb' },
        'hr.finalized_shifts': { label: 'Ca đã chốt', unit: 'count', color: '#16a34a' },
        'hr.worked_hours': { label: 'Giờ làm hợp lệ', unit: 'hour', color: '#0f766e' },
        'hr.salary_paid': { label: 'Lương đã trả', unit: 'vnd', color: '#7c3aed' },
        'hr.salary_work_period': { label: 'Lương theo kỳ công', unit: 'vnd', color: '#9333ea' },
        'hr.allowance_paid': { label: 'Phụ cấp', unit: 'vnd', color: '#2563eb' },
        'hr.deduction': { label: 'Khấu trừ', unit: 'vnd', color: '#f97316' },
        'hr.orders': { label: 'Đơn phụ trách', unit: 'count', color: '#16a34a' },
        'hr.revenue': { label: 'Doanh thu phụ trách', unit: 'vnd', color: '#2563eb' }
    };
    const sectionMetrics = {
        overview: ['revenue.net', 'orders.paid', 'books.sold', 'inventory.low_stock'],
        sales: ['revenue.net', 'sales.gross', 'orders.paid', 'books.sold'],
        products: ['books.sold', 'sales.gross', 'books.imported', 'product.discount', 'orders.with_product', 'product.channel.pos', 'product.channel.kiosk'],
        inventory: ['books.imported', 'books.sold', 'inventory.import_value'],
        members: ['members.revenue', 'members.orders', 'members.new'],
        promotions: ['promotions.revenue', 'promotions.orders'],
        hr: ['hr.revenue', 'hr.orders', 'hr.salary_paid', 'hr.salary_work_period']
    };
    const get = id => document.getElementById(id);
    const html = value => String(value ?? '').replace(/[&<>"']/g, char => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[char]);
    const params = new URLSearchParams(location.search);
    const isDashboard = root.dataset.analyticsPage === 'dashboard';
    const supportedSections = Object.keys(sectionMetrics);
    let section = isDashboard ? 'overview' : (params.get('tab') || 'sales');
    if (!supportedSections.includes(section)) section = 'sales';
    let page = Math.max(1, Number(params.get('page')) || 1);
    let productPage = 1;
    let currentData = null;
    let lastGood = new Map();
    let chart = null;
    let requestSequence = 0;
    let activeController = null;
    let appliedExport = null;
    let exportInProgress = false;

    function format(value, unit) {
        if (value == null) return 'N/A';
        const number = Number(value);
        if (unit === 'vnd') return window.BookKioskMoneyInput.formatVnd(value);
        if (unit === 'percent') return `${new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 1 }).format(number)}%`;
        if (unit === 'hour') return `${new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(number)} giờ`;
        if (unit === 'book') return `${new Intl.NumberFormat('vi-VN').format(number)} cuốn`;
        if (unit === 'point') return `${new Intl.NumberFormat('vi-VN').format(number)} điểm`;
        return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(number);
    }

    function stateFromControls(targetPage = page) {
        const period = get('analytics-period')?.value || params.get('period') || 'year';
        const state = new URLSearchParams({ period, year: get('analytics-year')?.value || params.get('year') || String(new Date().getFullYear()), page: String(targetPage), pageSize: '10' });
        if (period === 'month') state.set('month', get('analytics-month')?.value || params.get('month') || String(new Date().getMonth() + 1));
        if (period === 'quarter') state.set('quarter', get('analytics-quarter')?.value || params.get('quarter') || String(Math.floor(new Date().getMonth() / 3) + 1));
        if (period === 'year') state.set('groupBy', get('analytics-group')?.value || params.get('groupBy') || 'month');
        const bookId = get('analytics-product')?.value || params.get('bookId');
        if (section === 'products' && bookId) state.set('bookId', bookId);
        const metric = get('analytics-metric')?.value || params.get('metric');
        if (metric) state.set('metric', metric);
        return state;
    }

    function dataUrl(targetSection = section, targetPage = page, extra = null) {
        const query = stateFromControls(targetPage);
        if (extra) Object.entries(extra).forEach(([key, value]) => value == null || value === '' ? query.delete(key) : query.set(key, value));
        query.set('section', targetSection);
        return `/Reports/Data?${query}`;
    }

    function syncFilterVisibility() {
        const period = get('analytics-period')?.value || 'year';
        if (get('analytics-month-wrap')) get('analytics-month-wrap').hidden = period !== 'month';
        if (get('analytics-quarter-wrap')) get('analytics-quarter-wrap').hidden = period !== 'quarter';
        if (get('analytics-group-wrap')) get('analytics-group-wrap').hidden = period !== 'year';
        if (get('analytics-product-filter')) get('analytics-product-filter').hidden = section !== 'products';
    }

    function validateFilters() {
        const year = get('analytics-year');
        if (!year) return true;
        const valid = /^\d{4}$/.test(year.value) && Number(year.value) >= 2000 && Number(year.value) <= 2100;
        window.BookKioskValidation?.setOwnedValidity(year, 'analytics-filter', valid ? '' : 'Năm phải từ 2000 đến 2100.');
        if (!valid) {
            year.reportValidity();
            year.focus();
        }
        return valid;
    }

    function restoreControls(queryString) {
        const saved = new URLSearchParams(queryString);
        for (const [id, key] of [['analytics-period', 'period'], ['analytics-year', 'year'], ['analytics-month', 'month'], ['analytics-quarter', 'quarter'], ['analytics-group', 'groupBy'], ['analytics-metric', 'metric'], ['analytics-product', 'bookId']]) {
            const control = get(id), value = saved.get(key);
            if (control && value != null && (control.tagName !== 'SELECT' || [...control.options].some(option => option.value === value))) control.value = value;
        }
        page = Math.max(1, Number(saved.get('page')) || 1);
        syncFilterVisibility();
    }

    function updateUrl() {
        if (isDashboard) return;
        const query = stateFromControls();
        query.set('tab', section);
        query.delete('section');
        history.replaceState(null, '', `${location.pathname}?${query}`);
    }

    async function request(url, signal) {
        const response = await fetch(url, { headers: { Accept: 'application/json' }, signal });
        const payload = await response.json().catch(() => ({}));
        if (!response.ok || !payload.success || !payload.data) throw new Error(payload.message || `Không thể tải dữ liệu (${response.status}).`);
        return payload.data;
    }

    async function load() {
        const sequence = ++requestSequence;
        const requestedSection = section;
        const requestedQuery = stateFromControls(page);
        activeController?.abort();
        activeController = new AbortController();
        const loading = get('analytics-loading');
        const alert = get('analytics-alert');
        if (loading) loading.hidden = false;
        if (alert) alert.hidden = true;
        try {
            const data = await request(dataUrl(), activeController.signal);
            if (sequence !== requestSequence) return;
            currentData = data;
            lastGood.set(section, { data, query: stateFromControls().toString() });
            render(data);
            const exportQuery = new URLSearchParams(requestedQuery);
            exportQuery.set('page', '1');
            exportQuery.set('pageSize', '10');
            const metric = get('analytics-metric')?.value;
            if (metric) exportQuery.set('metric', metric); else exportQuery.delete('metric');
            appliedExport = { section: requestedSection, query: exportQuery.toString() };
            updateUrl();
        } catch (error) {
            if (error.name === 'AbortError') return;
            const cached = lastGood.get(section);
            if (cached) { restoreControls(cached.query); currentData = cached.data; render(cached.data); updateUrl(); }
            if (alert) { alert.textContent = `${error.message}${cached ? ' Đang giữ bộ dữ liệu hợp lệ gần nhất.' : ''}`; alert.hidden = false; }
        } finally {
            if (sequence === requestSequence && loading) loading.hidden = true;
        }
    }

    function render(data) {
        renderGenerated(data.period);
        renderMetrics(data.summary || []);
        renderMetricOptions(data.series || []);
        renderChart(data.series || []);
        renderRankings(data.rankings || []);
        renderBreakdowns(data.breakdowns || []);
        renderDetails(data.details || { items: [], page: 1, totalPages: 0, totalCount: 0 });
    }

    function renderGenerated(period) {
        const target = get('analytics-generated');
        if (!target || !period) return;
        target.textContent = `UTC+7 · ${new Intl.DateTimeFormat('vi-VN', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date(period.generatedAtUtc))}`;
    }

    function renderMetrics(metrics) {
        const target = get('analytics-kpis');
        if (!target) return;
        const preferred = section === 'overview' ? sectionMetrics.overview : metrics.map(item => item.key);
        const selected = preferred.map(key => metrics.find(item => item.key === key)).filter(Boolean).slice(0, 4);
        target.innerHTML = selected.length ? selected.map(item => `<article class="analytics-kpi"><span>${html(metricRegistry[item.key]?.label || item.key)}</span><strong>${html(format(item.value, item.unit || metricRegistry[item.key]?.unit))}</strong></article>`).join('') : '<div class="analytics-empty">Kỳ này chưa có chỉ số.</div>';
    }

    function renderMetricOptions(series) {
        const select = get('analytics-metric');
        if (!select) return;
        const keys = sectionMetrics[section].filter(key => series.some(point => Object.hasOwn(point.metrics || {}, key)));
        const requested = params.get('metric') || select.value;
        select.innerHTML = keys.map(key => `<option value="${key}">${html(metricRegistry[key]?.label || key)}</option>`).join('');
        if (keys.includes(requested)) select.value = requested;
    }

    function renderChart(series) {
        const canvas = get('analytics-chart');
        if (!canvas || !window.Chart) return;
        const key = get('analytics-metric')?.value || sectionMetrics[section][0];
        const meta = metricRegistry[key] || { label: key, unit: 'count', color: '#2563eb' };
        if (get('analytics-chart-title')) get('analytics-chart-title').textContent = meta.label;
        chart?.destroy();
        chart = new Chart(canvas, { type: 'bar', data: { labels: series.map(item => item.label), datasets: [{ label: meta.label, data: series.map(item => Number(item.metrics?.[key] || 0)), backgroundColor: meta.color, borderColor: meta.color, borderWidth: 1, borderRadius: 5 }] }, options: { responsive: true, maintainAspectRatio: false, animation: { duration: 250 }, scales: { y: { beginAtZero: true, ticks: { callback: value => meta.unit === 'vnd' ? new Intl.NumberFormat('vi-VN', { notation: 'compact' }).format(value) : value } } }, plugins: { legend: { display: false }, tooltip: { callbacks: { label: context => `${meta.label}: ${format(context.raw, meta.unit)}` } } } } });
    }

    function renderRankings(items) {
        const target = get('analytics-ranking');
        if (!target) return;
        const key = get('analytics-metric')?.value;
        target.innerHTML = items.length ? items.slice(0, 5).map((item, index) => {
            const metricKey = key && Object.hasOwn(item.metrics || {}, key) ? key : Object.keys(item.metrics || {})[0];
            const meta = metricRegistry[metricKey] || { unit: 'count' };
            return `<div class="analytics-ranking-item"><span class="analytics-rank">${index + 1}</span><div class="analytics-ranking-label"><strong title="${html(item.label)}">${html(item.label)}</strong><small>${html(item.secondaryLabel || '')}</small></div><div class="analytics-ranking-value">${html(format(item.metrics?.[metricKey] || 0, meta.unit))}</div></div>`;
        }).join('') : '<div class="analytics-empty">Không có xếp hạng trong kỳ.</div>';
    }

    function renderBreakdowns(items) {
        const target = get('analytics-breakdowns');
        const card = get('analytics-breakdown-card');
        if (!target) return;
        if (card) card.hidden = !items.length;
        target.innerHTML = items.map(item => `<article class="analytics-breakdown"><strong>${html(item.label)}</strong>${Object.entries(item.metrics || {}).map(([key, value]) => `<span>${html(metricRegistry[key]?.label || key)}: <b>${html(format(value, metricRegistry[key]?.unit))}</b></span>`).join('')}</article>`).join('');
    }

    function renderDetails(details) {
        const head = get('analytics-details-head'), body = get('analytics-details-body');
        if (!head || !body) return;
        const columns = [...new Set((details.items || []).flatMap(item => Object.keys(item.values || {})))];
        head.innerHTML = columns.length ? `<tr>${columns.map(column => `<th>${html(detailLabel(column))}</th>`).join('')}</tr>` : '';
        body.innerHTML = details.items?.length ? details.items.map(item => `<tr>${columns.map(column => `<td>${html(formatDetail(column, item.values?.[column]))}</td>`).join('')}</tr>`).join('') : '<tr><td class="analytics-empty">Không có dữ liệu đối chiếu.</td></tr>';
        if (get('analytics-page-label')) get('analytics-page-label').textContent = `Trang ${details.page || 1}/${Math.max(details.totalPages || 0, 1)} · ${details.totalCount || 0} mục`;
        if (get('analytics-prev')) get('analytics-prev').disabled = !details.hasPreviousPage;
        if (get('analytics-next')) get('analytics-next').disabled = !details.hasNextPage;
    }

    const detailLabels = { orderCode: 'Mã đơn', completedAtUtc: 'Hoàn tất', netRevenue: 'Thực thu', grossSales: 'Doanh số', discount: 'Giảm giá', pointsValue: 'Điểm dùng', channel: 'Kênh', payment: 'Thanh toán', title: 'Sách', barcode: 'Mã vạch', status: 'Trạng thái', categoryId: 'Thể loại', stock: 'Tồn kho', availableStock: 'Khả dụng', estimatedValue: 'Giá trị ước tính', member: 'Thành viên', revenue: 'Doanh thu', promotion: 'Khuyến mãi', promotionType: 'Loại', employee: 'Nhân viên', payPeriod: 'Kỳ công', netSalary: 'Thực trả', allowance: 'Phụ cấp', deduction: 'Khấu trừ', paidAtUtc: 'Ngày trả' };
    const detailLabel = key => detailLabels[key] || key;
    function formatDetail(key, value) {
        if (value == null || value === '') return '—';
        if (/AtUtc$/.test(key)) return new Intl.DateTimeFormat('vi-VN', { dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date(value));
        if (['netRevenue', 'grossSales', 'discount', 'pointsValue', 'estimatedValue', 'revenue', 'netSalary', 'allowance', 'deduction'].includes(key)) return format(value, 'vnd');
        return value;
    }

    async function loadProductOptions() {
        if (section !== 'products' || !get('analytics-product')) return;
        const keyword = get('analytics-product-search')?.value.trim() || '';
        try {
            const data = await request(dataUrl('products', productPage, { bookId: null, keyword }), new AbortController().signal);
            const select = get('analytics-product');
            const selected = select.value || params.get('bookId') || '';
            select.innerHTML = '<option value="">Toàn bộ sản phẩm</option>' + (data.details?.items || []).map(item => `<option value="${html(item.id)}">${html(item.values?.title)} · ${html(item.values?.barcode)}${item.values?.status === 'inactive' ? ' · Ngừng hoạt động' : ''}</option>`).join('');
            if (selected && ![...select.options].some(option => option.value === selected)) {
                const selectedData = await request(dataUrl('products', 1, { bookId: selected, keyword: null }), new AbortController().signal);
                const item = selectedData.details?.items?.[0];
                if (item) select.insertAdjacentHTML('beforeend', `<option value="${html(item.id)}">${html(item.values?.title)} · ${html(item.values?.barcode)}${item.values?.status === 'inactive' ? ' · Ngừng hoạt động' : ''}</option>`);
            }
            if ([...select.options].some(option => option.value === selected)) select.value = selected;
            get('analytics-product-prev').disabled = productPage <= 1;
            get('analytics-product-next').disabled = !data.details?.hasNextPage;
        } catch (error) {
            const alert = get('analytics-alert'); if (alert) { alert.textContent = error.message; alert.hidden = false; }
        }
    }

    async function exportReport(format) {
        if (!appliedExport || exportInProgress) return;
        exportInProgress = true;
        const buttons = [...document.querySelectorAll('[data-export-format]')];
        const status = get('analytics-export-status');
        buttons.forEach(button => button.disabled = true);
        if (get('analytics-export')) get('analytics-export').disabled = true;
        if (status) status.textContent = 'Đang tạo tệp...';
        try {
            const snapshot = { section: appliedExport.section, query: appliedExport.query };
            const response = await fetch(`/Reports/Export/${encodeURIComponent(format)}?section=${encodeURIComponent(snapshot.section)}&${snapshot.query}`, { headers: { Accept: '*/*' } });
            if (!response.ok) {
                const payload = await response.json().catch(() => ({}));
                throw new Error(payload.message || `Không thể xuất báo cáo (${response.status}).`);
            }
            const blob = await response.blob();
            const disposition = response.headers.get('Content-Disposition') || '';
            const encodedName = disposition.match(/filename\*=UTF-8''([^;]+)/i)?.[1];
            const plainName = disposition.match(/filename="?([^";]+)"?/i)?.[1];
            const fileName = encodedName ? decodeURIComponent(encodedName) : (plainName || `bookkiosk-${snapshot.section}.${format === 'excel' ? 'xlsx' : format}`);
            const url = URL.createObjectURL(blob);
            const link = document.createElement('a'); link.href = url; link.download = fileName; link.click();
            URL.revokeObjectURL(url);
            if (status) status.textContent = 'Đã tạo tệp.';
        } catch (error) {
            if (status) status.textContent = '';
            const alert = get('analytics-alert');
            if (alert) { alert.textContent = error.message || 'Không thể xuất báo cáo. Vui lòng thử lại.'; alert.hidden = false; }
        } finally {
            exportInProgress = false;
            buttons.forEach(button => button.disabled = false);
            if (get('analytics-export')) get('analytics-export').disabled = false;
        }
    }

    function bind() {
        const now = new Date();
        if (get('analytics-year')) get('analytics-year').value = params.get('year') || String(now.getFullYear());
        if (get('analytics-period')) get('analytics-period').value = params.get('period') || 'year';
        if (get('analytics-month')) { get('analytics-month').innerHTML = Array.from({ length: 12 }, (_, i) => `<option value="${i + 1}">Tháng ${i + 1}</option>`).join(''); get('analytics-month').value = params.get('month') || String(now.getMonth() + 1); }
        if (get('analytics-quarter')) get('analytics-quarter').value = params.get('quarter') || String(Math.floor(now.getMonth() / 3) + 1);
        if (get('analytics-group')) get('analytics-group').value = params.get('groupBy') || 'month';
        document.querySelectorAll('[data-report-tab]').forEach(button => { button.classList.toggle('active', button.dataset.reportTab === section); button.addEventListener('click', async () => { section = button.dataset.reportTab; page = 1; document.querySelectorAll('[data-report-tab]').forEach(tab => tab.classList.toggle('active', tab === button)); syncFilterVisibility(); if (section === 'products') await loadProductOptions(); await load(); }); });
        get('analytics-period')?.addEventListener('change', syncFilterVisibility);
        get('analytics-apply')?.addEventListener('click', async () => { if (!validateFilters()) return; page = 1; await load(); });
        get('analytics-metric')?.addEventListener('change', () => { renderChart(currentData?.series || []); renderRankings(currentData?.rankings || []); if (appliedExport?.section === section) { const query = new URLSearchParams(appliedExport.query); query.set('metric', get('analytics-metric').value); appliedExport.query = query.toString(); } updateUrl(); });
        get('analytics-prev')?.addEventListener('click', async () => { page--; await load(); });
        get('analytics-next')?.addEventListener('click', async () => { page++; await load(); });
        get('analytics-product')?.addEventListener('change', async () => { page = 1; await load(); });
        let searchTimer; get('analytics-product-search')?.addEventListener('input', () => { clearTimeout(searchTimer); searchTimer = setTimeout(async () => { productPage = 1; await loadProductOptions(); }, 300); });
        get('analytics-product-prev')?.addEventListener('click', async () => { productPage--; await loadProductOptions(); });
        get('analytics-product-next')?.addEventListener('click', async () => { productPage++; await loadProductOptions(); });
        document.querySelectorAll('[data-export-format]').forEach(button => button.addEventListener('click', () => exportReport(button.dataset.exportFormat)));
        syncFilterVisibility();
    }

    bind();
    (async () => { if (!validateFilters()) return; if (section === 'products') await loadProductOptions(); await load(); })();
})();
