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
    let activePanel = null;
    let panelSequence = 0;

    function getToggle(owner) {
        return owner.querySelector("[data-advanced-toggle], [data-advanced-search-toggle]");
    }

    function getPanel(owner) {
        return owner.querySelector("[data-advanced-panel], [data-advanced-search-panel]");
    }

    function hasAdvancedValue(panel) {
        return Array.from(panel.querySelectorAll("input:not([type=hidden]), select"))
            .some(field => field.value !== "");
    }

    function setExpanded(button, panel, expanded, returnFocus = false, owner = null) {
        if (expanded && activePanel && activePanel.panel !== panel)
            setExpanded(activePanel.button, activePanel.panel, false, false, activePanel.owner);

        button.setAttribute("aria-expanded", String(expanded));
        panel.hidden = !expanded;
        button.classList.toggle("active", expanded);
        panel.classList.toggle("is-open", expanded);

        if (expanded) activePanel = { owner: owner ?? button.closest("form") ?? button.parentElement, button, panel };
        else if (activePanel?.panel === panel) activePanel = null;

        if (!expanded && returnFocus) button.focus();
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
        if (field?.dataset?.moneyCanonical === "true")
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

    function initPair(owner, button, panel) {
        if (!owner || !button || !panel || initializedToggles.has(button)) return;
        initializedToggles.add(button);

        panel.id = panel.id || `advanced-search-panel-${++panelSequence}`;
        button.setAttribute("aria-controls", panel.id);
        button.setAttribute("aria-haspopup", "dialog");
        panel.setAttribute("role", "region");
        panel.setAttribute("aria-label", "Bộ lọc nâng cao");
        // Trạng thái đóng/mở là presentation state, không được suy ra từ giá trị
        // filter đã áp dụng hoặc business default (ví dụ checkbox checked).
        setExpanded(button, panel, false, false, owner);

        button.addEventListener("click", () => {
            setExpanded(button, panel, button.getAttribute("aria-expanded") !== "true", false, owner);
        });
        owner.addEventListener("bookkiosk:advanced-search-applied", () => {
            setExpanded(button, panel, false, false, owner);
        });
    }

    function initForm(form) {
        if (!form || initializedForms.has(form)) return;
        initializedForms.add(form);
        const button = getToggle(form);
        const panel = getPanel(form);
        initPair(form, button, panel);

        const revalidate = event => {
            if (event.target?.matches?.("input, select")) validateRanges(form);
        };
        form.addEventListener("input", revalidate);
        form.addEventListener("change", revalidate);
        form.addEventListener("submit", event => {
            if (!validateRanges(form)) {
                event.preventDefault();
                if (button && panel) setExpanded(button, panel, true, false, form);
                validation?.focusFirstInvalid(form);
                return;
            }
            const page = form.elements.page;
            if (page) page.value = "1";
        });
    }

    function initStandaloneToggle(button) {
        if (!button || button.closest("form")) return;
        const owner = button.closest("[data-advanced-search-container]")
            ?? button.closest(".modal-body")
            ?? button.parentElement;
        initPair(owner, button, getPanel(owner));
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

    document.addEventListener("click", event => {
        if (!activePanel) return;
        const target = event.target;
        if (activePanel.owner?.contains(target) || activePanel.panel.contains(target) || activePanel.button.contains(target)) return;
        if (target.closest?.(".flatpickr-calendar")) return;
        setExpanded(activePanel.button, activePanel.panel, false, false, activePanel.owner);
    });

    document.addEventListener("keydown", event => {
        if (event.key !== "Escape" || !activePanel) return;
        event.preventDefault();
        setExpanded(activePanel.button, activePanel.panel, false, true, activePanel.owner);
    });

    document.addEventListener("DOMContentLoaded", () => {
        document.querySelectorAll("form[data-advanced-search], form[data-advanced-search-form]").forEach(initForm);
        document.querySelectorAll("[data-advanced-search-toggle]").forEach(button => {
            const form = button.closest("form");
            if (form) initForm(form);
            else initStandaloneToggle(button);
        });
        document.querySelectorAll("[data-advanced-search-container]").forEach(owner => {
            initPair(owner, getToggle(owner), getPanel(owner));
        });
    });
})();
