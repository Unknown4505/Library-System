// Pagination for the book picker shared by Promotion Create/Edit.
(() => {
    'use strict';
    window.CmsPromotionBookSearch = {
        create(container, modalResultsTbody, isSelected) {
            return window.CmsPagination.create(container, {
                async loadPage(query, signal) {
                    const response = await fetch('/Promotions/SearchBooks?' + new URLSearchParams(query), { signal });
                    if (!response.ok || response.redirected) throw new Error('Không tải được danh sách sách.');
                    const data = await response.json();
                    if (!data.success) throw new Error(data.message || 'Không tải được danh sách sách.');
                    return data;
                },
                loading(active) {
                    modalResultsTbody.setAttribute('aria-busy', String(active));
                    if (active) modalResultsTbody.replaceChildren();
                },
                message() { modalResultsTbody.replaceChildren(); },
                render(data) {
                    if (!data.items.length) {
                        modalResultsTbody.replaceChildren();
                        const cell = modalResultsTbody.insertRow().insertCell();
                        cell.colSpan = 5;
                        cell.className = 'text-center text-muted py-3';
                        cell.textContent = 'Không tìm thấy sách phù hợp.';
                        return;
                    }
                    modalResultsTbody.replaceChildren();
                    data.items.forEach(book => {
                        const tr = document.createElement('tr');
                        const isAdded = isSelected(book.bookId);

                        const tdInfo = document.createElement('td');
                        const titleDiv = document.createElement('div');
                        titleDiv.className = 'fw-bold';
                        titleDiv.textContent = book.title || '';
                        tdInfo.appendChild(titleDiv);

                        const metaSmall = document.createElement('small');
                        metaSmall.className = 'text-muted';
                        metaSmall.textContent = `Mã: #${book.bookId} ${book.barcode ? '| ' + book.barcode : ''}`;
                        tdInfo.appendChild(metaSmall);
                        tr.appendChild(tdInfo);

                        const tdAuthor = document.createElement('td');
                        const authorSmall = document.createElement('small');
                        authorSmall.className = 'text-muted';
                        authorSmall.textContent = book.author || 'N/A';
                        tdAuthor.appendChild(authorSmall);
                        tr.appendChild(tdAuthor);

                        const tdPrice = document.createElement('td');
                        tdPrice.className = 'text-end fw-semibold';
                        tdPrice.textContent = (book.sellingPrice || 0).toLocaleString('vi-VN') + ' ₫';
                        tr.appendChild(tdPrice);

                        const tdStock = document.createElement('td');
                        tdStock.className = 'text-center';
                        const stockBadge = document.createElement('span');
                        stockBadge.className = `badge ${book.stockQuantity > 0 ? 'bg-success-subtle text-success' : 'bg-danger-subtle text-danger'}`;
                        stockBadge.textContent = book.stockQuantity;
                        tdStock.appendChild(stockBadge);
                        tr.appendChild(tdStock);

                        const tdAction = document.createElement('td');
                        tdAction.className = 'text-center';
                        const btnSelect = document.createElement('button');
                        btnSelect.type = 'button';
                        btnSelect.className = `btn btn-sm ${isAdded ? 'btn-secondary' : 'btn-primary'} btn-select-book`;
                        btnSelect.setAttribute('data-book-id', book.bookId);
                        btnSelect.setAttribute('data-title', book.title || '');
                        btnSelect.setAttribute('data-barcode', book.barcode || '');
                        btnSelect.setAttribute('data-price', book.sellingPrice || 0);
                        btnSelect.setAttribute('data-stock', book.stockQuantity || 0);
                        if (isAdded) {
                            btnSelect.disabled = true;
                            btnSelect.textContent = 'Đã thêm';
                        } else {
                            btnSelect.textContent = '+ Chọn';
                        }
                        tdAction.appendChild(btnSelect);
                        tr.appendChild(tdAction);
                        modalResultsTbody.appendChild(tr);
                    });
                }
            });
        }
    };
})();
