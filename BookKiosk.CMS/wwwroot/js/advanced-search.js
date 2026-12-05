(function () {
    "use strict";

    function hasAdvancedValue(panel) {
        return Array.from(panel.querySelectorAll("input:not([type=hidden]), select"))
            .some(function (field) { return field.value !== ""; });
    }

    function setExpanded(button, panel, expanded) {
        button.setAttribute("aria-expanded", String(expanded));
        panel.hidden = !expanded;
        button.classList.toggle("active", expanded);
    }

    function validateRanges(form) {
        var pairs = [
            ["sellingPriceMin", "sellingPriceMax"], ["costPriceMin", "costPriceMax"],
            ["minAvailableStock", "maxAvailableStock"], ["physicalStockMin", "physicalStockMax"],
            ["reservedStockMin", "reservedStockMax"], ["availableStockMin", "availableStockMax"],
            ["minPoints", "maxPoints"], ["totalAmountMin", "totalAmountMax"],
            ["totalQuantityMin", "totalQuantityMax"], ["bookCountMin", "bookCountMax"],
            ["receiptCountMin", "receiptCountMax"], ["netSalaryMin", "netSalaryMax"]
        ];
        var valid = true;
        pairs.forEach(function (pair) {
            var min = form.elements[pair[0]], max = form.elements[pair[1]];
            if (!min || !max || min.value === "" || max.value === "") return;
            var minValue = Number(String(min.value).replace(/[^0-9.-]/g, ""));
            var maxValue = Number(String(max.value).replace(/[^0-9.-]/g, ""));
            var invalid = Number.isFinite(minValue) && Number.isFinite(maxValue) && minValue > maxValue;
            max.setCustomValidity(invalid ? "Giá trị tối đa phải lớn hơn hoặc bằng giá trị tối thiểu." : "");
            valid = valid && !invalid;
        });
        return valid;
    }

    function initForm(form) {
        var button = form.querySelector("[data-advanced-toggle]");
        var panel = form.querySelector("[data-advanced-panel]");
        if (button && panel) {
            var startsCollapsed = form.dataset.advancedInitial === "collapsed";
            setExpanded(button, panel, startsCollapsed ? false : hasAdvancedValue(panel));
            button.addEventListener("click", function () {
                setExpanded(button, panel, button.getAttribute("aria-expanded") !== "true");
            });
        }
        form.addEventListener("submit", function (event) {
            if (!validateRanges(form)) {
                event.preventDefault();
                if (button && panel) setExpanded(button, panel, true);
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

    document.addEventListener("DOMContentLoaded", function () {
        document.querySelectorAll("form[data-advanced-search]").forEach(initForm);
    });
})();
