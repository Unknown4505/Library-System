(function () {
    "use strict";

    const validation = window.BookKioskValidation;
    const initializedForms = new WeakSet();
    const initializedToggles = new WeakSet();
    const rangeOwner = "advanced-search-range";
    const valuePairs = [
        ["sellingPriceMin", "sellingPriceMax"], ["costPriceMin", "costPriceMax"],
        ["minAvailableStock", "maxAvailableStock"], ["physicalStockMin", "physicalStockMax"],
        ["reservedStockMin", "reservedStockMax"], ["availableStockMin", "availableStockMax"],
        ["minPoints", "maxPoints"], ["totalAmountMin", "totalAmountMax"],
        ["totalQuantityMin", "totalQuantityMax"], ["bookCountMin", "bookCountMax"],
        ["receiptCountMin", "receiptCountMax"], ["netSalaryMin", "netSalaryMax"]
    ];
    const datePairs = [
        ["fromDate", "toDate"], ["registrationFrom", "registrationTo"],
        ["lastImportFrom", "lastImportTo"], ["effectiveFrom", "effectiveTo"],
        ["createdFrom", "createdTo"], ["redeemedFrom", "redeemedTo"],
        ["releasedFrom", "releasedTo"], ["paidFrom", "paidTo"]
    ];

    function hasAdvancedValue(panel) {
        return Array.from(panel.querySelectorAll("input:not([type=hidden]), select"))
            .some(field => field.value !== "");
    }

    function setExpanded(button, panel, expanded) {
        button.setAttribute("aria-expanded", String(expanded));
        panel.hidden = !expanded;
        button.classList.toggle("active", expanded);
    }

    function fieldValue(field) {
        if (field.matches?.("[data-money-input]")) {
            const exact = field.dataset.moneyExact === "true";
            return window.BookKioskMoneyInput?.getValue(field, { nullable: true, exact })
                ?? { valid: false, value: null };
        }

        const value = String(field.value ?? "").trim();
        return { valid: true, value: value || null };
    }

    function rangeField(form, name) {
        const field = form.elements[name];
        if (field?.dataset?.moneyCanonical === 'true')
            return form.elements[`${name}__display`] ?? form.querySelector(`[name="${CSS.escape(name)}__display"]`);
        return field;
    }

    function compareValues(min, max) {
        const minResult = fieldValue(min);
        const maxResult = fieldValue(max);
        if (!minResult.valid || !maxResult.valid) return { valid: false, comparable: false };
        if (minResult.value == null || maxResult.value == null) return { valid: true, comparable: false };

        const comparison = validation?.compareCanonicalIntegers(minResult.value, maxResult.value);
        return { valid: comparison == null || comparison <= 0, comparable: comparison != null };
    }

    function validatePairs(form, pairs, isDate) {
        let valid = true;
        for (const [minName, maxName] of pairs) {
            const min = rangeField(form, minName);
            const max = rangeField(form, maxName);
            if (!min || !max) continue;

            let invalid = false;
            if (isDate) {
                invalid = !(validation?.validateDateRange(min, max, {
                    owner: rangeOwner,
                    message: "Ngày đến phải sau hoặc cùng ngày bắt đầu."
                }) ?? !(min.value && max.value && min.value > max.value));
            } else {
                const result = compareValues(min, max);
                invalid = result.comparable && !result.valid;
                valid = valid && result.valid;
            }

            if (!isDate)
                validation?.setOwnedValidity(
                    max,
                    rangeOwner,
                    invalid ? "Giá trị tối đa phải lớn hơn hoặc bằng giá trị tối thiểu." : ""
                );
            valid = valid && !invalid;
        }
        return valid;
    }

    function validateRanges(form) {
        const valuesValid = validatePairs(form, valuePairs, false);
        const datesValid = validatePairs(form, datePairs, true);
        return valuesValid && datesValid;
    }

    function initForm(form) {
        if (!form || initializedForms.has(form)) return;
        initializedForms.add(form);

        const button = form.querySelector("[data-advanced-toggle], [data-advanced-search-toggle]");
        const panel = form.querySelector("[data-advanced-panel], [data-advanced-search-panel]");
        if (button && panel) {
            setExpanded(button, panel, hasAdvancedValue(panel));
            button.addEventListener("click", () => {
                setExpanded(button, panel, button.getAttribute("aria-expanded") !== "true");
            });
        }

        const revalidate = event => {
            if (event.target?.matches?.("input, select")) validateRanges(form);
        };
        form.addEventListener("input", revalidate);
        form.addEventListener("change", revalidate);
        form.addEventListener("submit", event => {
            if (!validateRanges(form)) {
                event.preventDefault();
                validation?.focusFirstInvalid(form);
                return;
            }
            const page = form.elements.page;
            if (page) page.value = "1";
        });
    }

    function initStandaloneToggle(button) {
        if (!button || initializedToggles.has(button) || button.closest('form')) return;
        const container = button.closest('.modal-body') ?? button.parentElement;
        const panel = container?.querySelector('[data-advanced-panel], [data-advanced-search-panel]');
        if (!panel) return;
        initializedToggles.add(button);
        setExpanded(button, panel, hasAdvancedValue(panel));
        button.addEventListener('click', () => {
            setExpanded(button, panel, button.getAttribute('aria-expanded') !== 'true');
        });
    }

    function createLatestRequest() {
        let controller = null;
        let version = 0;
        return async function (url, options) {
            controller?.abort();
            controller = new AbortController();
            const current = ++version;
            try {
                const response = await fetch(url, Object.assign({}, options || {}, { signal: controller.signal }));
                if (current !== version) return { stale: true };
                return { stale: false, response };
            } catch (error) {
                if (error?.name === "AbortError") return { stale: true, aborted: true };
                throw error;
            }
        };
    }

    window.BookKioskAdvancedSearch = Object.freeze({
        createLatestRequest,
        validateRanges,
        debounce(callback, delay) {
            let timer;
            return function () {
                const args = arguments;
                const context = this;
                clearTimeout(timer);
                timer = setTimeout(() => callback.apply(context, args), delay || 300);
            };
        }
    });

    document.addEventListener("DOMContentLoaded", () => {
        document.querySelectorAll("form[data-advanced-search], form[data-advanced-search-form]").forEach(initForm);
        document.querySelectorAll("[data-advanced-search-toggle]").forEach(button => {
            const form = button.closest('form');
            if (form) initForm(form);
            else initStandaloneToggle(button);
        });
    });
})();
