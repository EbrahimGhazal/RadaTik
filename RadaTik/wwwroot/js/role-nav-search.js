/**
 * RadaTik — Role navigation + in-page content search
 * يبحث في قائمة الدور الحالي + كل العناوين/الحقول/الأقسام الظاهرة في الصفحة الحالية.
 */
(function () {
    'use strict';

    var root = null;
    var input = null;
    var resultsEl = null;
    var navItems = [];
    var filtered = [];
    var activeIndex = 0;
    var open = false;
    var lastFocus = null;
    var highlightTimer = null;
    var PAGE_MARK = 'data-rt-search-id';

    function parseData() {
        var node = document.getElementById('roleNavSearchData');
        if (!node) {
            return [];
        }
        try {
            var data = JSON.parse(node.textContent || '[]');
            return Array.isArray(data) ? data : [];
        } catch (_) {
            return [];
        }
    }

    function normalize(text) {
        return String(text || '')
            .toLowerCase()
            .replace(/[أإآ]/g, 'ا')
            .replace(/ى/g, 'ي')
            .replace(/ة/g, 'ه')
            .replace(/[\u064B-\u065F]/g, '')
            .replace(/\s+/g, ' ')
            .trim();
    }

    function visible(el) {
        if (!el || !(el instanceof Element)) {
            return false;
        }
        if (el.closest('[hidden], [aria-hidden="true"], .d-none, .visually-hidden, template, script, style, noscript')) {
            return false;
        }
        var style = window.getComputedStyle(el);
        if (style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') {
            return false;
        }
        var rect = el.getBoundingClientRect();
        return rect.width > 0 || rect.height > 0 || el.offsetParent !== null;
    }

    function cleanText(el) {
        if (!el) {
            return '';
        }
        var clone = el.cloneNode(true);
        clone.querySelectorAll('script, style, noscript, .badge, .visually-hidden, [aria-hidden="true"]').forEach(function (n) {
            n.remove();
        });
        return String(clone.textContent || '')
            .replace(/\s+/g, ' ')
            .trim();
    }

    function ensureSearchId(el, index) {
        var existing = el.getAttribute(PAGE_MARK);
        if (existing) {
            return existing;
        }
        var id = 'rtsp-' + index;
        el.setAttribute(PAGE_MARK, id);
        if (!el.id) {
            el.id = id;
        }
        return el.id || id;
    }

    function pageRoot() {
        return document.querySelector('main.page-content') || document.querySelector('.page-content') || document.body;
    }

    function collectPageItems() {
        var rootEl = pageRoot();
        if (!rootEl) {
            return [];
        }

        var selectors = [
            'h1', 'h2', 'h3', 'h4', 'h5', 'h6',
            'label',
            'legend',
            '.card-title',
            '.section-title',
            '.page-title',
            '.modal-title',
            '.nav-link',
            '.nav-tabs .nav-link',
            '[role="tab"]',
            'th',
            '.form-label',
            '.form-check-label',
            'button.btn',
            'a.btn',
            '[data-search]',
            '[data-rt-search]',
            '.alert .alert-message',
            '.list-group-item',
            'summary'
        ];

        var nodes = Array.from(rootEl.querySelectorAll(selectors.join(',')));
        var items = [];
        var seen = Object.create(null);
        var idx = 0;

        nodes.forEach(function (el) {
            if (!visible(el)) {
                return;
            }
            // تجاهل عناصر الهيدر/السايدبار/البحث نفسها إن وُجدت داخل page-content بالخطأ
            if (el.closest('.role-nav-search, .header-shell, .sidebar, .app-mobile-dock')) {
                return;
            }

            var text = cleanText(el);
            if (!text || text.length < 2 || text.length > 120) {
                return;
            }
            // تجاهل أزرار أيقونة فقط تقريبًا
            if (/^[^\u0600-\u06FFa-zA-Z0-9]+$/.test(text)) {
                return;
            }

            var key = normalize(text);
            if (!key || seen[key]) {
                return;
            }
            seen[key] = true;

            var targetId = ensureSearchId(el, idx++);
            var section = '';
            var card = el.closest('.card, .cs-panel, section, .tab-pane, .modal');
            if (card) {
                var titleEl = card.querySelector('.card-title, h2, h3, h4, .cs-panel__title, .modal-title');
                if (titleEl && titleEl !== el) {
                    section = cleanText(titleEl).slice(0, 60);
                }
            }

            var tag = (el.tagName || '').toLowerCase();
            var hint = 'في هذه الصفحة';
            if (tag === 'label' || el.classList.contains('form-label') || el.classList.contains('form-check-label')) {
                hint = 'حقل في هذه الصفحة';
            } else if (/^h[1-6]$/.test(tag) || el.classList.contains('card-title')) {
                hint = 'قسم في هذه الصفحة';
            } else if (el.matches('.nav-link, [role="tab"]')) {
                hint = 'تبويب في هذه الصفحة';
            }

            items.push({
                id: 'page:' + targetId,
                title: text,
                href: '#' + targetId,
                icon: tag === 'label' || el.classList.contains('form-label')
                    ? 'fas fa-i-cursor'
                    : el.matches('.nav-link, [role="tab"]')
                        ? 'fas fa-folder-open'
                        : 'fas fa-file-lines',
                section: section || 'الصفحة الحالية',
                hint: hint,
                keywords: [text, section],
                kind: 'page',
                pageTarget: targetId
            });
        });

        return items;
    }

    function scoreItem(item, needle) {
        if (!needle) {
            return item.kind === 'page' ? 0 : 1;
        }
        var title = normalize(item.title);
        var section = normalize(item.section);
        var hint = normalize(item.hint);
        var keywords = (item.keywords || []).map(normalize);
        var score = 0;
        if (title === needle) {
            score = 100;
        } else if (title.indexOf(needle) === 0) {
            score = 90;
        } else if (title.indexOf(needle) >= 0) {
            score = 80;
        } else {
            for (var i = 0; i < keywords.length; i++) {
                if (keywords[i] === needle) {
                    score = 75;
                    break;
                }
                if (keywords[i].indexOf(needle) >= 0) {
                    score = 65;
                    break;
                }
            }
            if (!score && (section.indexOf(needle) >= 0 || hint.indexOf(needle) >= 0)) {
                score = 40;
            }
        }
        if (!score) {
            return 0;
        }
        // فضّل نتائج الصفحة الحالية قليلًا عند التساوي المنطقي
        if (item.kind === 'page') {
            score += 8;
        } else if (item.kind === 'deep') {
            score += 3;
        }
        return score;
    }

    function filterItems(query) {
        var needle = normalize(query);
        var pageItems = collectPageItems();
        var pool = navItems.concat(pageItems);

        if (!needle) {
            // بدون استعلام: أهم عناصر القائمة + عيّنة من الصفحة
            var navSample = navItems.slice(0, 10);
            var pageSample = pageItems.slice(0, 8);
            return navSample.concat(pageSample);
        }

        return pool
            .map(function (item) {
                return { item: item, score: scoreItem(item, needle) };
            })
            .filter(function (row) {
                return row.score > 0;
            })
            .sort(function (a, b) {
                if (b.score !== a.score) {
                    return b.score - a.score;
                }
                // صفحة قبل قائمة عند نفس الدرجة
                var ak = a.item.kind === 'page' ? 0 : 1;
                var bk = b.item.kind === 'page' ? 0 : 1;
                return ak - bk;
            })
            .slice(0, 28)
            .map(function (row) {
                return row.item;
            });
    }

    function escapeHtml(value) {
        return String(value || '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    function kindBadge(item) {
        if (item.kind === 'page') {
            return '<span class="role-nav-search__badge role-nav-search__badge--page">صفحة</span>';
        }
        if (item.kind === 'deep') {
            return '<span class="role-nav-search__badge role-nav-search__badge--deep">إعداد</span>';
        }
        return '<span class="role-nav-search__badge">قائمة</span>';
    }

    function render() {
        if (!resultsEl) {
            return;
        }
        if (!filtered.length) {
            resultsEl.innerHTML = '<li class="role-nav-search__empty">لا توجد نتائج مطابقة في القائمة أو هذه الصفحة</li>';
            return;
        }

        resultsEl.innerHTML = filtered
            .map(function (item, index) {
                var metaParts = [];
                if (item.section) {
                    metaParts.push(item.section);
                }
                if (item.hint) {
                    metaParts.push(item.hint);
                }
                return (
                    '<li role="option">' +
                    '<button type="button" class="role-nav-search__item' +
                    (index === activeIndex ? ' is-active' : '') +
                    '" data-index="' +
                    index +
                    '" data-href="' +
                    escapeHtml(item.href) +
                    '" data-kind="' +
                    escapeHtml(item.kind || 'nav') +
                    '" data-page-target="' +
                    escapeHtml(item.pageTarget || '') +
                    '">' +
                    '<span class="role-nav-search__item-icon"><i class="' +
                    escapeHtml(item.icon || 'fas fa-link') +
                    '" aria-hidden="true"></i></span>' +
                    '<span class="role-nav-search__item-copy">' +
                    '<span class="role-nav-search__item-title">' +
                    escapeHtml(item.title) +
                    kindBadge(item) +
                    '</span>' +
                    (metaParts.length
                        ? '<span class="role-nav-search__item-meta">' +
                          escapeHtml(metaParts.join(' · ')) +
                          '</span>'
                        : '') +
                    '</span></button></li>'
                );
            })
            .join('');
    }

    function setActive(index) {
        if (!filtered.length) {
            activeIndex = 0;
            render();
            return;
        }
        activeIndex = (index + filtered.length) % filtered.length;
        render();
        var active = resultsEl.querySelector('.role-nav-search__item.is-active');
        if (active && typeof active.scrollIntoView === 'function') {
            active.scrollIntoView({ block: 'nearest' });
        }
    }

    function clearHighlight() {
        document.querySelectorAll('.rt-search-hit').forEach(function (el) {
            el.classList.remove('rt-search-hit');
        });
        if (highlightTimer) {
            window.clearTimeout(highlightTimer);
            highlightTimer = null;
        }
    }

    function focusPageTarget(targetId) {
        if (!targetId) {
            return false;
        }
        var el =
            document.getElementById(targetId) ||
            document.querySelector('[' + PAGE_MARK + '="' + targetId + '"]');
        if (!el) {
            return false;
        }
        clearHighlight();
        closePalette();
        try {
            el.scrollIntoView({ behavior: 'smooth', block: 'center' });
        } catch (_) {
            el.scrollIntoView(true);
        }
        el.classList.add('rt-search-hit');
        if (typeof el.focus === 'function') {
            try {
                el.focus({ preventScroll: true });
            } catch (_) {
                /* ignore */
            }
        }
        // إن كان Label مرتبطًا بحقل، ركّز الحقل
        if ((el.tagName || '').toLowerCase() === 'label' && el.htmlFor) {
            var field = document.getElementById(el.htmlFor);
            if (field) {
                field.classList.add('rt-search-hit');
                try {
                    field.focus({ preventScroll: true });
                } catch (_) {
                    /* ignore */
                }
            }
        }
        highlightTimer = window.setTimeout(clearHighlight, 2600);
        return true;
    }

    function activateItem(item) {
        if (!item) {
            return;
        }
        if (item.kind === 'page' || (item.pageTarget && String(item.href || '').charAt(0) === '#')) {
            if (focusPageTarget(item.pageTarget || String(item.href || '').replace(/^#/, ''))) {
                return;
            }
        }
        if (!item.href) {
            return;
        }
        closePalette();
        if (String(item.href).charAt(0) === '#') {
            focusPageTarget(String(item.href).slice(1));
            return;
        }
        window.location.href = item.href;
    }

    function openPalette(initialQuery) {
        if (!root) {
            return;
        }
        if (open) {
            if (input) {
                input.focus();
                if (typeof initialQuery === 'string') {
                    input.value = initialQuery;
                    filtered = filterItems(initialQuery);
                    activeIndex = 0;
                    render();
                }
            }
            return;
        }
        lastFocus = document.activeElement;
        open = true;
        root.hidden = false;
        document.documentElement.classList.add('role-nav-search-open');
        if (typeof initialQuery === 'string') {
            input.value = initialQuery;
        } else if (document.getElementById('globalSearch')) {
            var gs = document.getElementById('globalSearch');
            if (gs && gs.value) {
                input.value = gs.value;
            }
        }
        filtered = filterItems(input.value);
        activeIndex = 0;
        render();
        window.setTimeout(function () {
            input.focus();
            input.select();
        }, 20);
    }

    function closePalette() {
        if (!root || !open) {
            return;
        }
        open = false;
        root.hidden = true;
        document.documentElement.classList.remove('role-nav-search-open');
        if (lastFocus && typeof lastFocus.focus === 'function') {
            try {
                lastFocus.focus();
            } catch (_) {
                /* ignore */
            }
        }
    }

    function onResultsClick(e) {
        var btn = e.target.closest('.role-nav-search__item');
        if (!btn) {
            return;
        }
        e.preventDefault();
        var index = parseInt(btn.getAttribute('data-index') || '-1', 10);
        if (index >= 0 && filtered[index]) {
            activateItem(filtered[index]);
            return;
        }
        activateItem({
            kind: btn.getAttribute('data-kind') || 'nav',
            href: btn.getAttribute('data-href'),
            pageTarget: btn.getAttribute('data-page-target')
        });
    }

    function onInput() {
        filtered = filterItems(input.value);
        activeIndex = 0;
        render();
    }

    function onKeyDown(e) {
        if (!open) {
            return;
        }
        if (e.key === 'Escape') {
            e.preventDefault();
            closePalette();
            return;
        }
        if (e.key === 'ArrowDown') {
            e.preventDefault();
            setActive(activeIndex + 1);
            return;
        }
        if (e.key === 'ArrowUp') {
            e.preventDefault();
            setActive(activeIndex - 1);
            return;
        }
        if (e.key === 'Enter') {
            e.preventDefault();
            if (filtered[activeIndex]) {
                activateItem(filtered[activeIndex]);
            }
        }
    }

    function wireOpeners() {
        var searchWrap = document.querySelector('.header-search');
        var global = document.getElementById('globalSearch');
        if (searchWrap) {
            searchWrap.classList.add('is-role-nav');
        }
        if (global) {
            global.setAttribute('placeholder', 'بحث في قائمتك والصفحة... (/ أو Ctrl+K)');
            global.setAttribute('aria-label', 'بحث في القائمة ومحتوى الصفحة');
            global.setAttribute('readonly', 'readonly');
            global.addEventListener('focus', function () {
                openPalette(global.value || '');
            });
            global.addEventListener('click', function () {
                openPalette(global.value || '');
            });
            global.addEventListener('keydown', function (e) {
                if (e.key === 'Tab') {
                    return;
                }
                e.preventDefault();
                openPalette(e.key.length === 1 ? e.key : global.value || '');
            });
        }

        var mobileBtn = document.getElementById('roleNavSearchOpen');
        if (mobileBtn) {
            mobileBtn.addEventListener('click', function () {
                openPalette('');
            });
        }

        root.querySelectorAll('[data-role-nav-close]').forEach(function (el) {
            el.addEventListener('click', closePalette);
        });
        resultsEl.addEventListener('click', onResultsClick);
        input.addEventListener('input', onInput);
        document.addEventListener('keydown', onKeyDown);
    }

    function init() {
        root = document.getElementById('roleNavSearchRoot');
        input = document.getElementById('roleNavSearchInput');
        resultsEl = document.getElementById('roleNavSearchResults');
        if (!root || !input || !resultsEl) {
            return;
        }
        navItems = parseData().map(function (item) {
            if (!item.kind) {
                item.kind = item.id && String(item.id).indexOf('deep:') === 0 ? 'deep' : 'nav';
            }
            return item;
        });
        // اعمل حتى لو القائمة فارغة — ما زال بحث الصفحة مفيدًا
        wireOpeners();
        window.RadaTikRoleNavSearch = {
            open: openPalette,
            close: closePalette,
            isOpen: function () {
                return open;
            }
        };
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
