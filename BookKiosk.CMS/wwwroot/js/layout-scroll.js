// Presentation only: responsive sidebar and labels for stacked table cells.
(() => {
    'use strict';
    document.addEventListener('DOMContentLoaded', () => {
        const shell = document.querySelector('body.cms-app-shell');
        if (!shell) return;
        const sidebar = document.getElementById('sidebar');
        const sidebarNav = sidebar?.querySelector('.sidebar-nav');
        const toggle = document.getElementById('sidebarToggle');
        const backdrop = document.getElementById('cmsSidebarBackdrop');
        const main = document.getElementById('cmsMain');
        const mobile = window.matchMedia('(max-width: 991.98px)');

        const sidebarScrollKey = 'bookkiosk.sidebar.scrollTop';
        function saveSidebarScroll() {
            try { if (sidebarNav) sessionStorage.setItem(sidebarScrollKey, String(sidebarNav.scrollTop)); }
            catch { /* Storage can be disabled; sidebar scrolling still works. */ }
        }
        if (sidebarNav) {
            try {
                const saved = Number(sessionStorage.getItem(sidebarScrollKey));
                if (Number.isFinite(saved) && saved >= 0) sidebarNav.scrollTop = saved;
            } catch { /* Use the current scroll position. */ }
            const active = sidebarNav.querySelector('.nav-link.active');
            if (active) {
                const bounds = sidebarNav.getBoundingClientRect();
                const item = active.getBoundingClientRect();
                if (item.top < bounds.top) sidebarNav.scrollTop -= bounds.top - item.top + 8;
                else if (item.bottom > bounds.bottom) sidebarNav.scrollTop += item.bottom - bounds.bottom + 8;
            }
            sidebarNav.addEventListener('scroll', saveSidebarScroll, { passive: true });
            sidebarNav.addEventListener('click', event => {
                if (event.target.closest('a')) saveSidebarScroll();
            });
        }

        function syncSidebar() {
            const open = mobile.matches ? shell.classList.contains('cms-sidebar-open') :
                !shell.classList.contains('cms-sidebar-collapsed');
            toggle?.setAttribute('aria-expanded', String(open));
            sidebar?.setAttribute('aria-hidden', String(!open));
            if (main) main.inert = mobile.matches && open;
        }
        function closeSidebar(restoreFocus = false) {
            shell.classList.remove('cms-sidebar-open');
            syncSidebar();
            if (restoreFocus) toggle?.focus();
        }
        toggle?.addEventListener('click', () => {
            shell.classList.toggle(mobile.matches ? 'cms-sidebar-open' : 'cms-sidebar-collapsed');
            syncSidebar();
            if (mobile.matches && shell.classList.contains('cms-sidebar-open')) sidebar?.querySelector('a')?.focus();
        });
        backdrop?.addEventListener('click', () => closeSidebar(true));
        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && shell.classList.contains('cms-sidebar-open')) closeSidebar(true);
        });
        document.addEventListener('show.bs.modal', () => closeSidebar());
        sidebar?.addEventListener('click', event => {
            if (mobile.matches && event.target.closest('a')) closeSidebar();
        });
        mobile.addEventListener('change', () => closeSidebar());
        syncSidebar();

        function labelTables(root) {
            if (!root) return;
            const tables = [];
            if (root.matches?.('table.table')) tables.push(root);
            root.querySelectorAll?.('table.table').forEach(table => tables.push(table));
            for (const table of tables) {
                if (!table.closest('.cms-main') || table.closest('#receiptPrintArea, #ordersReceiptPrintHost')) continue;
                table.classList.add('cms-data-table');
                const header = table.tHead?.rows[table.tHead.rows.length - 1];
                // Complex multi-row headers keep their native table semantics.
                if (!header || table.tHead.rows.length !== 1 || Array.from(header.cells).some(cell => cell.colSpan > 1 || cell.rowSpan > 1)) continue;
                const labels = Array.from(header.cells, (cell, index) => cell.textContent.trim() || (index === header.cells.length - 1 ? 'Thao tác' : 'Thông tin'));
                table.classList.add('cms-stack-table');
                for (const body of table.tBodies) for (const row of body.rows) {
                    for (let index = 0; index < row.cells.length; index++) {
                        const cell = row.cells[index];
                        if (cell.colSpan === 1 && labels[index]) cell.dataset.label = labels[index];
                        else delete cell.dataset.label;
                    }
                }
            }
        }
        let layoutFrame;
        function measureList() {
            const region = main?.querySelector('.cms-table-region');
            if (!region || !main.classList.contains('cms-list-main')) return;
            const px = value => Number.parseFloat(value) || 0;
            // Count only chrome around the region, so switching layout does not
            // depend on row height or cause a resize/fallback feedback loop.
            let reserved = 0;
            for (let node = region; node && node !== main; node = node.parentElement) {
                const parent = node.parentElement;
                if (!parent) return;
                const own = window.getComputedStyle(node);
                const style = window.getComputedStyle(parent);
                reserved += px(own.marginTop) + px(own.marginBottom) + px(style.paddingTop) + px(style.paddingBottom) +
                    px(style.borderTopWidth) + px(style.borderBottomWidth);
                for (const sibling of parent.children) {
                    if (sibling === node) continue;
                    const siblingStyle = window.getComputedStyle(sibling);
                    if (siblingStyle.display === 'none' || ['fixed', 'absolute'].includes(siblingStyle.position)) continue;
                    reserved += sibling.getBoundingClientRect().height + px(siblingStyle.marginTop) + px(siblingStyle.marginBottom);
                }
            }
            main.classList.toggle('cms-list-fallback', main.clientHeight - reserved < 160);
        }
        function scheduleLayout() {
            if (layoutFrame) return;
            layoutFrame = window.requestAnimationFrame(() => { layoutFrame = null; measureList(); });
        }
        labelTables(main);
        scheduleLayout();
        if (main && window.ResizeObserver) new ResizeObserver(scheduleLayout).observe(main);
        window.addEventListener('resize', scheduleLayout);
        if (main) new MutationObserver(records => {
            const tables = new Set();
            for (const record of records) {
                const table = record.target.closest?.('table.table');
                if (table) tables.add(table);
                for (const node of record.addedNodes) if (node.nodeType === 1) labelTables(node);
            }
            tables.forEach(labelTables);
            scheduleLayout();
        }).observe(main, { childList: true, subtree: true });
    });
})();
