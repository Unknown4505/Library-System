(() => {
    'use strict';

    const selector = 'input[type="date"], input[type="time"], input[type="datetime-local"]';

    function navigationLabels(instance) {
        if (instance.prevMonthNav) {
            instance.prevMonthNav.title = 'Tháng trước';
            instance.prevMonthNav.setAttribute('aria-label', 'Tháng trước');
        }
        if (instance.nextMonthNav) {
            instance.nextMonthNav.title = 'Tháng sau';
            instance.nextMonthNav.setAttribute('aria-label', 'Tháng sau');
        }
    }

    function vietnameseLocale() {
        const source = window.flatpickr?.l10ns?.vn ?? {};
        return {
            ...source,
            firstDayOfWeek: 1,
            rangeSeparator: ' đến ',
            weekAbbreviation: 'Tuần',
            scrollTitle: 'Cuộn để tăng',
            toggleTitle: 'Nhấn để chuyển đổi',
            yearAriaLabel: 'Năm',
            monthAriaLabel: 'Tháng',
            hourAriaLabel: 'Giờ',
            minuteAriaLabel: 'Phút',
            time_24hr: true
        };
    }

    function pickerOptions(input) {
        const type = input.type;
        const common = {
            locale: vietnameseLocale(),
            altInput: true,
            allowInput: true,
            disableMobile: true,
            altInputClass: `${input.className} bookkiosk-datetime-display`,
            onReady: [(_selectedDates, _dateText, instance) => {
                const display = instance.altInput;
                if (display) {
                    display.required = input.required;
                    display.disabled = input.disabled;
                    display.readOnly = input.readOnly;
                    display.autocomplete = 'off';
                    display.setAttribute('aria-label', input.getAttribute('aria-label') ?? input.name ?? input.id);
                }
                navigationLabels(instance);
            }],
            onOpen: [(_selectedDates, _dateText, instance) => navigationLabels(instance)]
        };

        if (type === 'time') {
            return {
                ...common,
                enableTime: true,
                noCalendar: true,
                time_24hr: true,
                dateFormat: 'H:i',
                altFormat: 'H:i',
                minuteIncrement: Math.max(1, Math.floor(Number(input.step || 60) / 60)),
                defaultHour: 8,
                defaultMinute: 0
            };
        }

        if (type === 'datetime-local') {
            return {
                ...common,
                enableTime: true,
                time_24hr: true,
                dateFormat: 'Y-m-d\\TH:i',
                altFormat: 'd/m/Y H:i',
                ariaDateFormat: 'd/m/Y',
                minuteIncrement: Math.max(1, Math.floor(Number(input.step || 60) / 60))
            };
        }

        return {
            ...common,
            dateFormat: 'Y-m-d',
            altFormat: 'd/m/Y',
            ariaDateFormat: 'd/m/Y'
        };
    }

    function initialize(root = document) {
        if (!window.flatpickr) return;
        const inputs = root.matches?.(selector) ? [root] : root.querySelectorAll?.(selector) ?? [];
        inputs.forEach(input => {
            if (!input._flatpickr) window.flatpickr(input, pickerOptions(input));
        });
    }

    function sync(input) {
        const instance = input?._flatpickr;
        if (!instance) return;
        if (!input.value) {
            instance.clear(false);
            return;
        }

        const type = input.dataset.datetimePickerType;
        const parseFormat = type === 'time' && /^\d{2}:\d{2}:\d{2}/.test(input.value)
            ? 'H:i:S'
            : type === 'datetime-local' && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}/.test(input.value)
                ? 'Y-m-d\\TH:i:S'
                : instance.config.dateFormat;
        instance.setDate(input.value, false, parseFormat);
    }

    function setDisabled(input, disabled) {
        if (!input) return;
        input.disabled = disabled;
        if (input._flatpickr?.altInput) input._flatpickr.altInput.disabled = disabled;
    }

    function rememberTypes(root = document) {
        root.querySelectorAll?.(selector).forEach(input => {
            input.dataset.datetimePickerType = input.type;
        });
    }

    rememberTypes();
    initialize();

    document.addEventListener('reset', event => {
        window.setTimeout(() => {
            event.target.querySelectorAll?.('input[data-datetime-picker-type]').forEach(sync);
        }, 0);
    }, true);

    new MutationObserver(records => {
        records.forEach(record => record.addedNodes.forEach(node => {
            if (!(node instanceof Element)) return;
            rememberTypes(node.matches?.(selector) ? node.parentElement : node);
            initialize(node);
        }));
    }).observe(document.body, { childList: true, subtree: true });

    window.BookKioskDateTimePicker = { initialize, sync, setDisabled };
})();
