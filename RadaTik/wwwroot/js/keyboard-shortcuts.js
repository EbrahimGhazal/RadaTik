/**
 * RadaTik — Keyboard shortcuts
 * عام: / أو Ctrl+K بحث · ? مساعدة · Esc إغلاق
 * مشتركين: N جديد · A / Ctrl+A تحديد · Shift+نقرة أو Shift+أسهم مدى · F/U/P/E
 */
(function () {
    'use strict';

    const HELP_ID = 'radatikShortcutsHelp';
    const STATE = {
        helpOpen: false,
        bound: false,
        /** فهرس صف الارتكاز ضمن الصفوف الظاهرة (لتحديد المدى) */
        anchorIndex: null,
        /** آخر صف تم التركيز عليه للتوسيع بالأسهم */
        focusIndex: null
    };

    function isEditableTarget(target) {
        if (!target || !(target instanceof Element)) {
            return false;
        }

        const el = target.closest('input, textarea, select, [contenteditable="true"], .select2-search__field, .tox-edit-area');
        if (!el) {
            return false;
        }

        if (el.isContentEditable) {
            return true;
        }

        const tag = el.tagName;
        if (tag === 'TEXTAREA' || tag === 'SELECT') {
            return true;
        }

        if (tag === 'INPUT') {
            const type = (el.getAttribute('type') || 'text').toLowerCase();
            return type !== 'checkbox' && type !== 'radio' && type !== 'button' && type !== 'submit' && type !== 'reset' && type !== 'file';
        }

        return true;
    }

    function isClientsPage() {
        return !!document.querySelector('.radtk-page-clients-index, .radtk-page-emp-clients-index');
    }

    function isClientRowVisible(row) {
        if (!row || !row.classList.contains('client-row')) {
            return false;
        }
        if (row.classList.contains('is-card-hidden')) {
            return false;
        }
        if (row.style.display === 'none') {
            return false;
        }
        const cs = window.getComputedStyle(row);
        if (cs.display === 'none' || cs.visibility === 'hidden') {
            return false;
        }
        return true;
    }

    function getVisibleClientRows() {
        return Array.from(document.querySelectorAll('tr.client-row')).filter(isClientRowVisible);
    }

    function getRowCheckbox(row) {
        return row ? row.querySelector('.client-select-check') : null;
    }

    function setCheckbox(chk, checked) {
        if (!chk || chk.checked === checked) {
            return;
        }
        chk.checked = checked;
        chk.dispatchEvent(new Event('change', { bubbles: true }));
    }

    function syncSelectAllMasters() {
        const visible = getVisibleClientRows();
        const checks = visible.map(getRowCheckbox).filter(Boolean);
        const allChecked = checks.length > 0 && checks.every(function (c) { return c.checked; });
        ['clientsSelectAll', 'clientsSelectAllMobile'].forEach(function (id) {
            const master = document.getElementById(id);
            if (master) {
                master.checked = allChecked;
            }
        });
    }

    function selectAllVisible(checked) {
        if (!isClientsPage()) {
            return false;
        }
        const rows = getVisibleClientRows();
        if (!rows.length) {
            return false;
        }
        rows.forEach(function (row) {
            setCheckbox(getRowCheckbox(row), checked);
        });
        ['clientsSelectAll', 'clientsSelectAllMobile'].forEach(function (id) {
            const master = document.getElementById(id);
            if (master) {
                master.checked = !!checked;
            }
        });
        if (checked) {
            STATE.anchorIndex = 0;
            STATE.focusIndex = rows.length - 1;
        } else {
            STATE.anchorIndex = null;
            STATE.focusIndex = null;
        }
        return true;
    }

    function selectRange(fromIndex, toIndex) {
        const rows = getVisibleClientRows();
        if (!rows.length) {
            return false;
        }
        const start = Math.max(0, Math.min(fromIndex, toIndex));
        const end = Math.min(rows.length - 1, Math.max(fromIndex, toIndex));
        for (let i = start; i <= end; i++) {
            setCheckbox(getRowCheckbox(rows[i]), true);
        }
        syncSelectAllMasters();
        STATE.focusIndex = toIndex;
        const focusRow = rows[toIndex];
        if (focusRow && typeof focusRow.scrollIntoView === 'function') {
            focusRow.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
        }
        return true;
    }

    function extendSelectionByArrow(delta) {
        const rows = getVisibleClientRows();
        if (!rows.length) {
            return false;
        }

        let focus = STATE.focusIndex;
        if (focus == null || focus < 0 || focus >= rows.length) {
            focus = STATE.anchorIndex;
        }
        if (focus == null || focus < 0 || focus >= rows.length) {
            const firstChecked = rows.findIndex(function (row) {
                const chk = getRowCheckbox(row);
                return chk && chk.checked;
            });
            focus = firstChecked >= 0 ? firstChecked : 0;
            STATE.anchorIndex = focus;
            setCheckbox(getRowCheckbox(rows[focus]), true);
            STATE.focusIndex = focus;
            syncSelectAllMasters();
            return true;
        }

        if (STATE.anchorIndex == null) {
            STATE.anchorIndex = focus;
        }

        const next = Math.max(0, Math.min(rows.length - 1, focus + delta));
        if (next === focus && rows.length === 1) {
            setCheckbox(getRowCheckbox(rows[next]), true);
            syncSelectAllMasters();
            return true;
        }

        return selectRange(STATE.anchorIndex, next);
    }

    function clickIfExists(selector) {
        const el = document.querySelector(selector);
        if (!el || el.disabled || el.getAttribute('aria-disabled') === 'true') {
            return false;
        }
        el.click();
        return true;
    }

    function focusSearch() {
        // بحث تنقّل الدور (لوحة أوامر) له أولوية على حقل الهيدر الخامل
        if (window.RadaTikRoleNavSearch && typeof window.RadaTikRoleNavSearch.open === 'function') {
            if (isClientsPage() && isEditableTarget(document.activeElement)) {
                // اترك فلتر جدول المشتركين إذا كان المستخدم يكتب داخله
            } else if (!isClientsPage() || !document.getElementById('clientsMobileSearchInput')) {
                window.RadaTikRoleNavSearch.open('');
                return true;
            }
        }

        const candidates = [];
        if (isClientsPage()) {
            candidates.push(document.getElementById('clientsMobileSearchInput'));
            candidates.push(document.querySelector('#clientsTable_filter input'));
            candidates.push(document.querySelector('.dataTables_filter input'));
        }

        if (window.RadaTikRoleNavSearch && typeof window.RadaTikRoleNavSearch.open === 'function') {
            window.RadaTikRoleNavSearch.open('');
            return true;
        }

        candidates.push(document.getElementById('globalSearch'));

        for (let i = 0; i < candidates.length; i++) {
            const el = candidates[i];
            if (!el || el.disabled) {
                continue;
            }
            try {
                el.focus();
                if (typeof el.select === 'function') {
                    el.select();
                }
                return true;
            } catch (_) {
                /* ignore */
            }
        }
        return false;
    }

    function getOpenModals() {
        return Array.from(document.querySelectorAll('.modal.show'));
    }

    function closeTopModal() {
        const open = getOpenModals();
        if (!open.length || typeof bootstrap === 'undefined') {
            return false;
        }
        const top = open[open.length - 1];
        bootstrap.Modal.getOrCreateInstance(top).hide();
        return true;
    }

    function clearClientSelection() {
        if (!isClientsPage()) {
            return false;
        }
        const checks = document.querySelectorAll('.client-select-check:checked');
        if (!checks.length) {
            return false;
        }
        checks.forEach(function (chk) {
            chk.checked = false;
            chk.dispatchEvent(new Event('change', { bubbles: true }));
        });
        const selectAll = document.getElementById('clientsSelectAll');
        const selectAllMobile = document.getElementById('clientsSelectAllMobile');
        if (selectAll) selectAll.checked = false;
        if (selectAllMobile) selectAllMobile.checked = false;
        STATE.anchorIndex = null;
        STATE.focusIndex = null;
        return true;
    }

    function toggleSelectAllVisible() {
        if (!isClientsPage()) {
            return false;
        }
        const rows = getVisibleClientRows();
        const checks = rows.map(getRowCheckbox).filter(Boolean);
        const allChecked = checks.length > 0 && checks.every(function (c) { return c.checked; });
        return selectAllVisible(!allChecked);
    }

    function ensureHelpModal() {
        let modal = document.getElementById(HELP_ID);
        if (modal) {
            return modal;
        }

        modal = document.createElement('div');
        modal.id = HELP_ID;
        modal.className = 'modal fade radatik-shortcuts-help';
        modal.tabIndex = -1;
        modal.setAttribute('aria-labelledby', HELP_ID + 'Label');
        modal.setAttribute('aria-hidden', 'true');
        modal.innerHTML = [
            '<div class="modal-dialog modal-dialog-centered modal-lg modal-dialog-scrollable">',
            '  <div class="modal-content">',
            '    <div class="modal-header">',
            '      <h5 class="modal-title" id="' + HELP_ID + 'Label"><i class="fas fa-keyboard text-primary"></i> اختصارات لوحة المفاتيح</h5>',
            '      <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="إغلاق"></button>',
            '    </div>',
            '    <div class="modal-body">',
            '      <p class="text-muted small mb-3">تعمل الاختصارات خارج حقول الكتابة. اضغط <kbd>?</kbd> لإظهار هذه القائمة في أي وقت.</p>',
            '      <div class="radatik-shortcuts-grid">',
            '        <section>',
            '          <h6>عام</h6>',
            '          <ul class="radatik-shortcuts-list">',
            '            <li><kbd>/</kbd> أو <kbd>Ctrl</kbd>+<kbd>K</kbd> <span>التركيز على البحث</span></li>',
            '            <li><kbd>?</kbd> <span>عرض الاختصارات</span></li>',
            '            <li><kbd>Esc</kbd> <span>إغلاق النافذة / إلغاء التحديد</span></li>',
            '          </ul>',
            '        </section>',
            '        <section>',
            '          <h6>صفحة المشتركين</h6>',
            '          <ul class="radatik-shortcuts-list">',
            '            <li><kbd>N</kbd> <span>إضافة مشترك جديد</span></li>',
            '            <li><kbd>Ctrl</kbd>+<kbd>A</kbd> <span>تحديد كل الظاهر</span></li>',
            '            <li><kbd>A</kbd> <span>تبديل تحديد الظاهر</span></li>',
            '            <li><kbd>Shift</kbd>+نقرة <span>تحديد مجموعة متتالية</span></li>',
            '            <li><kbd>Shift</kbd>+<kbd>↑</kbd>/<kbd>↓</kbd> <span>توسيع التحديد</span></li>',
            '            <li><kbd>F</kbd> <span>تجميد المحدد</span></li>',
            '            <li><kbd>U</kbd> <span>تفعيل المحدد</span></li>',
            '            <li><kbd>P</kbd> <span>تغيير بروفايل المحدد</span></li>',
            '            <li><kbd>E</kbd> <span>تعديل تاريخ الانتهاء</span></li>',
            '          </ul>',
            '        </section>',
            '      </div>',
            '    </div>',
            '    <div class="modal-footer">',
            '      <button type="button" class="btn btn-secondary" data-bs-dismiss="modal">إغلاق</button>',
            '    </div>',
            '  </div>',
            '</div>'
        ].join('');

        document.body.appendChild(modal);
        modal.addEventListener('shown.bs.modal', function () { STATE.helpOpen = true; });
        modal.addEventListener('hidden.bs.modal', function () { STATE.helpOpen = false; });
        return modal;
    }

    function showHelp() {
        if (typeof bootstrap === 'undefined') {
            return false;
        }
        const modal = ensureHelpModal();
        bootstrap.Modal.getOrCreateInstance(modal).show();
        return true;
    }

    function hideHelp() {
        const modal = document.getElementById(HELP_ID);
        if (!modal || typeof bootstrap === 'undefined') {
            return false;
        }
        if (!modal.classList.contains('show')) {
            return false;
        }
        bootstrap.Modal.getOrCreateInstance(modal).hide();
        return true;
    }

    function handleClientsShortcut(key, e) {
        if (!isClientsPage()) {
            return false;
        }

        if (e.shiftKey && (key === 'arrowdown' || key === 'arrowup')) {
            e.preventDefault();
            return extendSelectionByArrow(key === 'arrowdown' ? 1 : -1);
        }

        if (key === 'n') {
            const link = document.querySelector(
                'a[href*="new-subscriber-wizard"], a[href*="NewSubscriber"], a.btn-success[href*="wizard"]'
            );
            if (link) {
                e.preventDefault();
                link.click();
                return true;
            }
            return false;
        }

        if (key === 'a') {
            e.preventDefault();
            return toggleSelectAllVisible();
        }

        if (key === 'f') {
            e.preventDefault();
            return clickIfExists('#btnBulkFreezeSelected');
        }

        if (key === 'u') {
            e.preventDefault();
            return clickIfExists('#btnBulkUnfreezeSelected');
        }

        if (key === 'p') {
            e.preventDefault();
            return clickIfExists('#btnOpenBulkChangeProfile');
        }

        if (key === 'e') {
            e.preventDefault();
            return clickIfExists('#btnOpenBulkExpiration');
        }

        return false;
    }

    function onClientsPointerDown(e) {
        if (!isClientsPage()) {
            return;
        }

        const selectHit = e.target.closest('.client-select-check, .clients-select-hit, .clients-select-cell');
        if (!selectHit) {
            return;
        }

        const row = selectHit.closest('tr.client-row');
        if (!row) {
            return;
        }

        const rows = getVisibleClientRows();
        const idx = rows.indexOf(row);
        if (idx < 0) {
            return;
        }

        if (e.shiftKey && STATE.anchorIndex != null) {
            e.preventDefault();
            e.stopPropagation();
            selectRange(STATE.anchorIndex, idx);
            return;
        }

        // نقر عادي على خانة التحديد: حدّث نقطة الارتكاز بعد اكتمال التبديل
        STATE.anchorIndex = idx;
        STATE.focusIndex = idx;
    }

    function onKeyDown(e) {
        if (e.defaultPrevented) {
            return;
        }

        const key = (e.key || '').toLowerCase();
        const code = e.code || '';
        const typing = isEditableTarget(e.target);
        const ctrlOrMeta = e.ctrlKey || e.metaKey;

        if (key === 'escape') {
            if (window.RadaTikRoleNavSearch &&
                typeof window.RadaTikRoleNavSearch.isOpen === 'function' &&
                window.RadaTikRoleNavSearch.isOpen() &&
                typeof window.RadaTikRoleNavSearch.close === 'function') {
                e.preventDefault();
                window.RadaTikRoleNavSearch.close();
                return;
            }
            if (hideHelp()) {
                e.preventDefault();
                return;
            }
            if (closeTopModal()) {
                e.preventDefault();
                return;
            }
            if (!typing && clearClientSelection()) {
                e.preventDefault();
            }
            return;
        }

        if (typing) {
            // داخل الحقول: اترك Ctrl+A للمتصفح، واسمح فقط بـ Ctrl+K للبحث
            if (ctrlOrMeta && (key === 'k' || code === 'KeyK')) {
                e.preventDefault();
                focusSearch();
                return;
            }
            return;
        }

        // مساعدة
        if (!ctrlOrMeta && (key === '?' || (e.shiftKey && (code === 'Slash' || key === '/')))) {
            e.preventDefault();
            showHelp();
            return;
        }

        // بحث
        if ((ctrlOrMeta && (key === 'k' || code === 'KeyK')) || (!ctrlOrMeta && !e.altKey && (key === '/' || code === 'Slash') && !e.shiftKey)) {
            e.preventDefault();
            focusSearch();
            return;
        }

        // تحديد الكل الظاهر
        if (ctrlOrMeta && !e.altKey && (key === 'a' || code === 'KeyA') && isClientsPage()) {
            e.preventDefault();
            selectAllVisible(true);
            return;
        }

        if (ctrlOrMeta || e.altKey) {
            return;
        }

        handleClientsShortcut(key, e);
    }

    function annotateSearchHints() {
        const global = document.getElementById('globalSearch');
        if (global && !global.title) {
            global.title = 'اختصار: / أو Ctrl+K';
        }
        const clients = document.getElementById('clientsMobileSearchInput');
        if (clients && !clients.dataset.shortcutHint) {
            clients.dataset.shortcutHint = '1';
            const prev = clients.getAttribute('title') || '';
            clients.title = (prev ? prev + ' — ' : '') + 'اختصار: / أو Ctrl+K';
        }
    }

    function init() {
        if (STATE.bound) {
            return;
        }
        STATE.bound = true;
        document.addEventListener('keydown', onKeyDown, true);
        document.addEventListener('click', onClientsPointerDown, true);
        annotateSearchHints();

        const actions = document.querySelector('.header-actions');
        if (actions && !document.getElementById('radatikShortcutsHintBtn')) {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.id = 'radatikShortcutsHintBtn';
            btn.className = 'header-btn';
            btn.title = 'اختصارات لوحة المفاتيح (?)';
            btn.setAttribute('aria-label', 'اختصارات لوحة المفاتيح');
            btn.innerHTML = '<i class="fas fa-keyboard"></i>';
            btn.addEventListener('click', function (ev) {
                ev.preventDefault();
                showHelp();
            });
            actions.appendChild(btn);
        }
    }

    window.RadatikShortcuts = {
        init: init,
        showHelp: showHelp,
        focusSearch: focusSearch,
        isEditableTarget: isEditableTarget,
        selectAllVisible: selectAllVisible,
        selectRange: selectRange
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
