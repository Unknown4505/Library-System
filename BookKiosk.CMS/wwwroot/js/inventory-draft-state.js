(() => {
    'use strict';

    function create() {
        const states = new Map();
        const key = (kind, bookId) => `${kind}:${bookId}`;

        return Object.freeze({
            reject(kind, bookId, rawValue, message) {
                states.set(key(kind, bookId), { rawValue: String(rawValue ?? ''), message });
            },
            accept(kind, bookId) {
                states.delete(key(kind, bookId));
            },
            value(kind, bookId, committedValue) {
                return states.get(key(kind, bookId))?.rawValue ?? committedValue;
            },
            error(kind, bookId) {
                return states.get(key(kind, bookId))?.message ?? '';
            },
            remove(bookId) {
                states.delete(key('quantity', bookId));
                states.delete(key('price', bookId));
            },
            clear() {
                states.clear();
            },
            hasErrors() {
                return states.size > 0;
            }
        });
    }

    window.BookKioskInventoryDraftState = Object.freeze({ create });
})();
