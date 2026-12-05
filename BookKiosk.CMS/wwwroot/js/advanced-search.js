(function () {
    "use strict";

    var activePanel = null;
    var panelSequence = 0;

    function getToggle(form) {
        return form.querySelector("[data-advanced-toggle], [data-advanced-search-toggle]");
    }

    function getPanel(form) {
        return form.querySelector("[data-advanced-panel], [data-advanced-search-panel]");
    }

    function setExpanded(button, panel, expanded, returnFocus) {
        if (expanded && activePanel && activePanel.panel !== panel) {
            setExpanded(activePanel.button, activePanel.panel, false, false);
        }

        button.setAttribute("aria-expanded", String(expanded));
        panel.hidden = !expanded;
        button.classList.toggle("active", expanded);
        panel.classList.toggle("is-open", expanded);

        if (expanded) activePanel = { button: button, panel: panel };
        else if (activePanel && activePanel.panel === panel) activePanel = null;

        if (!expanded && returnFocus) button.focus();
    }

    function validateRanges(form) {
        var pairs = [
            ["sellingPriceMin", "sellingPriceMax"], ["costPriceMin", "costPriceMax"],
            ["minAvailableStock", "maxAvailableStock"], ["physicalStockMin", "physicalStockMax"],
            ["reservedStockMin", "reservedStockMax"], ["availableStockMin", "availableStockMax"],
            ["minPoints", "maxPoints"], ["totalAmountMin", "totalAmountMax"],
            ["totalQuantityMin", "totalQuantityMax"], ["bookCountMin", "bookCountMax"],
            ["receiptCountMin", "receiptCountMax"], ["netSalaryMin", "netSalaryMax"],
            ["fromDate", "toDate"], ["registrationFrom", "registrationTo"]
        ];
        var firstInvalid = null;

        pairs.forEach(function (pair) {
            var min = form.elements[pair[0]], max = form.elements[pair[1]];
            if (!min || !max || min.value === "" || max.value === "") return;

            var isDate = min.type === "date" || max.type === "date";
            var minValue = isDate ? Date.parse(min.value) : Number(String(min.value).replace(/[^0-9.-]/g, ""));
            var maxValue = isDate ? Date.parse(max.value) : Number(String(max.value).replace(/[^0-9.-]/g, ""));
            var invalid = Number.isFinite(minValue) && Number.isFinite(maxValue) && minValue > maxValue;
            max.setCustomValidity(invalid
                ? (isDate ? "Ngày kết thúc phải từ ngày bắt đầu trở đi." : "Giá trị tối đa phải lớn hơn hoặc bằng giá trị tối thiểu.")
                : "");
            if (invalid && !firstInvalid) firstInvalid = max;
        });

        return firstInvalid;
    }

    function initPair(owner, button, panel) {
        if (!button || !panel || owner.dataset.advancedSearchReady === "true") return;

        owner.dataset.advancedSearchReady = "true";
        panel.id = panel.id || "advanced-search-panel-" + (++panelSequence);
        button.setAttribute("aria-controls", panel.id);
        button.setAttribute("aria-haspopup", "dialog");
        panel.setAttribute("role", "region");
        panel.setAttribute("aria-label", "Bộ lọc nâng cao");
        setExpanded(button, panel, false, false);

        button.addEventListener("click", function () {
            setExpanded(button, panel, button.getAttribute("aria-expanded") !== "true", false);
        });

        owner.addEventListener("bookkiosk:advanced-search-applied", function () {
            setExpanded(button, panel, false, false);
        });
    }

    function initForm(form) {
        var button = getToggle(form);
        var panel = getPanel(form);
        if (button && panel) {
            initPair(form, button, panel);
        }

        form.addEventListener("submit", function (event) {
            var firstInvalid = validateRanges(form);
            if (firstInvalid) {
                event.preventDefault();
                if (button && panel) setExpanded(button, panel, true, false);
                firstInvalid.reportValidity();
                firstInvalid.focus();
                return;
            }
            var page = form.elements.page;
            if (page) page.value = "1";
        });
    }

    function createLatestRequest() {
        var controller = null;
        var version = 0;
        return async function (url, options) {
            if (controller) controller.abort();
            controller = new AbortController();
            var current = ++version;
            try {
                var response = await fetch(url, Object.assign({}, options || {}, { signal: controller.signal }));
                if (current !== version) return { stale: true };
                return { stale: false, response: response };
            } catch (error) {
                if (error && error.name === "AbortError") return { stale: true, aborted: true };
                throw error;
            }
        };
    }

    window.BookKioskAdvancedSearch = {
        createLatestRequest: createLatestRequest,
        debounce: function (callback, delay) {
            var timer;
            return function () {
                var args = arguments, context = this;
                clearTimeout(timer);
                timer = setTimeout(function () { callback.apply(context, args); }, delay || 300);
            };
        }
    };

    document.addEventListener("click", function (event) {
        if (!activePanel) return;
        if (activePanel.panel.contains(event.target) || activePanel.button.contains(event.target)) return;
        setExpanded(activePanel.button, activePanel.panel, false, false);
    });

    document.addEventListener("keydown", function (event) {
        if (event.key !== "Escape" || !activePanel) return;
        event.preventDefault();
        setExpanded(activePanel.button, activePanel.panel, false, true);
    });

    document.addEventListener("DOMContentLoaded", function () {
        document.querySelectorAll("form[data-advanced-search], form[data-advanced-search-form]").forEach(initForm);
        document.querySelectorAll("[data-advanced-search-container]").forEach(function (container) {
            initPair(container, getToggle(container), getPanel(container));
        });
    });
})();
