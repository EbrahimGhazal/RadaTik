(function () {
    'use strict';

    var inbox = document.querySelector('[data-ntf-inbox]');
    if (!inbox) {
        return;
    }

    var items = Array.prototype.slice.call(inbox.querySelectorAll('.ntf-item'));
    var focusIndex = items.length > 0 ? 0 : -1;
    var selectAll = document.getElementById('ntf-select-all');
    var checks = Array.prototype.slice.call(inbox.querySelectorAll('.ntf-check:not(:disabled)'));
    var countEl = document.getElementById('ntf-selected-count');
    var markSelectedBtn = document.getElementById('ntf-mark-selected-btn');

    function isTypingTarget(target) {
        if (!target || !(target instanceof Element)) {
            return false;
        }
        return !!target.closest('input, textarea, select, [contenteditable="true"]');
    }

    function setFocus(index) {
        if (items.length === 0) {
            return;
        }
        focusIndex = Math.max(0, Math.min(items.length - 1, index));
        items.forEach(function (item, i) {
            item.classList.toggle('is-focused', i === focusIndex);
        });
        items[focusIndex].focus({ preventScroll: false });
        items[focusIndex].scrollIntoView({ block: 'nearest' });
    }

    function syncSelection() {
        var selected = checks.filter(function (box) { return box.checked; }).length;
        if (countEl) {
            countEl.textContent = selected === 0 ? 'لم يُحدَّد شيء' : ('محدد: ' + selected);
        }
        if (markSelectedBtn) {
            markSelectedBtn.disabled = selected === 0;
        }
        if (selectAll && checks.length > 0) {
            selectAll.checked = selected === checks.length;
            selectAll.indeterminate = selected > 0 && selected < checks.length;
        }
    }

    function toggleFocusedCheck() {
        if (focusIndex < 0) {
            return;
        }
        var box = items[focusIndex].querySelector('.ntf-check:not(:disabled)');
        if (!box) {
            return;
        }
        box.checked = !box.checked;
        box.dispatchEvent(new Event('change', { bubbles: true }));
    }

    function openFocused() {
        if (focusIndex < 0) {
            return;
        }
        var link = items[focusIndex].querySelector('.ntf-title, .ntf-side a');
        if (link) {
            link.click();
        }
    }

    function markFocusedRead() {
        if (focusIndex < 0) {
            return;
        }
        var item = items[focusIndex];
        var markBtn = item.querySelector('[form^="ntf-one-"]');
        var form = markBtn
            ? document.getElementById(markBtn.getAttribute('form'))
            : item.querySelector('form.mark-read-form');
        if (form) {
            form.requestSubmit();
        }
    }

    if (selectAll) {
        selectAll.addEventListener('change', function () {
            checks.forEach(function (box) { box.checked = selectAll.checked; });
            syncSelection();
        });
    }
    checks.forEach(function (box) {
        box.addEventListener('change', syncSelection);
    });
    syncSelection();
    if (items.length > 0) {
        items[0].classList.add('is-focused');
    }

    document.addEventListener('keydown', function (event) {
        if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey) {
            return;
        }
        if (isTypingTarget(event.target)) {
            return;
        }

        var key = (event.key || '').toLowerCase();
        if (key === 'j' || key === 'arrowdown') {
            event.preventDefault();
            setFocus(focusIndex + 1);
            return;
        }
        if (key === 'k' || key === 'arrowup') {
            event.preventDefault();
            setFocus(focusIndex - 1);
            return;
        }
        if (key === 'x') {
            event.preventDefault();
            toggleFocusedCheck();
            return;
        }
        if (key === 'a' && checks.length > 0) {
            event.preventDefault();
            var allChecked = checks.every(function (box) { return box.checked; });
            checks.forEach(function (box) { box.checked = !allChecked; });
            if (selectAll) {
                selectAll.checked = !allChecked;
            }
            syncSelection();
            return;
        }
        if (key === 'enter') {
            event.preventDefault();
            openFocused();
            return;
        }
        if (key === 'm') {
            event.preventDefault();
            markFocusedRead();
        }
    });
})();
