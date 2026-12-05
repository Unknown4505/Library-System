(() => {
    'use strict';
    const pageSize = 10;
    const instances = new WeakMap();
    function create(container, { loadPage, render, message, navigate, loading }) {
        if (!container) throw new Error('Thiếu vùng phân trang.');
        instances.get(container)?.destroy();
        let destroyed = false;
        let page = 1;
        let filters = {};
        let pending;
        let pendingTarget;
        let failedPage;
        const nav = document.createElement('nav');
        nav.className = 'cms-pagination';
        nav.setAttribute('aria-label', 'Phân trang');
        const summary = document.createElement('span');
        summary.className = 'small text-muted';
        summary.setAttribute('role', 'status');
        summary.tabIndex = -1;
        const controls = document.createElement('div');
        controls.className = 'pagination pagination-sm flex-wrap mb-0';
        nav.append(summary, controls);
        container.replaceChildren(nav);

        function button(label, target, disabled = false, active = false, title = label) {
            const item = document.createElement('span');
            item.className = 'page-item' + (active ? ' active' : disabled ? ' disabled' : '');
            const link = document.createElement('button');
            link.type = 'button';
            link.className = 'page-link';
            link.textContent = label;
            link.setAttribute('aria-label', title);
            if (active) link.setAttribute('aria-current', 'page');
            link.disabled = disabled || active;
            if (link.disabled) link.setAttribute('aria-disabled', 'true');
            if (target != null) link.dataset.page = target;
            item.append(link);
            controls.append(item);
        }

        const cancel = () => {
            pending?.abort();
            pending = null;
            container.removeAttribute('aria-busy');
            loading?.(false);
        };

        async function go(target = page, nextFilters = filters) {
            if (destroyed) return false;
            nav.hidden = false;
            target = Number.isSafeInteger(target) && target > 0 ? target : 1;
            const requestKey = JSON.stringify([target, nextFilters]);
            if (pending && pendingTarget === requestKey) return false;
            cancel();
            filters = { ...nextFilters };
            const request = new AbortController();
            pending = request;
            pendingTarget = requestKey;
            container.setAttribute('aria-busy', 'true');
            controls.replaceChildren();
            summary.textContent = 'Đang tải…';
            try {
                loading?.(true);
                const get = selected => loadPage({ ...filters, page: selected, pageSize },
                    AbortSignal.any([request.signal, AbortSignal.timeout(30000)]));
                let data = await get(target);
                const valid = value => Array.isArray(value?.items) && value.items.length <= pageSize &&
                    value.pageSize === pageSize && Number.isSafeInteger(value.page) && value.page > 0 &&
                    Number.isSafeInteger(value.totalPages) && value.totalPages >= 0 &&
                    Number.isSafeInteger(value.totalCount) && value.totalCount >= 0 &&
                    value.totalPages === Math.ceil(value.totalCount / pageSize) &&
                    value.items.length === Math.max(0, Math.min(pageSize, value.totalCount - (value.page - 1) * pageSize)) &&
                    typeof value.hasNextPage === 'boolean' &&
                    value.hasNextPage === (value.page < value.totalPages) &&
                    (value.hasPreviousPage == null ||
                        value.hasPreviousPage === (value.page > 1 && value.totalPages > 0));
                if (pending !== request) return false;
                if (valid(data) && data.page > Math.max(1, data.totalPages)) {
                    data = await get(Math.max(1, data.totalPages));
                }
                if (pending !== request) return false;
                if (!valid(data) || data.page > Math.max(1, data.totalPages))
                    throw new Error('API chưa trả metadata phân trang hợp lệ.');
                page = data.page;
                render(data, filters);
                failedPage = null;
                nav.hidden = data.totalCount === 0;
                const first = data.items.length ? (page - 1) * pageSize + 1 : 0;
                const end = data.items.length ? first + data.items.length - 1 : 0;
                summary.textContent = data.totalCount
                    ? `Hiển thị ${first}–${end} / ${data.totalCount} bản ghi · Trang ${page}/${data.totalPages}`
                    : '';
                if (data.totalPages > 1) {
                    button('«', 1, page <= 1, false, 'Trang đầu');
                    button('‹', page - 1, page <= 1 || data.hasPreviousPage === false, false, 'Trang trước');
                    for (let number = Math.max(1, page - 2); number <= Math.min(data.totalPages, page + 2); number++)
                        button(String(number), number, false, number === page, 'Trang ' + number);
                    button('›', page + 1, page >= data.totalPages || data.hasNextPage === false, false, 'Trang sau');
                    button('»', data.totalPages, page >= data.totalPages, false, 'Trang cuối');
                }
                return true;
            } catch (error) {
                if (pending !== request || request.signal.aborted) return false;
                nav.hidden = false;
                failedPage = target;
                summary.textContent = error.name === 'TimeoutError'
                    ? 'Máy chủ phản hồi quá lâu. Vui lòng thử lại.'
                    : error.message || 'Không tải được dữ liệu.';
                message?.(error);
                button('Thử lại', target);
                return false;
            } finally {
                if (pending === request) cancel();
            }
        }
        const onClick = event => {
            const link = event.target.closest('button[data-page]');
            if (!link || link.disabled) return;
            const target = Number(link.dataset.page);
            const action = async () => {
                const success = await go(target);
                if (success && event.detail === 0) summary.focus();
                return success;
            };
            if (navigate) navigate(action, failedPage != null);
            else action();
        };
        controls.addEventListener('click', onClick);
        function destroy() {
            destroyed = true;
            cancel();
            controls.removeEventListener('click', onClick);
            nav.remove();
            if (instances.get(container) === instance) instances.delete(container);
        }
        const instance = { go, reset: nextFilters => go(1, nextFilters), cancel, destroy };
        instances.set(container, instance);
        return instance;
    }
    window.CmsPagination = { create };
})();
