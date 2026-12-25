/**
 * RadaTik - Layout Scripts
 * سكريبتات التخطيط العام
 */

(function() {
    'use strict';

    // بكّر وسم iOS قبل رسم الدرج — يفعّل CSS الخاص بـ Safari فوراً
    const isAppleTouchDevice = () => {
        try {
            const ua = navigator.userAgent || '';
            const iOS = /iPad|iPhone|iPod/i.test(ua);
            const iPadOS = navigator.platform === 'MacIntel' && (navigator.maxTouchPoints || 0) > 1;
            return iOS || iPadOS;
        } catch (_) {
            return false;
        }
    };
    const RT_IOS = isAppleTouchDevice();
    if (RT_IOS) {
        document.documentElement.classList.add('rt-ios');
    }

    const LayoutManager = {
        init: function() {
            this.setupSidebar();
            this.setupSidebarCollapse();
            this.setupSidebarSplit();
            this.setupMobileMenu();
            this.setupNavDropdowns();
            this.setupSectionDropdowns();
            this.setupSectionStateReset();
            this.setupSystemAdminNotifications();
            this.setupDropdowns();
            this.setupNetworkSelector();
            this.setupAlertCloseButtons();
            this.setupResponsiveTables();
        },

        setupSidebar: function() {
            const sidebar = document.getElementById('sidebar');
            const mainContent = document.querySelector('.main-content');
            if (!sidebar || !mainContent) return;
            if (window.innerWidth <= 1199) return;
            sidebar.classList.remove('collapsed');
            mainContent.classList.remove('sidebar-collapsed');
        },

        setupSidebarCollapse: function() {
            const btn = document.getElementById('sidebarCollapseBtn');
            const icon = document.getElementById('sidebarCollapseIcon');
            const sidebar = document.getElementById('sidebar');
            const mainContent = document.querySelector('.main-content');

            function updateIcon() {
                if (!icon) return;
                const collapsed = sidebar && sidebar.classList.contains('collapsed');
                icon.classList.remove('fa-chevron-right', 'fa-chevron-left');
                icon.classList.add(collapsed ? 'fa-chevron-left' : 'fa-chevron-right');
            }

            if (btn && sidebar && mainContent) {
                updateIcon();
                btn.addEventListener('click', (e) => {
                    e.preventDefault();
                    if (window.innerWidth <= 1199) return;
                    sidebar.classList.remove('collapsed');
                    mainContent.classList.remove('sidebar-collapsed');
                    updateIcon();
                    try {
                        localStorage.setItem('radatik.sidebar.collapsed.v2', '0');
                        localStorage.setItem('radatik.sidebar.collapsed', '0');
                    } catch (_) {}
                });
            }
        },

        setupSidebarSplit: function() {
            const sidebar = document.getElementById('sidebar');
            if (!sidebar || !sidebar.classList.contains('sidebar-pro')) return;
            const nav = sidebar.querySelector('.sidebar-nav');
            if (!nav) return;

            let rail = null;
            let pane = null;
            let paneTitle = null;
            let mounted = false;
            const moved = [];

            const sectionTitle = (section) => {
                if (section.classList.contains('nav-section-home')) return 'الرئيسية';
                if (section.classList.contains('nav-section-account')) return 'الحساب';
                const span = section.querySelector(':scope > .nav-section-title span');
                const fromTitle = (span?.textContent || '').trim();
                if (fromTitle) return fromTitle;
                const link = section.querySelector('.nav-link span, .nav-link-sub');
                return (link?.textContent || '').trim() || 'القائمة';
            };

            const sectionIcon = (section) => {
                const icon = section.querySelector(':scope > .nav-section-title > i:not(.nav-section-chevron)');
                const source = icon || section.querySelector('.nav-icon i, .nav-link > i, .nav-link-sub > i');
                if (source) return source.cloneNode(true);
                const fallback = document.createElement('i');
                fallback.className = 'fas fa-circle';
                return fallback;
            };

            const activate = (section) => {
                moved.forEach(({ section: item, list, button }) => {
                    const on = item === section;
                    item.classList.toggle('is-rail-active', on);
                    list.hidden = !on;
                    button.classList.toggle('is-active', on);
                    button.setAttribute('aria-pressed', on ? 'true' : 'false');
                });
                if (paneTitle) paneTitle.textContent = sectionTitle(section);
            };

            const badgeHasAlert = (badge) => {
                if (!badge) return false;
                if (badge.hasAttribute('hidden')) return false;
                const inlineDisplay = (badge.style.display || '').trim().toLowerCase();
                if (inlineDisplay === 'none') return false;
                if (badge.classList.contains('nav-badge-new')) return true;
                const raw = (badge.textContent || '').trim();
                if (!raw || raw === '0') return false;
                const numeric = parseInt(raw.replace(/[^\d]/g, ''), 10);
                if (Number.isFinite(numeric)) return numeric > 0;
                return true;
            };

            const syncRailAlerts = () => {
                moved.forEach(({ list, button }) => {
                    const badges = list ? list.querySelectorAll('.nav-badge') : [];
                    const hasAlert = [...badges].some(badgeHasAlert);
                    button.classList.toggle('has-alert', hasAlert);
                    button.setAttribute('data-has-alert', hasAlert ? 'true' : 'false');
                    const baseLabel = button.getAttribute('data-section-label') || button.title || '';
                    button.setAttribute(
                        'aria-label',
                        hasAlert ? `${baseLabel} — يوجد تنبيهات` : baseLabel
                    );
                });
            };

            const mount = () => {
                if (mounted) return;
                const sections = [...nav.querySelectorAll(':scope > .nav-section')]
                    .filter((section) => section.querySelector(':scope > ul.nav-list'));
                if (!sections.length) return;

                const current = sections.find((section) =>
                    section.classList.contains('section-has-active')
                    || section.querySelector('.nav-link.active, .nav-link-sub.active'))
                    || sections[0];

                rail = document.createElement('div');
                rail.className = 'sidebar-rail';
                rail.setAttribute('aria-label', 'أقسام القائمة');

                pane = document.createElement('div');
                pane.className = 'sidebar-pane';
                paneTitle = document.createElement('div');
                paneTitle.className = 'sidebar-pane-title';
                pane.appendChild(paneTitle);

                sections.forEach((section) => {
                    const list = section.querySelector(':scope > ul.nav-list');
                    const button = document.createElement('button');
                    button.type = 'button';
                    button.className = 'sidebar-rail__btn';
                    const label = sectionTitle(section);
                    button.title = label;
                    button.setAttribute('data-section-label', label);
                    button.setAttribute('aria-label', label);
                    button.appendChild(sectionIcon(section));
                    const dot = document.createElement('span');
                    dot.className = 'sidebar-rail__dot';
                    dot.setAttribute('aria-hidden', 'true');
                    button.appendChild(dot);
                    button.addEventListener('click', () => activate(section));
                    rail.appendChild(button);
                    pane.appendChild(list);
                    list.hidden = true;
                    moved.push({ section, list, button });
                });

                nav.classList.add('is-split');
                nav.appendChild(rail);
                nav.appendChild(pane);
                sidebar.classList.add('sidebar-split');
                sidebar.classList.remove('collapsed');
                document.querySelector('.main-content')?.classList.remove('sidebar-collapsed');
                activate(current);
                mounted = true;

                syncRailAlerts();
                window.RadatikShell = window.RadatikShell || {};
                window.RadatikShell.syncSidebarRailAlerts = syncRailAlerts;
                window.addEventListener('radatik:nav-badges', syncRailAlerts);

                const observer = new MutationObserver(() => syncRailAlerts());
                observer.observe(pane, {
                    subtree: true,
                    childList: true,
                    characterData: true,
                    attributes: true,
                    attributeFilter: ['style', 'class', 'hidden']
                });
            };

            mount();
        },

        setupMobileMenu: function() {
            const self = this;
            const sidebarToggle = document.getElementById('sidebarToggle');
            const sidebar = document.getElementById('sidebar');
            const MOBILE_MAX = 1199;

            const isMobileSidebar = () => window.innerWidth <= MOBILE_MAX;

            // إصلاحات الدرج الخاصة بـ iPhone/Safari فقط — أندرويد يبقى على السلوك السابق
            const iosSidebarFix = RT_IOS;
            document.documentElement.classList.toggle('rt-ios', iosSidebarFix);

            const ensureDrawerClose = () => {
                if (!sidebar || sidebar.querySelector('.sidebar-drawer-close')) return;
                const btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'sidebar-drawer-close';
                btn.setAttribute('aria-label', 'إغلاق القائمة');
                btn.addEventListener('click', (e) => {
                    e.preventDefault();
                    e.stopPropagation();
                    self.setMobileSidebarOpen(false);
                    sidebarToggle?.focus();
                });
                btn.innerHTML = '<i class="fas fa-times" aria-hidden="true"></i>';
                const header = sidebar.querySelector('.sidebar-header') || sidebar;
                header.appendChild(btn);
            };

            const ensureBackdrop = () => {
                let backdrop = document.getElementById('sidebarBackdrop');
                if (!backdrop) {
                    backdrop = document.createElement('div');
                    backdrop.id = 'sidebarBackdrop';
                    backdrop.className = 'sidebar-backdrop';
                    backdrop.setAttribute('aria-hidden', 'true');
                    document.body.appendChild(backdrop);
                    backdrop.addEventListener('click', () => self.setMobileSidebarOpen(false));
                }
                return backdrop;
            };

            // iOS فقط: نقل الدرج إلى body لإصلاح hit-testing في Safari
            let sidebarHomeParent = sidebar?.parentElement || null;
            let sidebarHomeNext = sidebar?.nextSibling || null;

            const mountSidebarForMobile = (toBody) => {
                if (!sidebar || !iosSidebarFix) return;
                if (toBody) {
                    if (!sidebarHomeParent) {
                        sidebarHomeParent = sidebar.parentElement;
                        sidebarHomeNext = sidebar.nextSibling;
                    }
                    if (sidebar.parentElement !== document.body) {
                        document.body.appendChild(sidebar);
                    }
                    return;
                }
                if (!sidebarHomeParent || sidebar.parentElement === sidebarHomeParent) return;
                if (sidebarHomeNext && sidebarHomeNext.parentNode === sidebarHomeParent) {
                    sidebarHomeParent.insertBefore(sidebar, sidebarHomeNext);
                } else {
                    sidebarHomeParent.appendChild(sidebar);
                }
            };

            this.setMobileSidebarOpen = (open) => {
                if (!sidebar) return;
                const backdrop = ensureBackdrop();
                const drawer = open && isMobileSidebar();
                if (drawer && iosSidebarFix) {
                    mountSidebarForMobile(true);
                }
                sidebar.classList.toggle('active', drawer);
                document.body.classList.toggle('sidebar-mobile-open', drawer);
                backdrop.classList.toggle('visible', drawer);
                sidebarToggle?.setAttribute('aria-expanded', drawer ? 'true' : 'false');
                if (isMobileSidebar()) {
                    sidebar.setAttribute('aria-hidden', drawer ? 'false' : 'true');
                } else {
                    sidebar.removeAttribute('aria-hidden');
                }
                if (drawer) {
                    ensureDrawerClose();
                    requestAnimationFrame(() => {
                        const active = sidebar.querySelector('.nav-link.active, .nav-link-sub.active');
                        if (active) {
                            active.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
                        } else {
                            sidebar.querySelector('.sidebar-drawer-close')?.focus();
                        }
                    });
                } else if (iosSidebarFix && sidebar.parentElement === document.body) {
                    mountSidebarForMobile(false);
                }
            };

            const syncDesktopCollapseAria = () => {
                if (!sidebarToggle || !sidebar || isMobileSidebar()) return;
                sidebarToggle.setAttribute('aria-expanded', sidebar.classList.contains('collapsed') ? 'false' : 'true');
                sidebarToggle.title = sidebar.classList.contains('collapsed')
                    ? 'توسيع القائمة'
                    : 'طي القائمة';
            };

            const applyPreferredCollapse = () => {
                if (!sidebar || isMobileSidebar()) return;
                const main = document.querySelector('.main-content');
                sidebar.classList.remove('collapsed');
                if (main) main.classList.remove('sidebar-collapsed');
                try {
                    localStorage.setItem('radatik.sidebar.collapsed.v2', '0');
                } catch (_) {}
                syncDesktopCollapseAria();
            };

            if (sidebarToggle && sidebar) {
                sidebarToggle.addEventListener('click', (e) => {
                    e.preventDefault();
                    if (isMobileSidebar()) {
                        this.setMobileSidebarOpen(!sidebar.classList.contains('active'));
                    } else {
                        sidebar.classList.remove('active');
                        document.body.classList.remove('sidebar-mobile-open');
                        sidebar.classList.remove('collapsed');
                        const main = document.querySelector('.main-content');
                        if (main) main.classList.remove('sidebar-collapsed');
                        try {
                            localStorage.setItem('radatik.sidebar.collapsed.v2', '0');
                            localStorage.setItem('radatik.sidebar.collapsed', '0');
                        } catch (_) {}
                        syncDesktopCollapseAria();
                    }
                });

                document.addEventListener('click', (e) => {
                    if (!isMobileSidebar()) return;
                    if (!sidebar.classList.contains('active')) return;
                    const t = e.target;
                    if (!(t instanceof Element)) return;
                    if (sidebar.contains(t) || sidebarToggle?.contains(t)) return;
                    if (iosSidebarFix && t.closest('#sidebarBackdrop')) return;
                    this.setMobileSidebarOpen(false);
                });

                if (iosSidebarFix) {
                    // WebKit على Apple: اللمس قد يصيب الـ backdrop أو يضيع داخل overflow.
                    // نعالج اللمس عبر الإحداثيات ونفعّل التبويبات/الروابط يدوياً بدون تغيير الشكل.
                    const softCloseDrawer = () => {
                        sidebar.classList.remove('active');
                        document.body.classList.remove('sidebar-mobile-open');
                        document.getElementById('sidebarBackdrop')?.classList.remove('visible');
                        sidebarToggle?.setAttribute('aria-expanded', 'false');
                        if (isMobileSidebar()) {
                            sidebar.setAttribute('aria-hidden', 'true');
                        }
                    };

                    const hitInsideSidebar = (x, y) => {
                        const stack = typeof document.elementsFromPoint === 'function'
                            ? document.elementsFromPoint(x, y)
                            : [];
                        for (let i = 0; i < stack.length; i++) {
                            const el = stack[i];
                            if (el instanceof Element && sidebar.contains(el)) return el;
                        }
                        const rect = sidebar.getBoundingClientRect();
                        if (x >= rect.left && x <= rect.right && y >= rect.top && y <= rect.bottom) {
                            return sidebar;
                        }
                        return null;
                    };

                    const elementAtPointInSidebar = (x, y) => {
                        let hit = hitInsideSidebar(x, y);
                        if (!hit) return null;
                        if (hit !== sidebar && typeof hit.closest === 'function') return hit;

                        // إن رجعت الطبقة الجذر فقط: ابحث عن العنصر التفاعلي تحت الإصبع
                        const candidates = sidebar.querySelectorAll(
                            '.nav-section-title.nav-section-toggle, .nav-link-toggle, .sidebar-rail__btn, .sidebar-drawer-close, a.nav-link, a.nav-link-sub'
                        );
                        for (let i = 0; i < candidates.length; i++) {
                            const el = candidates[i];
                            const r = el.getBoundingClientRect();
                            if (x >= r.left && x <= r.right && y >= r.top && y <= r.bottom) {
                                return el;
                            }
                        }
                        return hit;
                    };

                    const activateFromPoint = (x, y, e) => {
                        const hit = elementAtPointInSidebar(x, y);
                        if (!hit || typeof hit.closest !== 'function') return false;

                        const sectionToggle = hit.closest('.nav-section-title.nav-section-toggle');
                        if (sectionToggle && sidebar.contains(sectionToggle)) {
                            e.preventDefault();
                            e.stopPropagation();
                            sectionToggle.click();
                            return true;
                        }

                        const navToggle = hit.closest('a.nav-link-toggle, button.nav-link-toggle, .nav-link-toggle');
                        if (navToggle && sidebar.contains(navToggle)) {
                            e.preventDefault();
                            e.stopPropagation();
                            navToggle.click();
                            return true;
                        }

                        const railBtn = hit.closest('.sidebar-rail__btn');
                        if (railBtn && sidebar.contains(railBtn)) {
                            e.preventDefault();
                            e.stopPropagation();
                            railBtn.click();
                            return true;
                        }

                        const closeBtn = hit.closest('.sidebar-drawer-close');
                        if (closeBtn && sidebar.contains(closeBtn)) {
                            e.preventDefault();
                            e.stopPropagation();
                            closeBtn.click();
                            return true;
                        }

                        const link = hit.closest('a.nav-link, a.nav-link-sub');
                        if (link && sidebar.contains(link) && !link.classList.contains('nav-link-toggle')) {
                            const hrefAttr = (link.getAttribute('href') || '').trim();
                            if (!hrefAttr || hrefAttr === '#' || hrefAttr.toLowerCase().startsWith('javascript:')) {
                                return false;
                            }
                            e.preventDefault();
                            e.stopPropagation();
                            softCloseDrawer();
                            window.location.assign(link.href);
                            return true;
                        }

                        return false;
                    };

                    let touchX = 0;
                    let touchY = 0;
                    let touchMoved = false;

                    sidebar.addEventListener('touchstart', (e) => {
                        const t = e.changedTouches && e.changedTouches[0];
                        if (!t) return;
                        touchX = t.clientX;
                        touchY = t.clientY;
                        touchMoved = false;
                    }, { passive: true });

                    sidebar.addEventListener('touchmove', (e) => {
                        const t = e.changedTouches && e.changedTouches[0];
                        if (!t) return;
                        if (Math.abs(t.clientX - touchX) > 14 || Math.abs(t.clientY - touchY) > 14) {
                            touchMoved = true;
                        }
                    }, { passive: true });

                    sidebar.addEventListener('touchend', (e) => {
                        if (!isMobileSidebar() || !sidebar.classList.contains('active')) return;
                        if (touchMoved) return;
                        const t = e.changedTouches && e.changedTouches[0];
                        if (!t) return;
                        activateFromPoint(t.clientX, t.clientY, e);
                    }, { passive: false });

                    // احتياطي للنقر إن وُجد (بعض أجهزة iPad)
                    sidebar.addEventListener('click', (e) => {
                        if (!isMobileSidebar() || !sidebar.classList.contains('active')) return;
                        if (!(e instanceof MouseEvent)) return;
                        // تجاهل الأحداث المتولدة من touch التي عالجناها
                        if (e.detail === 0) return;
                        activateFromPoint(e.clientX, e.clientY, e);
                    }, true);
                } else {
                    sidebar.querySelectorAll('a.nav-link, a.nav-link-sub').forEach((link) => {
                        link.addEventListener('click', () => {
                            if (isMobileSidebar()) this.setMobileSidebarOpen(false);
                        });
                    });
                }

                document.addEventListener('keydown', (e) => {
                    if (e.key !== 'Escape' || !isMobileSidebar()) return;
                    if (!sidebar.classList.contains('active')) return;
                    this.setMobileSidebarOpen(false);
                    sidebarToggle.focus();
                });

                window.addEventListener('resize', () => {
                    if (isMobileSidebar()) {
                        sidebar.classList.remove('collapsed');
                        document.querySelector('.main-content')?.classList.remove('sidebar-collapsed');
                        this.setMobileSidebarOpen(false);
                    } else {
                        this.setMobileSidebarOpen(false);
                        syncDesktopCollapseAria();
                    }
                });

                if (isMobileSidebar()) {
                    sidebar.classList.remove('collapsed');
                    document.querySelector('.main-content')?.classList.remove('sidebar-collapsed');
                    this.setMobileSidebarOpen(false);
                } else {
                    applyPreferredCollapse();
                }
            }
        },

        setupNavDropdowns: function() {
            document.querySelectorAll('.nav-item.has-dropdown').forEach(function(item) {
                const toggle = item.querySelector('.nav-link-toggle');
                const sublist = item.querySelector('.nav-sublist');
                if (!toggle || !sublist) return;

                const hasActive = sublist.querySelector('.nav-link-sub.active');
                if (hasActive) item.classList.add('open');
                const syncExpanded = () => {
                    toggle.setAttribute('aria-expanded', item.classList.contains('open') ? 'true' : 'false');
                };
                syncExpanded();

                toggle.addEventListener('click', function(e) {
                    e.preventDefault();
                    item.classList.toggle('open');
                    syncExpanded();
                });

                toggle.addEventListener('keydown', function(e) {
                    if (e.key === 'Enter' || e.key === ' ') {
                        e.preventDefault();
                        toggle.click();
                    }
                });
            });
        },

        // Make every sidebar section collapsible (dropdown-like)
        setupSectionDropdowns: function() {
            const sidebar = document.getElementById('sidebar');
            const navRoot = sidebar ? sidebar.querySelector('.sidebar-nav') : null;
            const isSingleOpenMode = navRoot?.dataset?.singleOpen === 'true';

            document.querySelectorAll('.nav-section').forEach(function(section) {
                if (section.classList.contains('nav-section-quick')) return;
                const toggle = section.querySelector('.nav-section-title.nav-section-toggle');
                const list = section.querySelector('ul.nav-list');
                if (!toggle || !list) return;

                // Persist section open/close state per area (scope) using localStorage.
                // Default behavior: collapse all sections, then auto-open only the one containing the active link.
                const getScope = () => {
                    try {
                        const seg = (window.location.pathname || '').split('/').filter(Boolean)[0];
                        return seg || 'root';
                    } catch (_) {
                        return 'root';
                    }
                };

                const getSectionKey = () => {
                    const explicit = section.getAttribute('data-section-key');
                    if (explicit) return explicit;
                    const titleSpan = toggle.querySelector('span');
                    const title = (titleSpan?.textContent || toggle.textContent || '').trim();
                    const normalizedTitle = title.replace(/\s+/g, ' ');
                    const firstLink = list.querySelector('a.nav-link, a.nav-link-sub');
                    const firstHref = (firstLink?.getAttribute('href') || '').trim();
                    return firstHref ? `${normalizedTitle}::${firstHref}` : normalizedTitle;
                };

                const scope = getScope();
                const sectionKey = getSectionKey();
                const storageKey = `sidebarSectionState:${scope}:${sectionKey}`;

                const hasActive = !!list.querySelector('.nav-link.active, .nav-link-sub.active');

                // In single-open mode (e.g., SystemAdmin), only the active section starts open.
                if (isSingleOpenMode) {
                    if (hasActive) {
                        section.classList.remove('section-collapsed');
                    } else {
                        section.classList.add('section-collapsed');
                    }
                } else {
                    // Initial state: stored state wins, but active section is always opened for discoverability.
                    try {
                        const stored = localStorage.getItem(storageKey); // 'open' | 'collapsed' | null
                        if (stored === 'open') {
                            section.classList.remove('section-collapsed');
                        } else if (stored === 'collapsed') {
                            section.classList.add('section-collapsed');
                        } else {
                            section.classList.add('section-collapsed');
                        }
                    } catch (_) {
                        section.classList.add('section-collapsed');
                    }

                    if (hasActive) section.classList.remove('section-collapsed');
                }

                const setAria = () => {
                    toggle.setAttribute('aria-expanded', (!section.classList.contains('section-collapsed')).toString());
                };
                setAria();

                const doToggle = (e) => {
                    if (e) e.preventDefault();
                    const willOpen = section.classList.contains('section-collapsed');

                    if (isSingleOpenMode && willOpen) {
                        document.querySelectorAll('.nav-section').forEach((otherSection) => {
                            if (otherSection === section) return;
                            if (otherSection.classList.contains('nav-section-quick')) return;
                            if (otherSection.classList.contains('nav-section-home')) return;
                            if (otherSection.classList.contains('nav-section-account')) return;
                            otherSection.classList.add('section-collapsed');
                            const otherToggle = otherSection.querySelector('.nav-section-title.nav-section-toggle');
                            if (otherToggle) otherToggle.setAttribute('aria-expanded', 'false');
                        });
                    }

                    section.classList.toggle('section-collapsed');
                    setAria();
                    if (!isSingleOpenMode) {
                        try {
                            localStorage.setItem(storageKey, section.classList.contains('section-collapsed') ? 'collapsed' : 'open');
                        } catch (_) {}
                    }
                };

                toggle.addEventListener('click', doToggle);
                toggle.addEventListener('keydown', function(e) {
                    if (e.key === 'Enter' || e.key === ' ') {
                        e.preventDefault();
                        doToggle(e);
                    }
                });
            });

            // الرئيسية وحسابي: يبقيان ظاهرين دائماً
            document.querySelectorAll('.nav-section-quick, .nav-section-home, .nav-section-account').forEach(function(quickSection) {
                quickSection.classList.remove('section-collapsed');
            });
        },

        // Reset saved open/close state for sections (localStorage)
        setupSectionStateReset: function() {
            document.querySelectorAll('.sidebar-sections-reset-btn').forEach(function(btn) {
                btn.addEventListener('click', function(e) {
                    e.preventDefault();

                    const applyReset = function () {
                        let scope = 'root';
                        try {
                            const seg = (window.location.pathname || '').split('/').filter(Boolean)[0];
                            scope = seg || 'root';
                        } catch (_) {}

                        const prefix = `sidebarSectionState:${scope}:`;
                        const keysToRemove = [];
                        try {
                            for (let i = 0; i < localStorage.length; i++) {
                                const k = localStorage.key(i);
                                if (!k) continue;
                                if (k.startsWith(prefix)) keysToRemove.push(k);
                            }
                            keysToRemove.forEach(k => localStorage.removeItem(k));
                        } catch (_) {
                            try {
                                for (let i = 0; i < localStorage.length; i++) {
                                    const k = localStorage.key(i);
                                    if (!k) continue;
                                    if (k.startsWith('sidebarSectionState:')) keysToRemove.push(k);
                                }
                                keysToRemove.forEach(k => localStorage.removeItem(k));
                            } catch (_) {}
                        }

                        window.location.reload();
                    };

                    const ask = window.radatikConfirm
                        ? window.radatikConfirm({
                            title: 'إعادة ضبط القائمة',
                            message: 'هل تريد إعادة ضبط الأقسام في القائمة الجانبية؟',
                            confirmLabel: 'إعادة الضبط'
                        })
                        : Promise.resolve(window.confirm('هل تريد إعادة ضبط الأقسام في القائمة الجانبية؟'));
                    ask.then(function (ok) {
                        if (ok) applyReset();
                    });
                });
            });
        },

        // SystemAdmin: update bell + sidebar badges for pending requests
        setupSystemAdminNotifications: function() {
            const btn = document.getElementById('notificationBtn');
            const badge = document.getElementById('notificationBadge');
            const dropdown = document.getElementById('notificationDropdown');
            const dropdownBody = document.getElementById('notificationDropdownBody');
            const viewAllLink = document.querySelector('.notification-dropdown-view-all');
            const url = btn?.dataset?.pendingCountsUrl;
            if (!url) return;

            const setBadge = (el, value) => {
                if (!el) return;
                const isHeaderNotificationBadge = el.id === 'notificationBadge';
                const headerNotificationBtn = isHeaderNotificationBadge ? document.getElementById('notificationBtn') : null;
                if (value > 0) {
                    el.textContent = value > 99 ? '99+' : String(value);
                    el.style.display = 'inline-flex';
                    if (headerNotificationBtn) headerNotificationBtn.classList.add('has-notifications');
                } else {
                    el.style.display = 'none';
                    if (headerNotificationBtn) headerNotificationBtn.classList.remove('has-notifications');
                }
            };

            const renderDropdown = (latest) => {
                if (!dropdownBody) return;
                const items = Array.isArray(latest) ? latest : [];
                if (items.length === 0) {
                    dropdownBody.innerHTML = '<div class="notification-dropdown-empty">لا توجد إشعارات جديدة</div>';
                    return;
                }

                dropdownBody.innerHTML = items.map((item) => {
                    const safeCount = Number(item.count || 0);
                    const countLabel = safeCount > 99 ? '99+' : String(safeCount);
                    const href = item.url || '#';
                    const title = item.title || 'إشعار';
                    const icon = item.icon || 'fa-bell';
                    return `
                        <a class="notification-dropdown-item" href="${href}">
                            <span class="notification-dropdown-icon"><i class="fas ${icon}"></i></span>
                            <span class="notification-dropdown-content">
                                <span class="notification-dropdown-title">${title}</span>
                                <span class="notification-dropdown-meta">قيد الانتظار: ${countLabel}</span>
                            </span>
                            <span class="notification-dropdown-count">${countLabel}</span>
                        </a>
                    `;
                }).join('');
            };

            const markDropdownItemsViewed = () => {
                if (!dropdownBody) return;
                dropdownBody.querySelectorAll('.notification-dropdown-item').forEach((item) => {
                    item.classList.add('is-viewed');
                });
            };

            const update = () => {
                fetch(url, { headers: { 'Accept': 'application/json' } })
                    .then(r => r.ok ? r.json() : Promise.reject(new Error('Bad response')))
                    .then(data => {
                        setBadge(badge, data?.total || 0);
                        setBadge(document.getElementById('sysJoinRequestsBadge'), data?.joinRequests || 0);
                        setBadge(document.getElementById('sysServiceRequestsBadge'), data?.serviceRequests || 0);
                        // consolidated funding requests (companies + collection points)
                        const companyTopUps = data?.topUpRequests || 0;
                        const pointTopUps = data?.collectionPointTopUps || 0;
                        setBadge(document.getElementById('sysFundingRequestsBadge'), companyTopUps + pointTopUps);
                        setBadge(document.getElementById('sysPasswordResetRequestsBadge'), data?.passwordResetRequests || 0);
                        // Section-level badges (show request counts on tab headers too)
                        setBadge(document.getElementById('sysOpsSectionBadge'), data?.operationsTotal || 0);
                        setBadge(document.getElementById('sysFinanceSectionBadge'), data?.financeTotal || 0);
                        setBadge(document.getElementById('sysServicesSectionBadge'), data?.servicesTotal || 0);
                        setBadge(document.getElementById('sysCompaniesSectionBadge'), data?.companiesTotal || 0);

                        const servicesNewBadge = document.getElementById('sysServicesNewBadge');
                        const newServicesToPrice = Number(data?.newServicesToPrice || 0);
                        if (servicesNewBadge) {
                            if (newServicesToPrice > 0) {
                                servicesNewBadge.textContent = 'جديد';
                                servicesNewBadge.style.display = 'inline-flex';
                                servicesNewBadge.classList.add('nav-badge-new');
                                servicesNewBadge.title = `يوجد ${newServicesToPrice} خدمة جديدة تحتاج تسعير`;
                                servicesNewBadge.setAttribute('aria-label', `يوجد ${newServicesToPrice} خدمة جديدة تحتاج تسعير`);
                            } else {
                                servicesNewBadge.style.display = 'none';
                                servicesNewBadge.classList.remove('nav-badge-new');
                                servicesNewBadge.title = '';
                                servicesNewBadge.removeAttribute('aria-label');
                            }
                        }
                        renderDropdown(data?.latest);
                        if (viewAllLink && btn?.dataset?.viewAllUrl) {
                            viewAllLink.setAttribute('href', btn.dataset.viewAllUrl);
                        }
                        try {
                            window.dispatchEvent(new CustomEvent('radatik:nav-badges'));
                            window.RadatikShell?.syncSidebarRailAlerts?.();
                        } catch (_) { /* ignore */ }
                    })
                    .catch(() => { /* ignore */ });
            };

            document.addEventListener('DOMContentLoaded', update);
            update();
            window.setInterval(update, 30000);

            if (dropdown) {
                const observer = new MutationObserver(() => {
                    if (dropdown.classList.contains('show')) {
                        markDropdownItemsViewed();
                    }
                });
                observer.observe(dropdown, { attributes: true, attributeFilter: ['class'] });
            }
        },

        setupDropdowns: function() {
            // قائمة المستخدم: Bootstrap 5 (data-bs-toggle) + Popper — لا تُفتح يدوياً هنا.

            // إشعارات مدير النظام: قائمة مخصّصة (بدون data-bs-toggle) حتى لا يتعارض مع Bootstrap
            const dropdowns = document.querySelectorAll('.header-notification-wrapper .dropdown-toggle');

            dropdowns.forEach((dropdown) => {
                dropdown.addEventListener('click', (e) => {
                    e.preventDefault();
                    e.stopPropagation();
                    const menu = dropdown.nextElementSibling;
                    if (!menu || !menu.classList.contains('dropdown-menu')) return;

                    // أغلق قائمة المستخدم (Bootstrap) إن وُجدت
                    document.querySelectorAll('.header [data-bs-toggle="dropdown"]').forEach((t) => {
                        try {
                            const inst = window.bootstrap?.Dropdown?.getInstance(t);
                            if (inst) inst.hide();
                        } catch (_) {}
                    });

                    document.querySelectorAll('.header-notification-wrapper .dropdown-menu').forEach((m) => {
                        if (m !== menu) {
                            m.style.display = 'none';
                            m.classList.remove('show');
                        }
                    });

                    const isVisible = menu.classList.contains('show');
                    if (isVisible) {
                        menu.style.display = 'none';
                        menu.classList.remove('show');
                    } else {
                        menu.style.display = 'block';
                        menu.classList.add('show');
                    }
                });
            });

            document.addEventListener('click', (e) => {
                if (!e.target.closest('.header-notification-wrapper')) {
                    const notificationDropdown = document.getElementById('notificationDropdown');
                    if (notificationDropdown) {
                        notificationDropdown.style.display = 'none';
                        notificationDropdown.classList.remove('show');
                    }
                }
            });

            const userToggle = document.getElementById('userDropdownToggle');
            const userMenu = document.getElementById('userDropdown');

            // أغلق القائمة عند التحميل دائماً (لا تبقى ظاهرة من جلسة/حالة عالقة)
            this.closeUserMenuFallback(userToggle, userMenu);

            if (userToggle && userMenu) {
                userToggle.addEventListener('show.bs.dropdown', () => {
                    const notificationDropdown = document.getElementById('notificationDropdown');
                    if (notificationDropdown) {
                        notificationDropdown.style.display = 'none';
                        notificationDropdown.classList.remove('show');
                    }
                    userMenu.classList.remove('header-user-dropdown--fallback-open');
                    userMenu.style.top = '';
                    userMenu.style.right = '';
                    userMenu.style.left = '';
                    userMenu.style.display = '';
                });

                userToggle.addEventListener('hide.bs.dropdown', () => {
                    this.closeUserMenuFallback(userToggle, userMenu);
                });

                userToggle.addEventListener('hidden.bs.dropdown', () => {
                    this.closeUserMenuFallback(userToggle, userMenu);
                });

                // احتياطي فقط إن لم يحمّل Bootstrap Dropdown
                userToggle.addEventListener('click', (e) => {
                    const hasBootstrap = !!(window.bootstrap && window.bootstrap.Dropdown);
                    if (hasBootstrap) return;

                    e.preventDefault();
                    e.stopPropagation();
                    if (userMenu.classList.contains('show')) {
                        this.closeUserMenuFallback(userToggle, userMenu);
                    } else {
                        this.openUserMenuFallback(userToggle, userMenu);
                    }
                });
            }

            document.addEventListener('click', (e) => {
                if (!userToggle || !userMenu) return;
                if (e.target.closest('#userDropdownToggle') || e.target.closest('#userDropdown')) return;
                this.closeUserMenuFallback(userToggle, userMenu);
            });

            document.addEventListener('keydown', (e) => {
                if (e.key !== 'Escape') return;
                this.closeUserMenuFallback(userToggle, userMenu);
                try {
                    window.bootstrap?.Dropdown?.getInstance(userToggle)?.hide();
                } catch (_) {}
            });
        },

        openUserMenuFallback: function(userToggle, userMenu) {
            if (!userToggle || !userMenu) return;
            const toggleRect = userToggle.getBoundingClientRect();
            const menuWidth = Math.min(320, Math.max(200, userMenu.offsetWidth || 220));
            const gap = 8;
            let top = toggleRect.bottom + gap;
            let left = toggleRect.right - menuWidth;
            if (left < 8) left = 8;
            if (left + menuWidth > window.innerWidth - 8) {
                left = Math.max(8, window.innerWidth - menuWidth - 8);
            }
            if (top + 180 > window.innerHeight && toggleRect.top > 180) {
                top = Math.max(8, toggleRect.top - gap - 160);
            }

            userMenu.classList.add('show', 'header-user-dropdown--fallback-open');
            userMenu.style.display = 'block';
            userMenu.style.top = `${Math.round(top)}px`;
            userMenu.style.left = `${Math.round(left)}px`;
            userMenu.style.right = 'auto';
            userToggle.setAttribute('aria-expanded', 'true');
        },

        closeUserMenuFallback: function(userToggle, userMenu) {
            if (!userMenu) return;
            userMenu.classList.remove('show', 'header-user-dropdown--fallback-open');
            userMenu.style.display = '';
            userMenu.style.top = '';
            userMenu.style.left = '';
            userMenu.style.right = '';
            userMenu.style.inset = '';
            userMenu.style.transform = '';
            if (userToggle) {
                userToggle.setAttribute('aria-expanded', 'false');
            }
        },

        setupNetworkSelector: function() {
            const networkSelector = document.getElementById('networkSelector');
            
            if (networkSelector) {
                networkSelector.addEventListener('change', function() {
                    const networkId = this.value;
                    if (networkId) {
                        // Store in session via AJAX
                        fetch('/Network/SetCurrentNetwork', {
                            method: 'POST',
                            headers: {
                                'Content-Type': 'application/json',
                                'RequestVerificationToken': document.querySelector('input[name="__RequestVerificationToken"]')?.value || ''
                            },
                            body: JSON.stringify({ networkId: parseInt(networkId) })
                        })
                        .then(response => {
                            if (response.ok) {
                                window.location.reload();
                            }
                        })
                        .catch(error => {
                            console.error('Error setting network:', error);
                        });
                    }
                });
            }
        },

        setupAlertCloseButtons: function() {
            document.addEventListener('click', function (e) {
                const closeBtn = e.target.closest('.js-alert-close, .alert-close');
                if (!closeBtn) return;
                const alertEl = closeBtn.closest('.alert');
                if (alertEl) {
                    alertEl.remove();
                }
            });
        },

        setupResponsiveTables: function() {
            const decorateTable = (table) => {
                if (!table || table.dataset.responsiveReady === '1') return;
                table.dataset.responsiveReady = '1';
                table.classList.add('table-responsive-stack');

                const headerCells = Array.from(table.querySelectorAll('thead th'));
                if (!headerCells.length) return;

                const headerLabels = headerCells.map((th, idx) => {
                    const explicit = th.getAttribute('data-label');
                    const text = (explicit || th.textContent || '').trim();
                    return text || `#${idx + 1}`;
                });

                table.querySelectorAll('tbody tr').forEach((row) => {
                    Array.from(row.children).forEach((cell, index) => {
                        if (!cell.getAttribute('data-label')) {
                            cell.setAttribute('data-label', headerLabels[index] || '');
                        }
                    });
                });
            };

            document
                .querySelectorAll('table:not(.no-responsive-stack)')
                .forEach(decorateTable);
        }
    };

    // Initialize when DOM is ready
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', () => LayoutManager.init());
    } else {
        LayoutManager.init();
    }

    // Export for global access
    window.LayoutManager = LayoutManager;
})();
